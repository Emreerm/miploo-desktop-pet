namespace Miploo.Core.Tests;

/// <summary>Port of SpeechGreetingTests.swift: resolving an exchange for two pets, named when the name fits and can
/// be drawn, never truncated.</summary>
public class SpeechGreetingTests
{
    private static readonly string[] Languages = ["en-US", "tr-TR"];
    private static readonly Func<string, bool> Drawable = _ => true;

    private static IEnumerable<GreetingExchange> Exchanges() => Languages.SelectMany(GreetingExchange.All);

    private static GreetingExchange.Line Line(string unnamed, string? named) => new(unnamed, named);

    [Fact]
    public void NamedFormWhenTheNameFits()
    {
        var hello = Line("Hello!", named: "Hello, {name}!");
        Assert.Equal("Hello, Tarçın!", hello.Text("Tarçın", Drawable));
        Assert.Equal("Hello!", hello.Text(null, Drawable));
        Assert.True(Line("Hi!", named: null).Text("Bo", Drawable) == "Hi!", "no named form");
    }

    [Fact]
    public void TwentySixCharactersFitAndTwentySevenFallBack()
    {
        var hello = Line("Hello!", named: "Hello, {name}!"); // 8 characters around the name
        var fits = new string('W', 18);
        Assert.Equal($"Hello, {fits}!", hello.Text(fits, Drawable));
        var tooLong = new string('W', 19);
        Assert.Equal("Hello!", hello.Text(tooLong, Drawable));
    }

    [Fact]
    public void TooLongNameIsNeverTruncated()
    {
        var name = string.Concat(Enumerable.Repeat("Ab", 15));
        foreach (var exchange in Exchanges())
        {
            var texts = exchange.Texts(name, name, Drawable);
            Assert.Equal(exchange.Opener.Unnamed, texts.Opener);
            Assert.Equal(exchange.Reply.Unnamed, texts.Reply);
            Assert.False(
                texts.Opener.Contains("Ab", StringComparison.Ordinal) || texts.Reply.Contains("Ab", StringComparison.Ordinal),
                "no piece of the name");
        }
    }

    [Fact]
    public void UndrawableNameGivesTheUnnamedForms()
    {
        foreach (var exchange in Exchanges())
        {
            var asked = new HashSet<string>(StringComparer.Ordinal);
            var texts = exchange.Texts("Bo", "Bo", name =>
            {
                asked.Add(name);
                return false;
            });
            Assert.Equal(exchange.Opener.Unnamed, texts.Opener);
            Assert.Equal(exchange.Reply.Unnamed, texts.Reply);
            Assert.True(asked.IsSubsetOf(["Bo"]), "canDraw decides on the name");
        }
    }

    [Fact]
    public void BlankNamesGiveTheUnnamedForms()
    {
        foreach (var exchange in Exchanges())
        {
            foreach (var name in new[] { null, "", "   ", " \n\t" })
            {
                var texts = exchange.Texts(name, name, Drawable);
                Assert.Equal(exchange.Opener.Unnamed, texts.Opener);
                Assert.Equal(exchange.Reply.Unnamed, texts.Reply);
            }
        }
    }

    [Fact]
    public void NameIsTrimmedAndKeepsItsInnerSpace()
    {
        var hello = Line("Hello!", named: "Hello, {name}!");
        Assert.Equal("Hello, Tarçın!", hello.Text(" Tarçın\n", Drawable));
        Assert.Equal("Hello, Pamuk Şeker!", hello.Text("Pamuk Şeker", Drawable));
        var asked = new List<string>();
        _ = hello.Text("  Pamuk Şeker ", name =>
        {
            asked.Add(name);
            return true;
        });
        Assert.Equal(["Pamuk Şeker"], asked); // canDraw sees the trimmed name
    }

    /// <summary>Each side addresses its own listener: the opener names the right pet, the reply the left one.</summary>
    [Fact]
    public void EachSideNamesItsOwnListener()
    {
        var exchange = Exchanges().FirstOrDefault(e => e.Opener.Named is not null && e.Reply.Named is not null);
        Assert.NotNull(exchange);
        var texts = exchange.Texts("Bo", "Furby", Drawable);
        Assert.True(
            texts.Opener.Contains("Bo", StringComparison.Ordinal) && !texts.Opener.Contains("Furby", StringComparison.Ordinal),
            texts.Opener);
        Assert.True(
            texts.Reply.Contains("Furby", StringComparison.Ordinal) && !texts.Reply.Contains("Bo", StringComparison.Ordinal),
            texts.Reply);
    }

    [Fact]
    public void NamesOfEveryLengthStayWithinTheLimitAndWhole()
    {
        foreach (var exchange in Exchanges())
        {
            for (var length = 1; length <= 30; length++)
            {
                var name = new string('W', length);
                foreach (var side in new[] { exchange.Opener, exchange.Reply })
                {
                    var text = side.Text(name, Drawable);
                    Assert.True(SpeechLinesTests.Count(text) <= SpeechLines.MaxLength, text);
                    Assert.True(text == side.Unnamed || text.Contains(name, StringComparison.Ordinal), $"whole name: {text}");
                }
            }
        }
    }

    [Fact]
    public void TwentyCharacterNameGivesOnlyUnnamedForms()
    {
        const string name = "Bartholomew Whiskers";
        Assert.Equal(20, SpeechLinesTests.Count(name));
        foreach (var exchange in Exchanges())
        {
            var texts = exchange.Texts(name, name, Drawable);
            Assert.True(texts.Opener == exchange.Opener.Unnamed, exchange.Id);
            Assert.True(texts.Reply == exchange.Reply.Unnamed, exchange.Id);
        }
    }

    // C#-only: the length limit counts grapheme clusters, as Swift's count does. A name of 18 characters that
    // takes 36 UTF-16 units (combining marks) still fits "Hello, {name}!".
    [Fact]
    public void LengthLimitCountsGraphemeClusters()
    {
        var hello = Line("Hello!", named: "Hello, {name}!");
        var combining = string.Concat(Enumerable.Repeat("é", 18));
        Assert.Equal($"Hello, {combining}!", hello.Text(combining, Drawable));
        var emoji = string.Concat(Enumerable.Repeat("👍🏽", 19));
        Assert.Equal("Hello!", hello.Text(emoji, Drawable));
        Assert.Equal($"Hello, {emoji[..^4]}!", hello.Text(emoji[..^4], Drawable));
    }
}

namespace Miploo.Core.Tests;

/// <summary>Port of GreetingExchangeTests.swift: enough exchanges, each line fits a bubble and the font, named forms
/// are sound.</summary>
public class GreetingExchangeTests
{
    private static readonly string[] Languages = ["en-US", "tr-TR"];
    private static readonly string[] SampleNames = ["Tarçın", "Bo", "Furby", "Pamuk Şeker"];
    private const string Placeholder = GreetingExchange.NamePlaceholder;

    private static GreetingExchange.Line[] Lines(GreetingExchange exchange) => [exchange.Opener, exchange.Reply];

    private static HashSet<string> Set(IEnumerable<string> items) => new(items, StringComparer.Ordinal);

    /// <summary>Every text a pet can say from the exchanges: unnamed, and named with each sample name.</summary>
    private static List<string> EveryText(string language)
    {
        var texts = new List<string>();
        foreach (var exchange in GreetingExchange.All(language))
        {
            foreach (var line in Lines(exchange))
            {
                texts.Add(line.Unnamed);
                foreach (var name in SampleNames)
                {
                    texts.Add(line.Text(name, _ => true));
                }
            }
        }
        return texts;
    }

    [Fact]
    public void EveryTextFitsOneLineAndTheFont()
    {
        var characters = FontCharacters.Load();
        foreach (var language in Languages)
        {
            foreach (var text in EveryText(language))
            {
                Assert.False(text.Length == 0, language);
                Assert.True(SpeechLinesTests.Count(text) <= SpeechLines.MaxLength, text);
                Assert.False(SpeechLinesTests.HasNewline(text), text);
                Assert.False(text.Contains("...", StringComparison.Ordinal), $"use the one-character ellipsis: {text}");
                Assert.False(text.Contains(Placeholder, StringComparison.Ordinal), text);
                foreach (var rune in text.EnumerateRunes())
                {
                    Assert.True(characters.Contains(rune.Value), $"{text}: U+{rune.Value:x}");
                }
            }
        }
    }

    [Fact]
    public void EnoughExchangesPerLanguageAndDayPart()
    {
        foreach (var language in Languages)
        {
            var all = GreetingExchange.All(language);
            Assert.True(all.Count >= 40, language);
            foreach (var part in DayPart.AllCases)
            {
                var tied = all.Where(e => e.DayParts is { } parts && parts.SetEquals([part])).ToList();
                Assert.True(tied.Count >= 4, $"{part} {language}");
            }
            Assert.True(all.All(e => e.DayParts is null || e.DayParts.Count == 1), language);
            var named = all.Where(e => e.Opener.Named is not null || e.Reply.Named is not null).ToList();
            Assert.True(named.Count * 2 >= all.Count, $"half named, {language}");
        }
    }

    /// <summary>The two-pet simulation meets about 34 times in two hours: every hour must offer more than that.</summary>
    [Fact]
    public void EveryHourOffersMoreExchangesThanTwoHoursOfMeetings()
    {
        foreach (var language in Languages)
        {
            for (var hour = 0; hour < 24; hour++)
            {
                var eligible = GreetingExchange.All(language).Count(e => e.IsEligible(hour));
                Assert.True(eligible >= 40, $"hour {hour} {language}");
            }
        }
    }

    [Fact]
    public void IdsAndTextsAreUnique()
    {
        foreach (var language in Languages)
        {
            var all = GreetingExchange.All(language);
            Assert.True(Set(all.Select(e => e.Id)).Count == all.Count, $"ids {language}");
            var openers = all.Select(e => e.Opener.Unnamed).ToList();
            Assert.True(Set(openers).Count == openers.Count, $"openers {language}");
            var replies = all.Select(e => e.Reply.Unnamed).ToList();
            Assert.True(Set(replies).Count == replies.Count, $"replies {language}");
            Assert.False(Set(openers).Overlaps(replies), language);
            var named = all.SelectMany(e => new[] { e.Opener.Named, e.Reply.Named }).OfType<string>().ToList();
            Assert.True(Set(named).Count == named.Count, $"named forms {language}");
        }
    }

    /// <summary>A pet never says an exchange line it may just have said for another event, so the no-repeat rule of
    /// <see cref="SpeechRules"/> never swallows an exchange line.</summary>
    [Fact]
    public void ExchangeTextsDifferFromEveryOtherLine()
    {
        foreach (var language in Languages)
        {
            var others = Set([]);
            foreach (var ev in SpeechEvent.AllCases.Where(e => e != SpeechEvent.Greeting && e != SpeechEvent.GreetingReply))
            {
                for (var hour = 0; hour < 24; hour++)
                {
                    foreach (var first in new[] { false, true })
                    {
                        others.UnionWith(SpeechLines.Lines(ev, language, hour, first));
                    }
                }
            }
            foreach (var text in EveryText(language))
            {
                Assert.False(others.Contains(text), $"{text} {language}");
            }
        }
    }

    [Fact]
    public void NamedFormsHoldTheNameOnceAndFitATypicalName()
    {
        foreach (var language in Languages)
        {
            foreach (var exchange in GreetingExchange.All(language))
            {
                foreach (var named in Lines(exchange).Select(line => line.Named).OfType<string>())
                {
                    Assert.True(named.Split(Placeholder).Length == 2, named);
                    foreach (var name in new[] { "Tarçın", "Furby" })
                    {
                        var filled = named.Replace(Placeholder, name, StringComparison.Ordinal);
                        Assert.True(SpeechLinesTests.Count(filled) <= SpeechLines.MaxLength, filled);
                    }
                }
            }
        }
    }

    /// <summary>Turkish never inflects the name: what follows it is the end, a space or punctuation, never a letter or
    /// an apostrophe.</summary>
    [Fact]
    public void TurkishNamedFormsPutNoSuffixOnTheName()
    {
        char[] allowed = [' ', ',', '!', '?', '.', '…'];
        foreach (var exchange in GreetingExchange.All("tr"))
        {
            foreach (var named in Lines(exchange).Select(line => line.Named).OfType<string>())
            {
                var index = named.IndexOf(Placeholder, StringComparison.Ordinal);
                Assert.True(index >= 0, named);
                var end = index + Placeholder.Length;
                Assert.True(end == named.Length || allowed.Contains(named[end]), named);
            }
        }
    }

    [Fact]
    public void TurkishLinesSayPetNotHayvan()
    {
        foreach (var text in EveryText("tr"))
        {
            Assert.False(text.ToLowerInvariant().Contains("hayvan", StringComparison.Ordinal), text);
        }
    }

    [Fact]
    public void LanguageRuleMatchesL10n()
    {
        Assert.Equal(GreetingExchange.All("tr"), GreetingExchange.All("TR-tr"));
        Assert.Equal(GreetingExchange.All("en-US"), GreetingExchange.All("de-DE"));
        Assert.NotEqual(GreetingExchange.All("en"), GreetingExchange.All("tr"));
    }

    [Fact]
    public void EligibilityFollowsTheDayParts()
    {
        foreach (var language in Languages)
        {
            foreach (var exchange in GreetingExchange.All(language))
            {
                for (var hour = 0; hour < 24; hour++)
                {
                    var expected = exchange.DayParts?.Contains(DayPart.FromHour(hour)) ?? true;
                    Assert.True(exchange.IsEligible(hour) == expected, $"{exchange.Id} at {hour}");
                }
            }
        }
    }

    /// <summary>The general pools for the greeting events are the exchanges' unnamed openers and replies.</summary>
    [Fact]
    public void GreetingEventPoolsAreTheGeneralExchanges()
    {
        foreach (var language in Languages)
        {
            var general = GreetingExchange.All(language).Where(e => e.DayParts is null).ToList();
            Assert.Equal(general.Select(e => e.Opener.Unnamed), SpeechLines.Lines(SpeechEvent.Greeting, language));
            Assert.Equal(general.Select(e => e.Reply.Unnamed), SpeechLines.Lines(SpeechEvent.GreetingReply, language));
        }
    }

    // C#-only: Swift synthesizes value equality over the Set of day parts; the record compares the sets by content,
    // so two equal exchanges built separately are equal and hash alike.
    [Fact]
    public void ExchangesCompareByValue()
    {
        var first = GreetingExchange.All("en")[^1];
        var copy = new GreetingExchange(first.Id, new GreetingExchange.Line(first.Opener.Unnamed, first.Opener.Named),
            new GreetingExchange.Line(first.Reply.Unnamed, first.Reply.Named), new HashSet<DayPart>(first.DayParts!));
        Assert.Equal(first, copy);
        Assert.Equal(first.GetHashCode(), copy.GetHashCode());
        Assert.NotEqual(first, copy with { DayParts = null });
        Assert.NotEqual(first, copy with { DayParts = new HashSet<DayPart> { DayPart.Morning } });
    }
}

using System.Text.RegularExpressions;

namespace Miploo.Core.Tests;

/// <summary>The C# line pools and exchange tables were generated from the Swift sources; this test reads those
/// sources again at test time (linked into the output under <c>Swift/</c>) and checks every string, in order, so a
/// line edited on the Mac side and not regenerated here fails the build. No Swift string in these files uses an
/// escape sequence; the parser refuses one rather than guess.</summary>
public partial class SpeechPoolsParityTests
{
    private static readonly string[] Languages = ["english", "turkish"];

    private static readonly (string Swift, SpeechEvent Event)[] Events =
    [
        ("petted", SpeechEvent.Petted), ("pickedUp", SpeechEvent.PickedUp), ("landed", SpeechEvent.Landed),
        ("fellAsleep", SpeechEvent.FellAsleep), ("woke", SpeechEvent.Woke), ("ambient", SpeechEvent.Ambient),
        ("welcomedBack", SpeechEvent.WelcomedBack),
    ];

    private static string Code(string language) => language == "turkish" ? "tr" : "en";

    private static string Source(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Swift", file);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"{file} is not in the test output; it is linked from Sources/ScreenPetCore.", path);
        }
        var text = File.ReadAllText(path).ReplaceLineEndings("\n");
        if (text.Contains('\\', StringComparison.Ordinal))
        {
            throw new InvalidDataException($"{file} now has a backslash; teach the parser Swift escapes first.");
        }
        return text;
    }

    private static List<string> Strings(string body) => [.. StringLiteral().Matches(body).Select(m => m.Groups[1].Value)];

    /// <summary>The body of <c>func name(</c>, between its braces.</summary>
    private static string FunctionBody(string source, string name)
    {
        var start = source.IndexOf($"func {name}(", StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidDataException($"func {name} not found.");
        }
        var open = source.IndexOf('{', start);
        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            depth += source[i] switch { '{' => 1, '}' => -1, _ => 0 };
            if (depth == 0)
            {
                return source[(open + 1)..i];
            }
        }
        throw new InvalidDataException($"func {name} never closes.");
    }

    private static Dictionary<string, List<string>> Cases(string body) =>
        CaseReturn().Matches(body).ToDictionary(m => m.Groups[1].Value, m => Strings(m.Groups[2].Value));

    [Fact]
    public void GeneralPoolsMatchSpeechLinesSwift()
    {
        var source = Source("SpeechLines.swift");
        foreach (var language in Languages)
        {
            var cases = Cases(FunctionBody(source, language));
            Assert.Equal(Events.Length, cases.Count);
            foreach (var (swift, ev) in Events)
            {
                Assert.True(cases[swift].Count > 0, $"{language} {swift}");
                Assert.True(cases[swift].SequenceEqual(SpeechLines.Lines(ev, Code(language))), $"{language} {swift}");
            }
        }
    }

    [Fact]
    public void DayPartPoolsMatchSpeechLinesDayPartSwift()
    {
        var source = Source("SpeechLines+DayPart.swift");
        var pools = new (string Function, Func<string, IReadOnlyList<string>> Port)[]
        {
            ("lunchLines", SpeechLines.LunchLines), ("morningWoke", SpeechLines.MorningWoke),
            ("nightSleep", SpeechLines.NightSleep), ("morningWelcome", SpeechLines.MorningWelcome),
        };
        foreach (var (function, port) in pools)
        {
            var ternary = Ternary().Match(FunctionBody(source, function));
            Assert.True(ternary.Success, function);
            var turkish = Strings(ternary.Groups[1].Value);
            var english = Strings(ternary.Groups[2].Value);
            Assert.True(turkish.Count > 0 && english.Count > 0, function);
            Assert.True(turkish.SequenceEqual(port("tr")), $"{function} tr");
            Assert.True(english.SequenceEqual(port("en")), $"{function} en");
        }
        foreach (var language in Languages)
        {
            var cases = Cases(FunctionBody(source, language + "Ambient"));
            Assert.Equal(4, cases.Count);
            foreach (var part in DayPart.AllCases)
            {
                Assert.True(cases[part.RawValue].SequenceEqual(SpeechLines.PartAmbient(part, Code(language))),
                    $"{language} {part}");
            }
        }
    }

    [Theory]
    [InlineData("english", "GreetingExchanges+English.swift")]
    [InlineData("turkish", "GreetingExchanges+Turkish.swift")]
    public void ExchangeTableMatchesSwift(string language, string file)
    {
        var source = Source(file);
        var expected = new List<GreetingExchange>();
        foreach (var group in new[] { "Hellos", "Chat", "DayParts" })
        {
            var table = Regex.Match(source, $@"static let {language}{group}: \[GreetingExchange\] = \[(.*?)\n    \]",
                RegexOptions.Singleline);
            Assert.True(table.Success, $"{language}{group}");
            var body = table.Groups[1].Value;
            var makes = MakeCall().Matches(body);
            Assert.True(makes.Count == Regex.Count(body, @"make\("), $"every make( call parsed in {language}{group}");
            foreach (Match make in makes)
            {
                string? Optional(int index) => make.Groups[index].Success ? make.Groups[index].Value : null;
                var part = Optional(2);
                IReadOnlySet<DayPart>? parts = part is null ? null : new HashSet<DayPart> { DayPartNamed(part) };
                expected.Add(new GreetingExchange(make.Groups[1].Value,
                    new GreetingExchange.Line(make.Groups[3].Value, Optional(4)),
                    new GreetingExchange.Line(make.Groups[5].Value, Optional(6)), parts));
            }
        }
        var actual = GreetingExchange.All(Code(language));
        Assert.Equal(53, expected.Count);
        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.True(expected[i] == actual[i], $"{language} #{i}: {expected[i].Id} vs {actual[i].Id}");
        }
    }

    private static DayPart DayPartNamed(string raw) =>
        DayPart.AllCases.Single(part => part.RawValue == raw);

    [GeneratedRegex("\"([^\"\\n]*)\"")]
    private static partial Regex StringLiteral();

    [GeneratedRegex(@"case \.(\w+):\s*return \[(.*?)\]", RegexOptions.Singleline)]
    private static partial Regex CaseReturn();

    [GeneratedRegex(@"\?\s*\[(.*?)\]\s*:\s*\[(.*?)\]", RegexOptions.Singleline)]
    private static partial Regex Ternary();

    [GeneratedRegex(
        "make\\(\"([^\"]*)\",\\s*(?:\\[\\.(\\w+)\\],\\s*)?\"([^\"]*)\"(?:,\\s*named:\\s*\"([^\"]*)\")?,\\s*reply:\\s*\"([^\"]*)\"(?:,\\s*namedReply:\\s*\"([^\"]*)\")?\\)",
        RegexOptions.Singleline)]
    private static partial Regex MakeCall();
}

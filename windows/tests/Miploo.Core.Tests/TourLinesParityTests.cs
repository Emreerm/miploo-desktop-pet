using System.Text.RegularExpressions;

namespace Miploo.Core.Tests;

/// <summary>The tour lines are the Mac text except where Windows needs other words. This test reads
/// TourLines.swift at test time (linked into the output under <c>Swift/</c>) and checks every step line, cheer and
/// hello form against the port, so a line edited on the Mac side fails here. <see cref="Reworded"/> lists the lines
/// deliberately changed for Windows; each must still differ from the Mac text, so the list cannot go stale.</summary>
public partial class TourLinesParityTests
{
    /// <summary>(Swift function, step) pairs whose Windows text differs on purpose: the paw is in the notification
    /// area by the clock, not in a menu bar up top.</summary>
    private static readonly HashSet<(string Function, string Step)> Reworded =
    [
        ("englishLine", "lookUp"),
        ("turkishLine", "lookUp"),
    ];

    private static string Source()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Swift", "TourLines.swift");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("TourLines.swift is not in the test output; it is linked from Sources/ScreenPetCore.", path);
        }
        return File.ReadAllText(path).ReplaceLineEndings("\n");
    }

    /// <summary>The body of <c>func name(</c>, between its braces.</summary>
    private static string FunctionBody(string source, string name)
    {
        var start = source.IndexOf($"func {name}(", StringComparison.Ordinal);
        Assert.True(start >= 0, $"func {name} not found");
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

    /// <summary>A Swift string literal without escapes; refuses one with a backslash rather than guess.</summary>
    private static string Literal(string text)
    {
        Assert.DoesNotContain('\\', text);
        return text;
    }

    private static TourStep StepNamed(string swift) =>
        Enum.GetValues<TourStep>().Single(step => string.Equals(
            char.ToLowerInvariant(step.ToString()[0]) + step.ToString()[1..], swift, StringComparison.Ordinal));

    [Theory]
    [InlineData("englishLine", "en")]
    [InlineData("turkishLine", "tr")]
    public void StepLinesMatchTourLinesSwiftExceptTheRewordedOnes(string function, string language)
    {
        var cases = StepLine().Matches(FunctionBody(Source(), function));
        Assert.Equal(Enum.GetValues<TourStep>().Length, cases.Count);
        foreach (Match match in cases)
        {
            var swift = Literal(match.Groups[2].Value);
            var step = StepNamed(match.Groups[1].Value);
            // The hello step's bubble is built by line(for:) itself; its own case is the unnamed hello.
            var port = step == TourStep.Hello
                ? TourLines.Line(step, "", language, _ => true)
                : TourLines.Line(step, "Boncuk", language, _ => true);
            if (Reworded.Contains((function, match.Groups[1].Value)))
            {
                Assert.True(swift != port, $"{function} {step} is listed as reworded but equals the Mac text");
            }
            else
            {
                Assert.Equal(swift, port);
            }
        }
    }

    [Theory]
    [InlineData("englishCheers", "en")]
    [InlineData("turkishCheers", "tr")]
    public void CheersMatchTourLinesSwift(string function, string language)
    {
        var body = FunctionBody(Source(), function);
        var cases = CheerCase().Matches(body);
        Assert.Equal(3, cases.Count);
        foreach (Match match in cases)
        {
            var swift = StringLiteral().Matches(match.Groups[2].Value).Select(m => Literal(m.Groups[1].Value)).ToList();
            Assert.Equal(3, swift.Count);
            Assert.Equal(swift, TourLines.Cheers(StepNamed(match.Groups[1].Value), language));
        }
        Assert.Contains("case .hello, .lookUp, .makeYourOwn: return []", body, StringComparison.Ordinal);
    }

    [Fact]
    public void HelloFormsMatchTourLinesSwift()
    {
        var body = FunctionBody(Source(), "line");
        var unnamed = Regex.Match(body, "let unnamed = turkish \\? \"([^\"]*)\" : \"([^\"]*)\"");
        Assert.True(unnamed.Success);
        Assert.Equal(Literal(unnamed.Groups[1].Value), TourLines.Line(TourStep.Hello, "", "tr", _ => true));
        Assert.Equal(Literal(unnamed.Groups[2].Value), TourLines.Line(TourStep.Hello, "", "en", _ => true));
        var named = Regex.Match(body, "let named = turkish \\? \"([^\"]*)\" : \"([^\"]*)\"");
        Assert.True(named.Success);
        const string placeholder = "\\(name)";
        Assert.Equal(named.Groups[1].Value.Replace(placeholder, "Zed", StringComparison.Ordinal),
                     TourLines.Line(TourStep.Hello, "Zed", "tr", _ => true));
        Assert.Equal(named.Groups[2].Value.Replace(placeholder, "Zed", StringComparison.Ordinal),
                     TourLines.Line(TourStep.Hello, "Zed", "en", _ => true));
    }

    [GeneratedRegex("case \\.(\\w+): return \"([^\"\\n]*)\"")]
    private static partial Regex StepLine();

    [GeneratedRegex(@"case \.(\w+): return \[(.*?)\]", RegexOptions.Singleline)]
    private static partial Regex CheerCase();

    [GeneratedRegex("\"([^\"\\n]*)\"")]
    private static partial Regex StringLiteral();
}

using System.Text.RegularExpressions;

namespace Miploo.App.Tests;

/// <summary>Part 6 task 1: the rule "a log line names an error's kind, never its text" (<see cref="LogText"/>) holds
/// for new code too. The app's own sources are scanned for an exception's message or its <c>ToString()</c> anywhere a
/// string is built; an error is logged through <see cref="LogText.Failure"/>.</summary>
public sealed partial class LogSourceTests
{
    /// <summary><c>x.Message</c> read as a property (not a <c>Message(...)</c> method or a longer name such as
    /// <c>MessageKey</c>).</summary>
    [GeneratedRegex(@"\.Message\b(?!\s*\()")]
    private static partial Regex MessageProperty();

    /// <summary>An error variable printed whole: <c>{error}</c> in an interpolation, or its <c>ToString()</c>.</summary>
    [GeneratedRegex(@"\{\s*(error|failure|exception|ex|cause)\s*[}:,]|\b(error|failure|exception|ex|cause)\??\.ToString\(")]
    private static partial Regex WholeError();

    [Fact]
    public void NoErrorTextIsBuiltIntoAString()
    {
        var root = AppSources();
        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(root, file))
            .ToList();
        Assert.NotEmpty(files);

        var found = new List<string>();
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (var index = 0; index < lines.Length; index++)
            {
                var code = WithoutComment(lines[index]);
                if (MessageProperty().IsMatch(code) || WholeError().IsMatch(code))
                {
                    found.Add($"{Path.GetRelativePath(root, file)}:{index + 1}: {lines[index].Trim()}");
                }
            }
        }

        Assert.True(found.Count == 0,
            "Error text reaches a string; log LogText.Failure(error) instead:\n" + string.Join('\n', found));
    }

    /// <summary>The scan itself: it sees what it must and passes what it may.</summary>
    [Theory]
    [InlineData("Log($\"failed ({error.GetType().Name}: {error.Message})\");", true)]
    [InlineData("_warn?.Invoke($\"x ({error?.Message})\");", true)]
    [InlineData("var what = failure.Message;", true)]
    [InlineData("Write($\"failed ({error})\");", true)]
    [InlineData("Write(\"failed \" + error.ToString());", true)]
    [InlineData("Log($\"failed ({LogText.Failure(error)})\");", false)]
    [InlineData("ProblemText = Ui.Text(problem.Message(language), 11);", false)]
    [InlineData("L10n.String(GridImportState.MessageKey(reason), language)", false)]
    [InlineData("return text.ToString();", false)]
    [InlineData("// the message (error.Message) is never logged", false)]
    public void TheScanMatchesWhatItMust(string line, bool flagged)
    {
        var code = WithoutComment(line);
        Assert.Equal(flagged, MessageProperty().IsMatch(code) || WholeError().IsMatch(code));
    }

    /// <summary>The line without a trailing <c>//</c> comment; a <c>//</c> inside a string (a URL) is rare in this code
    /// and only makes the scan look at less.</summary>
    private static string WithoutComment(string line)
    {
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return "";
        }
        var at = line.IndexOf(" //", StringComparison.Ordinal);
        return at < 0 ? line : line[..at];
    }

    private static bool IsBuildOutput(string root, string file)
    {
        var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
        return relative.StartsWith("bin/", StringComparison.Ordinal) || relative.StartsWith("obj/", StringComparison.Ordinal);
    }

    /// <summary><c>windows/src/Miploo.App</c>, found from the test's output folder up to <c>Miploo.sln</c>.</summary>
    private static string AppSources()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Miploo.sln")))
            {
                return Path.Combine(folder.FullName, "src", "Miploo.App");
            }
        }
        throw new InvalidOperationException("Miploo.sln not found above the test output folder.");
    }
}

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Miploo.App.Tests.Packaging;

/// <summary>The files under <c>windows/packaging/</c>, copied next to the tests (see the test project's Packaging
/// item group), and the two values every packaging test reads from them.</summary>
internal static partial class PackagingFiles
{
    public static string Root => Path.Combine(AppContext.BaseDirectory, "Packaging");

    public static string ImagesFolder => Path.Combine(Root, "images");

    public static string TemplatePath => Path.Combine(Root, "AppxManifest.template.xml");

    public static string ScriptPath => Path.Combine(Root, "Build-Msix.ps1");

    /// <summary>The Mac app's icon source (<c>assets/app-logo.png</c>), linked in by the test project.</summary>
    public static string IconSourcePath => Path.Combine(Root, "source", "app-logo.png");

    /// <summary><c>windows/Directory.Build.props</c>, linked in by the test project.</summary>
    public static string BuildPropsPath => Path.Combine(Root, "source", "Directory.Build.props");

    public static XDocument Template() => XDocument.Load(TemplatePath, LoadOptions.SetLineInfo);

    public static string Script() => File.ReadAllText(ScriptPath);

    /// <summary>The <c>{{Name}}</c> tokens in the template.</summary>
    public static IReadOnlySet<string> TemplateTokens() =>
        TokenPattern().Matches(File.ReadAllText(TemplatePath)).Select(m => m.Groups[1].Value).ToHashSet();

    /// <summary>The keys of the script's substitution table: the lines between <c># BEGIN TOKENS</c> and
    /// <c># END TOKENS</c> of the form <c>'Name' = $Value</c>.</summary>
    public static IReadOnlyList<string> ScriptTokenKeys() =>
        Block(Script(), "TOKENS").Select(line => TableKeyPattern().Match(line))
            .Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();

    /// <summary>The script's placeholder identity: the lines between <c># BEGIN PLACEHOLDERS</c> and
    /// <c># END PLACEHOLDERS</c> of the form <c>$Placeholder&lt;Name&gt; = '&lt;value&gt;'</c>.</summary>
    public static IReadOnlyDictionary<string, string> ScriptPlaceholders() =>
        Block(Script(), "PLACEHOLDERS").Select(line => PlaceholderPattern().Match(line))
            .Where(m => m.Success).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);

    private static IReadOnlyList<string> Block(string text, string name)
    {
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var start = lines.FindIndex(l => l.Trim() == $"# BEGIN {name}");
        var end = lines.FindIndex(l => l.Trim() == $"# END {name}");
        Assert.True(start >= 0 && end > start, $"Build-Msix.ps1 has no '# BEGIN {name}' ... '# END {name}' block");
        return lines.Skip(start + 1).Take(end - start - 1).ToList();
    }

    [GeneratedRegex(@"\{\{([A-Za-z]+)\}\}")]
    private static partial Regex TokenPattern();

    [GeneratedRegex(@"^\s*'([A-Za-z]+)'\s*=\s*\$[A-Za-z]+\s*$")]
    private static partial Regex TableKeyPattern();

    [GeneratedRegex(@"^\s*\$Placeholder([A-Za-z]+)\s*=\s*'([^']*)'\s*$")]
    private static partial Regex PlaceholderPattern();
}

using System.Reflection;
using System.Text.RegularExpressions;

namespace Miploo.Core.Tests;

/// <summary>The product a user sees is called Miploo; "Screen Pet" survives only in internal identifiers and in
/// the few texts that say on purpose that Miploo was called Screen Pet before.</summary>
public sealed partial class ProductNameTests
{
    private static readonly string[] Languages = ["en-US", "tr-TR"];
    private const string OldName = "Screen Pet";

    /// <summary>Intended mentions of the old name: the tombstone text written next to the pet library
    /// (PetLibrary).</summary>
    private static readonly string[] AllowedMentions =
        ["(formerly Screen Pet)", "(called Screen Pet)", "including Screen Pet or Miploo"];

    /// <summary>The Windows sources and project files, linked from <c>windows/</c> into the test output.</summary>
    private static string WindowsSources => Path.Combine(AppContext.BaseDirectory, "WindowsSources");

    [Fact]
    public void NoL10nStringInEitherLanguageNamesTheOldProduct()
    {
        foreach (var language in Languages)
        {
            foreach (var key in Enum.GetValues<L10n.Key>())
            {
                Assert.False(L10n.String(key, language).Contains(OldName, StringComparison.Ordinal), $"{key} in {language}");
            }
            foreach (var key in Enum.GetValues<L10n.TourKey>())
            {
                Assert.False(L10n.String(key, language).Contains(OldName, StringComparison.Ordinal), $"{key} in {language}");
            }
        }
    }

    [Fact]
    public void L10nStringsThatNameTheProductSayMiploo()
    {
        Assert.Equal("Quit Miploo", L10n.String(L10n.Key.Quit, "en-US"));
        Assert.Equal("Miploo’dan Çık", L10n.String(L10n.Key.Quit, "tr-TR"));
        Assert.Equal("The pet list was saved by a newer version of Miploo",
            L10n.String(L10n.Key.PetLibraryNewer, "en-US"));
        Assert.Equal("Pet listesi Miploo’nun daha yeni bir sürümüyle kaydedilmiş",
            L10n.String(L10n.Key.PetLibraryNewer, "tr-TR"));
        Assert.Equal("Miploo cuts it into frames for you.", L10n.String(L10n.TourKey.StepImportDetail, "en-US"));
        Assert.Equal("Miploo onu senin için karelere ayırır.", L10n.String(L10n.TourKey.StepImportDetail, "tr-TR"));
    }

    /// <summary>Re-targeted: Swift scans every string literal under <c>Sources/</c>; the port scans every string
    /// literal in the C# sources under <c>windows/src</c> (regular and raw <c>"""</c> literals; comments are not
    /// scanned). The floor is the number of C# files the core has now, not Swift's 50.</summary>
    [Fact]
    public void NoSourceStringLiteralNamesTheOldProductOutsideTheAllowList()
    {
        Assert.True(Directory.Exists(WindowsSources), $"missing {WindowsSources}");
        var scanned = 0;
        foreach (var file in Directory.EnumerateFiles(WindowsSources, "*.cs", SearchOption.AllDirectories))
        {
            scanned++;
            foreach (var literal in StringLiterals(File.ReadAllText(file)))
            {
                if (literal.Contains(OldName, StringComparison.Ordinal))
                {
                    Assert.True(AllowedMentions.Any(allowed => literal.Contains(allowed, StringComparison.Ordinal)),
                        $"{Path.GetFileName(file)}: {literal}");
                }
            }
        }
        Assert.True(scanned > 15, $"the source scan found too few files under {WindowsSources}");
    }

    /// <summary>Re-targeted: Swift reads <c>scripts/Info.plist</c>. The Windows counterpart of the bundle's
    /// visible name is the assembly metadata, built from the project files; neither may name the old product,
    /// and the product name is Miploo. The bundle identifier asserts have no Windows counterpart yet (the app's
    /// identifiers are chosen with the app project).</summary>
    [Fact]
    public void InfoPlistNamesMiplooAndKeepsTheIdentifiers()
    {
        var assembly = typeof(L10n).Assembly;
        foreach (var attribute in assembly.GetCustomAttributesData())
        {
            foreach (var argument in attribute.ConstructorArguments)
            {
                if (argument.Value is string value)
                {
                    Assert.False(value.Contains(OldName, StringComparison.Ordinal), $"{attribute.AttributeType.Name}: {value}");
                }
            }
        }
        Assert.Equal("Miploo.Core", assembly.GetName().Name);
        Assert.StartsWith("Miploo", assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? "",
            StringComparison.Ordinal);

        var projectFiles = Directory.EnumerateFiles(WindowsSources, "*.csproj", SearchOption.AllDirectories)
            .Append(Path.Combine(WindowsSources, "Directory.Build.props"))
            .ToList();
        Assert.True(projectFiles.Count >= 2, "the project files are not in the test output");
        foreach (var file in projectFiles)
        {
            Assert.False(File.ReadAllText(file).Contains(OldName, StringComparison.Ordinal), Path.GetFileName(file));
        }
    }

    /// <summary>The double-quoted literals on every line that is not a comment line, plus every line inside a
    /// <c>"""</c> raw literal (as in <c>Prompts.cs</c>). Same rule as the Swift scanner.</summary>
    private static List<string> StringLiterals(string source)
    {
        var literals = new List<string>();
        var insideMultiline = false;
        foreach (var line in source.ReplaceLineEndings("\n").Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Split("\"\"\"").Length % 2 == 0)
            {
                insideMultiline = !insideMultiline;
                continue;
            }
            if (insideMultiline)
            {
                literals.Add(trimmed);
                continue;
            }
            if (trimmed.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }
            literals.AddRange(Literal().Matches(trimmed).Select(match => match.Value));
        }
        return literals;
    }

    [GeneratedRegex(@"""(?:[^""\\]|\\.)*""")]
    private static partial Regex Literal();
}

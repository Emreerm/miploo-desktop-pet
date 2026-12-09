using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Miploo.Core;
using Miploo.Packaging;

namespace Miploo.App.Tests.Packaging;

/// <summary>The MSIX manifest template, the packaging script's substitution table and the committed tile images,
/// checked without any Windows tool (the package itself is built and validated by makeappx in CI).</summary>
public sealed partial class ManifestTests
{
    private static readonly XNamespace Foundation = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
    private static readonly XNamespace Uap = "http://schemas.microsoft.com/appx/manifest/uap/windows10";
    private static readonly XNamespace Uap5 = "http://schemas.microsoft.com/appx/manifest/uap/windows10/5";
    private static readonly XNamespace Rescap =
        "http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities";

    [Fact]
    public void TheTemplateIsWellFormedXml()
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit };
        using var reader = XmlReader.Create(PackagingFiles.TemplatePath, settings);
        while (reader.Read())
        {
        }
        Assert.Equal(Foundation + "Package", PackagingFiles.Template().Root!.Name);
    }

    [Fact]
    public void EveryTokenInTheTemplateIsFilledByTheScriptAndTheScriptFillsNothingElse()
    {
        var tokens = PackagingFiles.TemplateTokens();
        var keys = PackagingFiles.ScriptTokenKeys();

        Assert.NotEmpty(tokens);
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(tokens.Order(), keys.Order());
    }

    [Fact]
    public void IdentityVersionAndArchitectureAreTokens()
    {
        var root = PackagingFiles.Template().Root!;
        var identity = root.Element(Foundation + "Identity")!;

        Assert.Equal("{{IdentityName}}", (string?)identity.Attribute("Name"));
        Assert.Equal("{{Publisher}}", (string?)identity.Attribute("Publisher"));
        Assert.Equal("{{Version}}", (string?)identity.Attribute("Version"));
        Assert.Equal("{{Arch}}", (string?)identity.Attribute("ProcessorArchitecture"));
        var properties = root.Element(Foundation + "Properties")!;
        Assert.Equal("{{PublisherDisplayName}}", (string?)properties.Element(Foundation + "PublisherDisplayName"));
        Assert.Equal("Miploo", (string?)properties.Element(Foundation + "DisplayName"));
    }

    [Fact]
    public void TheTemplateTargetsDesktopFrom19041WithFullTrustOnlyAndTwoLanguages()
    {
        var root = PackagingFiles.Template().Root!;

        var families = root.Element(Foundation + "Dependencies")!.Elements(Foundation + "TargetDeviceFamily").ToList();
        var family = Assert.Single(families);
        Assert.Equal("Windows.Desktop", (string?)family.Attribute("Name"));
        Assert.Equal("10.0.19041.0", (string?)family.Attribute("MinVersion"));
        Assert.NotNull(family.Attribute("MaxVersionTested"));

        var capability = Assert.Single(root.Element(Foundation + "Capabilities")!.Elements());
        Assert.Equal(Rescap + "Capability", capability.Name);
        Assert.Equal("runFullTrust", (string?)capability.Attribute("Name"));

        var languages = root.Element(Foundation + "Resources")!.Elements(Foundation + "Resource")
            .Select(r => (string?)r.Attribute("Language")).ToList();
        Assert.Equal(["en-US", "tr-TR"], languages);
    }

    [Fact]
    public void OneFullTrustApplicationRunsMiplooExeWithATransparentBackground()
    {
        var root = PackagingFiles.Template().Root!;

        var application = Assert.Single(root.Element(Foundation + "Applications")!.Elements(Foundation + "Application"));
        Assert.Equal("Miploo.exe", (string?)application.Attribute("Executable"));
        Assert.Equal("Windows.FullTrustApplication", (string?)application.Attribute("EntryPoint"));
        var visual = application.Element(Uap + "VisualElements")!;
        Assert.Equal("Miploo", (string?)visual.Attribute("DisplayName"));
        Assert.Equal("transparent", (string?)visual.Attribute("BackgroundColor"));
        Assert.False(string.IsNullOrWhiteSpace((string?)visual.Attribute("Description")));
    }

    [Fact]
    public void TheStartupTaskIsMiplooStartupAndStartsDisabled()
    {
        var root = PackagingFiles.Template().Root!;
        var application = root.Element(Foundation + "Applications")!.Element(Foundation + "Application")!;

        var extension = Assert.Single(application.Element(Foundation + "Extensions")!.Elements(Uap5 + "Extension"));
        Assert.Equal("windows.startupTask", (string?)extension.Attribute("Category"));
        Assert.Equal("Miploo.exe", (string?)extension.Attribute("Executable"));
        Assert.Equal("Windows.FullTrustApplication", (string?)extension.Attribute("EntryPoint"));
        var task = Assert.Single(extension.Elements(Uap5 + "StartupTask"));
        // The id the app's packaged Start with Windows uses (Platform/Windows/PackagedStartWithWindows.cs).
        Assert.Equal("MiplooStartup", (string?)task.Attribute("TaskId"));
        Assert.Equal("false", (string?)task.Attribute("Enabled"));
        Assert.Equal("Miploo", (string?)task.Attribute("DisplayName"));
    }

    [Fact]
    public void TheOneVersionPropertySetsTheAssemblyVersionAndFollowsTheStoreRules()
    {
        var props = XDocument.Load(PackagingFiles.BuildPropsPath);
        var declared = props.Descendants("Version").Select(v => v.Value.Trim()).ToList();
        var text = Assert.Single(declared);
        var version = Version.Parse(text);

        // Four parts, the fourth 0 (reserved for the Store), the first not 0, each at most 65535.
        Assert.Equal(4, text.Split('.').Length);
        Assert.Equal(0, version.Revision);
        Assert.NotEqual(0, version.Major);
        Assert.All(new[] { version.Major, version.Minor, version.Build }, part => Assert.InRange(part, 0, 65535));
        // Miploo.dll carries the same version; Build-Msix.ps1 reads the package version from it.
        Assert.Equal(version, typeof(App).Assembly.GetName().Version);
        Assert.Equal(version, typeof(RgbaImage).Assembly.GetName().Version);
    }

    [Fact]
    public void TheScriptReadsThePackageVersionFromMiplooDll()
    {
        var script = PackagingFiles.Script();

        Assert.Contains("[System.Reflection.AssemblyName]::GetAssemblyName", script, StringComparison.Ordinal);
        Assert.Contains("'Miploo.dll'", script, StringComparison.Ordinal);
    }

    [Fact]
    public void ToolOutputMasksEveryIdentityValueAlsoInItsXmlEscapedForm()
    {
        // The manifest holds the values XML-escaped (a display name with & becomes &amp;), so makeappx or makepri may
        // echo either form: every value goes through Add-Secret, which registers both.
        var lines = PackagingFiles.Script().Split('\n');
        var direct = lines.Where(l => l.Contains("$Secrets.Add(", StringComparison.Ordinal)).Select(l => l.Trim()).ToList();
        Assert.Equal(["$Secrets.Add($Value)", "$Secrets.Add([System.Security.SecurityElement]::Escape($Value))"], direct);

        var registered = lines.Where(l => l.TrimStart().StartsWith("Add-Secret ", StringComparison.Ordinal))
            .Select(l => l.Trim()).ToList();
        Assert.Equal(
            ["Add-Secret $IdentityName", "Add-Secret $Publisher", "Add-Secret $PublisherDisplayName",
             "Add-Secret $first.Name", "Add-Secret $first.Publisher", "Add-Secret $first.PublisherDisplayName"],
            registered);
        // The substitution table escapes with the same call, so the masked escaped form is the written one.
        Assert.Contains("[System.Security.SecurityElement]::Escape([string] $Tokens[$key])", PackagingFiles.Script(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void ThePlaceholderIdentityIsTheDocumentedOne()
    {
        var placeholders = PackagingFiles.ScriptPlaceholders();

        Assert.Equal("Miploo.Placeholder", placeholders["IdentityName"]);
        Assert.Equal("Placeholder", placeholders["PublisherDisplayName"]);
        // CN=Placeholder plus the OID Windows 11 asks of a package installed unsigned (Add-AppxPackage
        // -AllowUnsigned), so the placeholder package can be tried on a PC and can never pass for a Store upload.
        Assert.Equal("CN=Placeholder, OID.2.25.311729368913984317654407730594956997722=1", placeholders["Publisher"]);
        Assert.Equal(["IdentityName", "Publisher", "PublisherDisplayName"], placeholders.Keys.Order());
    }

    [Fact]
    public void EveryImageTheManifestNamesHasCommittedVariants()
    {
        var root = PackagingFiles.Template().Root!;
        var referenced = root.Descendants().Attributes()
            .Where(a => a.Value.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            .Select(a => a.Value)
            .Concat(root.Descendants(Foundation + "Logo").Select(e => e.Value))
            .Distinct()
            .ToList();

        Assert.Equal(
            ["Assets\\Square150x150Logo.png", "Assets\\Square44x44Logo.png", "Assets\\StoreLogo.png", "Assets\\Wide310x150Logo.png"],
            referenced.Order());
        foreach (var reference in referenced)
        {
            var name = Path.GetFileNameWithoutExtension(reference.Replace('\\', '/'));
            Assert.Contains(PackageImages.All, image => image.FileName.StartsWith(name + ".", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TheImageListCoversWhatTheStoreAsksFor()
    {
        var names = PackageImages.All.Select(i => i.FileName).ToHashSet();

        foreach (var size in new[] { 16, 24, 32, 48, 256 })
        {
            Assert.Contains($"Square44x44Logo.targetsize-{size}.png", names);
            Assert.Contains($"Square44x44Logo.targetsize-{size}_altform-unplated.png", names);
            Assert.Contains($"Square44x44Logo.targetsize-{size}_altform-lightunplated.png", names);
        }
        foreach (var scale in new[] { 100, 200 })
        {
            Assert.Contains($"Square44x44Logo.scale-{scale}.png", names);
            Assert.Contains($"Square150x150Logo.scale-{scale}.png", names);
            Assert.Contains($"Wide310x150Logo.scale-{scale}.png", names);
            Assert.Contains($"StoreLogo.scale-{scale}.png", names);
        }
        Assert.Equal(names.Count, PackageImages.All.Count);
    }

    [Fact]
    public void EveryCommittedImageIsListedAndHasItsPixelSize()
    {
        var committed = Directory.GetFiles(PackagingFiles.ImagesFolder).Select(Path.GetFileName).Order().ToList();

        Assert.Equal(PackageImages.All.Select(i => i.FileName).Order(), committed);
        foreach (var image in PackageImages.All)
        {
            var loaded = RgbaImage.Load(Path.Combine(PackagingFiles.ImagesFolder, image.FileName));
            Assert.True((image.Width, image.Height) == (loaded.Width, loaded.Height),
                $"{image.FileName} is {loaded.Width}x{loaded.Height}, expected {image.Width}x{image.Height}");
        }
        // Sizes follow the names: scale-N is the base size times N / 100, targetsize-N is N x N.
        foreach (var image in PackageImages.All)
        {
            var (width, height) = ExpectedSize(image.FileName);
            Assert.True((width, height) == (image.Width, image.Height), image.FileName);
        }
    }

    private static (int Width, int Height) ExpectedSize(string fileName)
    {
        var target = TargetSizeName().Match(fileName);
        if (target.Success)
        {
            var side = Number(target.Groups[1]);
            return (side, side);
        }
        var scaled = ScaleName().Match(fileName);
        Assert.True(scaled.Success, $"{fileName} has neither a scale nor a target size");
        var scale = Number(scaled.Groups[3]);
        var (baseWidth, baseHeight) = scaled.Groups[1].Success
            ? (Number(scaled.Groups[1]), Number(scaled.Groups[2]))
            : (50, 50);
        return (baseWidth * scale / 100, baseHeight * scale / 100);
    }

    private static int Number(Group group) =>
        int.Parse(group.Value, System.Globalization.CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^Square44x44Logo\.targetsize-(\d+)(?:_altform-(?:unplated|lightunplated))?\.png$")]
    private static partial Regex TargetSizeName();

    [Fact]
    public void NoCommittedPackagingFileHoldsAnIdentityOtherThanThePlaceholders()
    {
        var textFiles = Directory.GetFiles(PackagingFiles.Root, "*", SearchOption.AllDirectories)
            .Where(f => !f.StartsWith(PackagingFiles.ImagesFolder, StringComparison.Ordinal))
            .Where(f => !f.StartsWith(Path.Combine(PackagingFiles.Root, "source"), StringComparison.Ordinal))
            .ToList();
        Assert.Contains(textFiles, f => f.EndsWith("Build-Msix.ps1", StringComparison.Ordinal));
        Assert.Contains(textFiles, f => f.EndsWith("README.md", StringComparison.Ordinal));

        foreach (var file in textFiles)
        {
            var text = File.ReadAllText(file);
            foreach (Match cn in DistinguishedName().Matches(text))
            {
                Assert.True(cn.Groups[1].Value == "Placeholder", $"{Path.GetFileName(file)} names a publisher: CN={cn.Groups[1].Value}");
            }
            Assert.False(Guid().IsMatch(text), $"{Path.GetFileName(file)} holds an id that looks like a publisher id");
            Assert.False(Email().IsMatch(text), $"{Path.GetFileName(file)} holds an email address");
        }
    }

    /// <summary>Base width x height and scale: <c>Wide310x150Logo.scale-200.png</c>, <c>StoreLogo.scale-200.png</c>
    /// (the store logo's base size is 50 x 50).</summary>
    [GeneratedRegex(@"^(?:(?:Square|Wide)(\d+)x(\d+)Logo|StoreLogo)\.scale-(\d+)\.png$")]
    private static partial Regex ScaleName();

    [GeneratedRegex(@"CN=([^,""'<\s]+)")]
    private static partial Regex DistinguishedName();

    [GeneratedRegex(@"[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}")]
    private static partial Regex Guid();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();
}

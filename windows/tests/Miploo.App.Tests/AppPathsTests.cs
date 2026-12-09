
namespace Miploo.App.Tests;

public sealed class AppPathsTests
{
    private static Func<string, string?> Environment(params (string Name, string Value)[] variables)
    {
        var map = variables.ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase);
        return name => map.TryGetValue(name, out var value) ? value : null;
    }

    [Fact]
    public void OnWindowsTheRootIsMiplooUnderLocalAppData()
    {
        // A rooted path on both systems, so Path.GetFullPath leaves it alone wherever the test runs.
        var localAppData = Path.Combine(Path.GetTempPath(), "LocalAppData");

        var root = AppPaths.DataRoot(LaunchOptions.Parse([]), isWindows: true, Environment(("LOCALAPPDATA", localAppData)));

        Assert.Equal(Path.Combine(localAppData, "Miploo"), root);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative\\folder")]
    public void OnWindowsAMissingOrRelativeLocalAppDataIsAnError(string? value)
    {
        var environment = value is null ? Environment() : Environment(("LOCALAPPDATA", value));

        Assert.Throws<InvalidOperationException>(() => AppPaths.DataRoot(LaunchOptions.Parse([]), isWindows: true, environment));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheRootOptionWins(bool isWindows)
    {
        using var temp = new TempDirectory("miploo-paths");
        var environment = Environment(("LOCALAPPDATA", Path.Combine(Path.GetTempPath(), "LocalAppData")));

        var root = AppPaths.DataRoot(LaunchOptions.Parse(["--root", temp.Path]), isWindows, environment);

        Assert.Equal(Path.GetFullPath(temp.Path), root);
    }

    [Fact]
    public void ARelativeRootOptionIsMadeFull()
    {
        var root = AppPaths.DataRoot(LaunchOptions.Parse(["--root", "some-folder"]), isWindows: false, Environment());

        Assert.True(Path.IsPathFullyQualified(root));
        Assert.Equal(Path.GetFullPath("some-folder"), root);
    }

    [Fact]
    public void ElsewhereWithoutTheRootOptionTheRootIsUnderTheTempFolder()
    {
        var root = AppPaths.DataRoot(LaunchOptions.Parse([]), isWindows: false, Environment());

        Assert.StartsWith(Path.GetTempPath(), root, StringComparison.Ordinal);
        Assert.NotEqual(Path.TrimEndingDirectorySeparator(Path.GetTempPath()), Path.TrimEndingDirectorySeparator(root));
        Assert.DoesNotContain("Application Support", root, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ScreenPet", root, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ElsewhereLocalAppDataIsNotUsed()
    {
        var localAppData = Path.Combine(Path.GetTempPath(), "LocalAppData");

        var root = AppPaths.DataRoot(LaunchOptions.Parse([]), isWindows: false, Environment(("LOCALAPPDATA", localAppData)));

        Assert.False(root.StartsWith(localAppData, StringComparison.Ordinal));
    }

    // ---- Part 6 task 2: one claim for the packaged and the unpackaged copy ----

    private sealed record FakePackage(bool IsPackaged, string? FamilyName) : Platform.IPackageInfo;

    private static readonly FakePackage Unpackaged = new(false, null);
    private static readonly FakePackage Packaged = new(true, "Miploo.Placeholder_8wekyb3d8bbwe");

    [Fact]
    public void ThePackagedAndTheUnpackagedCopyShareOneMutexName()
    {
        var localAppData = Path.Combine(Path.GetTempPath(), "LocalAppData");
        var environment = Environment(("LOCALAPPDATA", localAppData));
        var options = LaunchOptions.Parse([]);

        var unpackaged = AppPaths.InstanceRoot(options, isWindows: true, environment, Unpackaged);
        var packaged = AppPaths.InstanceRoot(options, isWindows: true, environment, Packaged);

        Assert.Equal(Path.Combine(localAppData, "Miploo"), unpackaged);
        Assert.Equal(AppPaths.DataRoot(options, isWindows: true, environment, Unpackaged), unpackaged);
        Assert.Equal(Platform.InstanceKey.MutexName(unpackaged, isWindows: true),
            Platform.InstanceKey.MutexName(packaged, isWindows: true));
    }

    /// <summary>The Store copy keeps its data in the package's LocalState folder: a real folder Explorer shows, kept
    /// across updates and removed on uninstall, never mixed with a zip copy's <c>%LOCALAPPDATA%\Miploo</c>.</summary>
    [Fact]
    public void ThePackagedRootIsThePackagesLocalState()
    {
        var localAppData = Path.Combine(Path.GetTempPath(), "LocalAppData");

        var root = AppPaths.DataRoot(LaunchOptions.Parse([]), isWindows: true, Environment(("LOCALAPPDATA", localAppData)), Packaged);

        Assert.Equal(Path.Combine(localAppData, "Packages", Packaged.FamilyName!, "LocalState"), root);
    }

    /// <summary>A package whose family name could not be read is not packaged (<see cref="Platform.PackageInfo.Read"/>);
    /// a fake that says packaged without a name gets the unpackaged root rather than a broken path.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("a\\b")]
    [InlineData("a/b")]
    public void APackageWithoutAUsableFamilyNameUsesTheUnpackagedRoot(string? family)
    {
        var localAppData = Path.Combine(Path.GetTempPath(), "LocalAppData");

        var root = AppPaths.DataRoot(LaunchOptions.Parse([]), isWindows: true, Environment(("LOCALAPPDATA", localAppData)),
            new FakePackage(true, family));

        Assert.Equal(Path.Combine(localAppData, "Miploo"), root);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithTheRootOptionTheClaimIsThatRootPackagedOrNot(bool packaged)
    {
        using var temp = new TempDirectory("miploo-paths");
        var environment = Environment(("LOCALAPPDATA", Path.Combine(Path.GetTempPath(), "LocalAppData")));
        var options = LaunchOptions.Parse(["--root", temp.Path]);
        var package = packaged ? Packaged : Unpackaged;

        Assert.Equal(Path.GetFullPath(temp.Path), AppPaths.InstanceRoot(options, isWindows: true, environment, package));
        Assert.Equal(Path.GetFullPath(temp.Path), AppPaths.DataRoot(options, isWindows: true, environment, package));
    }

    [Fact]
    public void ElsewhereTheClaimIsTheDataRoot()
    {
        var options = LaunchOptions.Parse([]);

        Assert.Equal(AppPaths.DataRoot(options, isWindows: false, Environment()),
            AppPaths.InstanceRoot(options, isWindows: false, Environment(), Unpackaged));
    }
}

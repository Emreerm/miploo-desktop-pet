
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
}

namespace Miploo.Core.Tests;

public class SingleInstanceRuleTests
{
    private const string BundleId = "com.emreerim.ScreenPet";

    private static Dictionary<string, string> Env(params (string Key, string Value)[] pairs) =>
        pairs.ToDictionary(p => p.Key, p => p.Value);

    [Fact]
    public void ABundledAppWithTheRealHomeChecks()
    {
        Assert.True(SingleInstanceRule.ChecksForOtherCopies(bundleIdentifier: BundleId, environment: Env()));
    }

    [Fact]
    public void ABinaryWithoutABundleIdentifierNeverChecks()
    {
        Assert.False(SingleInstanceRule.ChecksForOtherCopies(bundleIdentifier: null, environment: Env()));
        Assert.False(SingleInstanceRule.ChecksForOtherCopies(bundleIdentifier: "", environment: Env()));
        Assert.False(SingleInstanceRule.ChecksForOtherCopies(
            bundleIdentifier: null, environment: Env(("SCREENPET_SINGLE_INSTANCE", "1"))));
    }

    [Fact]
    public void ATemporaryHomeSkipsTheCheckUnlessAskedFor()
    {
        var temporary = ("CFFIXED_USER_HOME", "/tmp/home");
        Assert.False(SingleInstanceRule.ChecksForOtherCopies(bundleIdentifier: BundleId, environment: Env(temporary)));
        Assert.True(SingleInstanceRule.ChecksForOtherCopies(
            bundleIdentifier: BundleId, environment: Env(temporary, ("SCREENPET_SINGLE_INSTANCE", "1"))));
        Assert.False(SingleInstanceRule.ChecksForOtherCopies(
            bundleIdentifier: BundleId, environment: Env(temporary, ("SCREENPET_SINGLE_INSTANCE", "0"))));
    }

    [Fact]
    public void QuitsOnlyWhenAnotherLiveCopyRuns()
    {
        const int me = 100;
        Assert.False(SingleInstanceRule.AnotherCopyIsRunning(ownPid: me, running: [(me, false)]));
        Assert.False(
            SingleInstanceRule.AnotherCopyIsRunning(ownPid: me, running: [(me, false), (200, true)]),
            "a copy that already terminated does not count");
        Assert.True(SingleInstanceRule.AnotherCopyIsRunning(ownPid: me, running: [(me, false), (200, false)]));
    }
}

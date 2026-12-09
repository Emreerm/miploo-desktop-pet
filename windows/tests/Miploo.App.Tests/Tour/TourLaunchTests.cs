using Miploo.App.Shell;
using Miploo.App.Shell.Tour;
using Miploo.App.Tests.Import;
using Miploo.Core;
using Miploo.Core.Tests;

namespace Miploo.App.Tests.Tour;

/// <summary>How the launch starts the tour (Swift AppDelegate.swift:28-42): after the coordinator's first reload,
/// <c>--open-import</c> before <c>--demo-tour</c> before the first-launch check; the menu's Import ends a running tour
/// first; the menu reads whether a tour runs from any thread.</summary>
public sealed class TourLaunchTests : IDisposable
{
    private readonly TempDirectory _root = new("miploo-tour-launch");
    private readonly SettingsStore _settings;
    private readonly FakeStage _stage = new();
    private readonly FakeCard _card = new();
    private readonly FakeTourLibrary _library = new();
    private readonly ScriptedWork _work = new();
    private readonly FakeUiThread _ui = new();

    public TourLaunchTests()
    {
        _settings = new SettingsStore(Path.Combine(_root.Path, "settings.json"), new LaunchOptions(), warn: null);
    }

    public void Dispose()
    {
        _settings.Dispose();
        _root.Dispose();
    }

    private TourController NewTour(LaunchOptions options) =>
        new(_library, _stage, _card, _settings, _work, _ui, new FakeClipboard(), () => { }, new SplitMix64(1),
            TourLaunch.Persists(options));

    [Fact]
    public void AFirstLaunchStartsTheTourAfterTheFirstReloadOnly()
    {
        var options = new LaunchOptions();
        var tour = NewTour(options);
        using var launch = new TourLaunch(tour, options);
        Assert.False(tour.IsRunning);

        launch.FirstReloadApplied();

        Assert.True(tour.IsRunning);
        Assert.Equal(1, _work.Started);
        tour.Skip();
        // Later reloads never start it again.
        launch.FirstReloadApplied();
        Assert.False(tour.IsRunning);
        Assert.Equal(1, _work.Started);
    }

    [Fact]
    public void ASeenTourDoesNotStartAtLaunch()
    {
        _settings.TourSeen = true;
        var options = new LaunchOptions();
        var tour = NewTour(options);
        using var launch = new TourLaunch(tour, options);

        launch.FirstReloadApplied();

        Assert.False(tour.IsRunning);
        Assert.Equal(0, _work.Started);
    }

    [Fact]
    public void DemoTourStartsAsShowTourDoesWhateverTourSeenSays()
    {
        _settings.TourSeen = true;
        var options = new LaunchOptions(DemoTour: true);
        var tour = NewTour(options);
        using var launch = new TourLaunch(tour, options);

        launch.FirstReloadApplied();

        Assert.True(tour.IsRunning);
        Assert.False(TourLaunch.Persists(options));
        Assert.True(TourLaunch.Persists(new LaunchOptions()));
    }

    [Fact]
    public void DemoTourWithBubblesOffOpensOnlyTheCardAsTheMenuWould()
    {
        _settings.SpeechBubbles = false;
        var options = new LaunchOptions(DemoTour: true);
        var tour = NewTour(options);
        using var launch = new TourLaunch(tour, options);

        launch.FirstReloadApplied();

        Assert.True(_card.IsShowing);
        Assert.Equal(0, _work.Started);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpenImportAtLaunchStartsNoTour(bool demoTour)
    {
        var options = new LaunchOptions(OpenImport: true, DemoTour: demoTour);
        var tour = NewTour(options);
        using var launch = new TourLaunch(tour, options);

        launch.FirstReloadApplied();

        Assert.False(tour.IsRunning);
        Assert.Equal(0, _work.Started);
    }

    [Fact]
    public void TheMenusImportEndsARunningTourBeforeOpening()
    {
        var options = new LaunchOptions();
        var tour = NewTour(options);
        using var launch = new TourLaunch(tour, options);
        launch.FirstReloadApplied();
        bool? runningWhenOpened = null;

        launch.OpenImportFromMenu(() => runningWhenOpened = tour.IsRunning);

        Assert.False(runningWhenOpened);
        Assert.True(_settings.TourSeen);
    }

    [Fact]
    public void TheMenusImportOpensWithNoTourRunning()
    {
        var options = new LaunchOptions();
        var tour = NewTour(options);
        using var launch = new TourLaunch(tour, options);
        var opened = 0;

        launch.OpenImportFromMenu(() => opened++);

        Assert.Equal(1, opened);
        Assert.False(_settings.TourSeen);
    }

    [Fact]
    public void IsRunningFollowsTheTourAndRaisesChanged()
    {
        var options = new LaunchOptions();
        var tour = NewTour(options);
        var launch = new TourLaunch(tour, options);
        var changes = 0;
        launch.Changed += () => changes++;
        Assert.False(launch.IsRunning);

        launch.FirstReloadApplied();
        Assert.True(launch.IsRunning);
        Assert.Equal(1, changes);

        tour.Skip();
        Assert.False(launch.IsRunning);
        Assert.Equal(2, changes);

        launch.Dispose();
        tour.Start(fromMenu: true);
        Assert.False(launch.IsRunning);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void NullArgumentsAreRefused()
    {
        var tour = NewTour(new LaunchOptions());
        Assert.Throws<ArgumentNullException>(() => new TourLaunch(null!, new LaunchOptions()));
        Assert.Throws<ArgumentNullException>(() => new TourLaunch(tour, null!));
        using var launch = new TourLaunch(tour, new LaunchOptions());
        Assert.Throws<ArgumentNullException>(() => launch.OpenImportFromMenu(null!));
    }

    [Fact]
    public void ADisposedLaunchStartsNothing()
    {
        var options = new LaunchOptions();
        var tour = NewTour(options);
        var launch = new TourLaunch(tour, options);

        launch.Dispose();
        launch.FirstReloadApplied();

        Assert.False(tour.IsRunning);
        launch.Dispose();
    }

    [Fact]
    public void OnlyTheFirstReloadDecidesEvenUnderDemoTour()
    {
        var options = new LaunchOptions(DemoTour: true);
        var tour = NewTour(options);
        using var launch = new TourLaunch(tour, options);
        launch.FirstReloadApplied();
        tour.Skip();

        launch.FirstReloadApplied();

        Assert.False(tour.IsRunning);
        Assert.Equal(1, _work.Started);
    }
}

using Avalonia;
using Avalonia.Controls;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;
using Miploo.Core.Tests;
using PixelRect = Avalonia.PixelRect;
using PointerType = Avalonia.Input.PointerType;
using ScreenPixelPoint = Avalonia.PixelPoint;

namespace Miploo.App.Tests;

/// <summary>Out of the way of full-screen apps, through the real coordinator, controllers, engines, speech, encounters
/// and presence, with a fake full-screen watch, fake windows, a seeded <see cref="SplitMix64"/> and scripted time.
/// While covered the pets are paused: no pet time passes, so nothing piles up for their return.</summary>
public sealed class FullScreenTests : IDisposable
{
    private readonly TestLibrary _library = new("miploo-fullscreen");
    private readonly FakePlatform _platform = new();
    private readonly ManualTickSource _ticks = new();
    private readonly FakePetWindows _windows = new();
    private readonly FakeBubbleWindows _bubbleWindows = new();
    private readonly FakeScreens _screens = new();
    private readonly BubbleResources _bubbles = SpeechBubbles.Bundled();
    private readonly TempDirectory _logRoot = new("miploo-fullscreen-log");
    private readonly AppLog _log = new();
    /// <summary>Every line shown: pet id, session, the time it was first seen.</summary>
    private readonly List<(string Pet, SpeechSession Session, double At)> _said = [];
    /// <summary>Every encounter session seen.</summary>
    private readonly List<EncounterSession> _sessions = [];
    private PetCoordinator? _coordinator;

    public FullScreenTests()
    {
        _log.Start(_logRoot.Path);
        _screens.Primary = new ScreenSpace(new PixelRect(0, 0, 1920, 1040), 1.25);
    }

    public void Dispose()
    {
        _coordinator?.Stop();
        _bubbles.Dispose();
        _library.Dispose();
        _logRoot.Dispose();
    }

    private PetCoordinator Coordinator => _coordinator ?? throw new InvalidOperationException("Not started.");

    private FakeFullScreenWatch Watch => _platform.Watch;

    private double Now => _platform.Clock.Seconds;

    private readonly FakeWallClock _wall = new(new DateTime(2026, 12, 8, 15, 0, 0));

    private IEnumerable<(string Pet, SpeechSession Session, double At)> Welcomes =>
        _said.Where(line => line.Session.Event == SpeechEvent.WelcomedBack);

    private static bool IsMorningWelcome(string text) =>
        SpeechLines.Lines(SpeechEvent.WelcomedBack, "en", 8, true).Contains(text)
        && !SpeechLines.Lines(SpeechEvent.WelcomedBack, "en", 8, false).Contains(text);

    private void GoAway()
    {
        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);
    }

    private void ComeBack()
    {
        _platform.Idle.Seconds = 0;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
    }

    private string Log => File.Exists(Path.Combine(_logRoot.Path, AppLog.FileName))
        ? File.ReadAllText(Path.Combine(_logRoot.Path, AppLog.FileName))
        : "";

    private int LogCount(string text) => Log.Split('\n').Count(line => line.Contains(text, StringComparison.Ordinal));

    private PetController Pet(string id) => Coordinator.Controllers.Single(controller => controller.Pet.Id == id);

    private PetCoordinator Start(int count, string? demoSpeech = null, bool meet = false, bool sleeps = true,
                                 double? demoFullScreen = null)
    {
        for (var index = 0; index < count; index++)
        {
            var record = _library.Library.AddPet($"Pet {index + 1}");
            _library.Library.Writing(record.Id, store =>
            {
                TestFrames.Save(store, PetAction.Walk, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
                TestFrames.Save(store, PetAction.Idle, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
                if (sleeps)
                {
                    TestFrames.Save(store, PetAction.Sleep, [Frame(4, 6, 12, 8), Frame(4, 6, 12, 8)]);
                }
            });
        }
        var seeds = 11UL;
        var speech = new SpeechWiring(_bubbleWindows, _bubbles, () => true, () => "en", demoSpeech);
        _coordinator = new PetCoordinator(_library.Library, _platform, PetSize.Small, _ticks, _windows, _screens, _log,
            () => new SplitMix64(seeds++), speech, new EncounterWiring(new SplitMix64(303), meet),
            new PresenceWiring(_wall), demoFullScreen);
        _coordinator.Start(_coordinator.LoadShown());
        return _coordinator;
    }

    private static RgbaImage Frame(int x, int y, int width, int height) =>
        TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(x, y, width, height));

    /// <summary>One 30 Hz tick, recording every line shown and every encounter session.</summary>
    private void Tick(double step = 1.0 / 30)
    {
        _platform.Clock.Seconds += step;
        _ticks.Fire();
        foreach (var speech in Coordinator.Speeches)
        {
            if (speech.Session is { } session && !_said.Any(line => line.Pet == speech.Label && line.Session == session))
            {
                _said.Add((speech.Label, session, Now));
            }
        }
        if (Coordinator.Encounters?.Session is { } encounter && !_sessions.Any(seen => ReferenceEquals(seen, encounter)))
        {
            _sessions.Add(encounter);
        }
    }

    private void Run(double seconds)
    {
        var ticks = (int)Math.Round(seconds * 30);
        for (var index = 0; index < ticks; index++)
        {
            Tick();
        }
    }

    private void TickUntil(Func<bool> done, double limit = 3, string what = "The condition never held.")
    {
        for (var tick = 0; !done(); tick++)
        {
            Assert.True(tick < limit * 30, what);
            Tick();
        }
    }

    /// <summary>Ticks until the watch was read once more.</summary>
    private void TickUntilRead()
    {
        var reads = Watch.Reads;
        TickUntil(() => Watch.Reads > reads, what: "The watch was not read.");
    }

    private void Cover(FullScreenCover cover = FullScreenCover.ForegroundCoversMonitor)
    {
        Watch.Value = cover;
        TickUntil(() => Coordinator.PetsHidden, what: "The pets did not hide.");
    }

    private void Uncover()
    {
        Watch.Value = FullScreenCover.None;
        TickUntil(() => !Coordinator.PetsHidden, what: "The pets did not come back.");
    }

    /// <summary>Nobody holds the floor (a probe at time 0 gets it: any claim ends after 0).</summary>
    private bool FloorIsFree()
    {
        var free = Coordinator.Floor.Arbiter.Claim("probe", 0, 0);
        Coordinator.Floor.Arbiter.Release("probe");
        return free;
    }

    private (BehaviorSnapshot Snapshot, PetFrame Frame)[] States() =>
        Coordinator.Controllers.Select(controller => (controller.Snapshot, controller.Frame)).ToArray();

    // Sampling

    [Fact]
    public void TheWatchIsReadAtMostOnceASecond()
    {
        Start(2);
        Run(1);
        var reads = Watch.Reads;
        Run(3);
        Assert.InRange(Watch.Reads - reads, 3, 4);
    }

    // Hiding

    [Fact]
    public void CoveredPetAndBubbleWindowsHideNotCloseTheLineEndsAndThePetsStandStill()
    {
        Start(2, demoSpeech: "Hello!");
        TickUntil(() => Coordinator.Speeches.Any(speech => speech.Session is not null), what: "No line was said.");
        Assert.Contains(_bubbleWindows.Created, window => window.Visible);
        var bubbleCount = _bubbleWindows.Created.Count;

        Cover();

        Assert.All(_windows.Created, window =>
        {
            Assert.False(window.Visible);
            Assert.False(window.Closed);
        });
        Assert.All(_bubbleWindows.Created, window =>
        {
            Assert.False(window.Visible);
            Assert.False(window.Closed);
        });
        Assert.All(Coordinator.Speeches, speech => Assert.Null(speech.Session));
        Assert.True(FloorIsFree());
        Assert.Equal(1, LogCount("full screen: pets hidden (foreground-covers-monitor)"));

        var states = States();
        var applies = _windows.Created.Sum(window => window.Applies);
        Run(60);
        Assert.Equal(states, States());
        Assert.All(_windows.Created, window => Assert.False(window.Visible));
        // Paused: the pets do not tick, so no frame reaches their hidden windows.
        Assert.Equal(applies, _windows.Created.Sum(window => window.Applies));
        Assert.Equal(bubbleCount, _bubbleWindows.Created.Count);

        // The line does not come back with the pets.
        Uncover();
        Tick();
        Assert.All(Coordinator.Speeches, speech => Assert.Null(speech.Session));
        Assert.All(_bubbleWindows.Created, window => Assert.False(window.Visible));
    }

    [Fact]
    public void TheReasonIsLogged()
    {
        Start(1);
        Cover(FullScreenCover.NotificationState);
        Assert.Equal(1, LogCount("full screen: pets hidden (notification-state)"));
        Uncover();
        Assert.Equal(1, LogCount("full screen: pets shown again"));
    }

    // Coming back

    [Fact]
    public void WhenItEndsThePetsReturnInTheSamePlaceAndStateWithoutAJump()
    {
        Start(3);
        Run(5);
        Cover();
        var states = States();
        var shows = _windows.Created.Select(window => window.Shows).ToArray();

        Run(600);
        Uncover();

        Assert.All(_windows.Created, window => Assert.True(window.Visible));
        Assert.Equal(shows.Select(count => count + 1), _windows.Created.Select(window => window.Shows));
        // Shown with the frame they hid with: same place, action, frame and facing.
        Assert.Equal(states.Select(state => state.Frame), _windows.Created.Select(window => window.ShownFrame!.Value));
        Assert.Equal(states, States());
        // The first tick after only lays out: ten minutes are not caught up.
        Tick();
        Assert.Equal(states.Select(state => state.Snapshot), States().Select(state => state.Snapshot));
        var before = States();
        Tick();
        Assert.All(before.Zip(States()), pair =>
            Assert.InRange(Math.Abs(pair.Second.Snapshot.X - pair.First.Snapshot.X), 0, 10));
        Assert.Equal(1, LogCount("full screen: pets shown again"));
    }

    /// <summary>A paused pet's time does not pass: the ambient timer that had 90 s or more left before the cover still
    /// has it after, so ten minutes of video do not end in a line the moment the pets return.</summary>
    [Fact]
    public void SpeechTimersDoNotRunWhileCoveredSoNothingPilesUp()
    {
        Start(1, sleeps: false);
        TickUntil(() => _said.Any(line => line.Session.Event == SpeechEvent.Ambient), limit: SpeechRules.AmbientRange.Upper + 30,
            what: "No ambient line.");
        var lines = _said.Count;
        Cover();
        Run(600);

        Uncover();
        Run(SpeechRules.AmbientRange.Lower - 10);

        Assert.Equal(lines, _said.Count);
        // And it does talk again afterwards.
        Run(SpeechRules.AmbientRange.Upper);
        Assert.True(_said.Count > lines);
    }

    // The debounce

    [Fact]
    public void AOneSampleGapDoesNotShowThePets()
    {
        Start(1);
        Cover();
        var window = Assert.Single(_windows.Created);
        Assert.Equal(1, window.Hides);
        var shows = window.Shows;

        Watch.Value = FullScreenCover.None;
        TickUntilRead();
        Assert.True(Coordinator.PetsHidden);
        Watch.Value = FullScreenCover.ForegroundCoversMonitor;
        TickUntilRead();
        Assert.True(Coordinator.PetsHidden);
        Assert.Equal(shows, window.Shows);

        Watch.Value = FullScreenCover.None;
        TickUntilRead();
        Assert.True(Coordinator.PetsHidden);
        TickUntilRead();
        Assert.False(Coordinator.PetsHidden);
        Assert.Equal(shows + 1, window.Shows);
        Assert.Equal(1, window.Hides);
    }

    [Fact]
    public void AFailingWatchIsNotCoveredAndIsLoggedOnce()
    {
        Watch.Throws = true;
        Start(2);
        Run(5);
        Assert.False(Coordinator.PetsHidden);
        Assert.All(_windows.Created, window => Assert.True(window.Visible));
        Assert.Equal(1, LogCount("full screen: the watch failed"));
    }

    [Fact]
    public void AWatchThatFailsWhileCoveredBringsThePetsBack()
    {
        Start(1);
        Cover();
        Watch.Throws = true;
        TickUntil(() => !Coordinator.PetsHidden);
        Assert.True(Assert.Single(_windows.Created).Visible);
    }

    // Encounters

    public enum EncounterMoment
    {
        JustMet,
        Facing,
        Opener,
        Reply,
    }

    [Theory]
    [InlineData(EncounterMoment.JustMet)]
    [InlineData(EncounterMoment.Facing)]
    [InlineData(EncounterMoment.Opener)]
    [InlineData(EncounterMoment.Reply)]
    public void ACoverCancelsAnEncounterCleanlyInEachPhase(EncounterMoment moment)
    {
        Start(2, meet: true);
        TickUntil(() => Coordinator.Encounters!.Session is not null, limit: 30, what: "No encounter.");
        var session = Coordinator.Encounters!.Session!;
        switch (moment)
        {
            case EncounterMoment.Facing:
                TickUntil(() => Pet(session.Left).Snapshot.Encounter == EncounterPhase.Facing
                    && Pet(session.Right).Snapshot.Encounter == EncounterPhase.Facing);
                break;
            case EncounterMoment.Opener:
                TickUntil(() => Coordinator.Speeches.Any(speech => speech.Session?.Event == SpeechEvent.Greeting), limit: 6);
                break;
            case EncounterMoment.Reply:
                TickUntil(() => Coordinator.Speeches.Any(speech => speech.Session?.Event == SpeechEvent.GreetingReply), limit: 10);
                break;
        }
        Assert.Same(session, Coordinator.Encounters.Session);

        Cover();

        // The tick that hid the pets ended the session, ended every line and freed the floor.
        Assert.Null(Coordinator.Encounters.Session);
        Assert.All(Coordinator.Speeches, speech => Assert.Null(speech.Session));
        Assert.True(FloorIsFree());
        Assert.Contains($"encounter: {session.Left} and {session.Right} part", Log);
        var sessions = _sessions.Count;
        var lines = _said.Count;
        Run(30);
        Assert.Null(Coordinator.Encounters.Session);
        Assert.Equal(sessions, _sessions.Count);
        Assert.Equal(lines, _said.Count);

        Uncover();
        Run(EncounterSession.SettleLimit + 1);
        // Released: each pet is out of the old session (free, or in a new one).
        Assert.All(new[] { Pet(session.Left), Pet(session.Right) }, pet =>
            Assert.True(pet.Snapshot.Encounter is null || _sessions.Count > sessions,
                $"{pet.Pet.Id} is still in phase {pet.Snapshot.Encounter}"));
    }

    // Dragging

    [Fact]
    public void ADragWhenTheCoverComesIsDroppedAsALostRelease()
    {
        Start(2);
        Run(3);
        var held = Coordinator.Controllers[0];
        var space = _screens.Primary!;
        var grab = space.ToPixels(new PointD(held.HitRect.MidX, held.HitRect.MidY));
        _platform.Pointer.Position = grab;
        _platform.Pointer.AnyButtonDown = true;
        held.PointerPressed(grab);
        held.PointerMoved(new ScreenPixelPoint(grab.X + 40, grab.Y - 200));
        Assert.True(held.IsDragging);
        Tick();

        Cover();

        Assert.False(held.IsDragging);
        Assert.False(held.IsPressed);
        Assert.Equal(BehaviorMode.Falling, held.Snapshot.Mode);
        Assert.True(held.Snapshot.Height > 0);
        var height = held.Snapshot.Height;
        Run(10);
        Assert.Equal(height, held.Snapshot.Height);

        _platform.Pointer.AnyButtonDown = false;
        Uncover();
        Run(5);
        Assert.Equal(0, held.Snapshot.Height);
        Assert.NotEqual(BehaviorMode.Falling, held.Snapshot.Mode);
    }

    [Fact]
    public void APressWhenTheCoverComesEnds()
    {
        Start(1);
        Run(3);
        var held = Coordinator.Controllers[0];
        var grab = _screens.Primary!.ToPixels(new PointD(held.HitRect.MidX, held.HitRect.MidY));
        _platform.Pointer.Position = grab;
        _platform.Pointer.AnyButtonDown = true;
        held.PointerPressed(grab);
        Tick();
        Assert.True(held.IsPressed);

        Cover();

        Assert.False(held.IsPressed);
        Assert.NotNull(held.Frame.WindowRegion);
    }

    // Presence

    [Fact]
    public void CoveredIsNotAwayAndGivesNoWelcome()
    {
        Start(2);
        Run(3);
        Cover();
        Run(120);
        Assert.False(Coordinator.Presence!.Current.IsAway);
        Assert.All(Coordinator.Controllers, controller => Assert.False(controller.Engine.IsUserAway));
        Uncover();
        Run(EncounterSession.FloorWait + 5);
        Assert.DoesNotContain(_said, line => line.Session.Event == SpeechEvent.WelcomedBack);
    }

    /// <summary>Presence goes on while covered (the screen saver, a video watched without input): the user comes back
    /// while the pets are hidden, the engines wake at once, and the one welcome is said when the pets show, by the pet
    /// then nearest the pointer, waiting up to the floor wait in pet time.</summary>
    [Fact]
    public void ComingBackWhileCoveredWelcomesOnceWhenThePetsShow()
    {
        Start(2);
        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);
        Run(30);
        Cover();

        _platform.Idle.Seconds = 0;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        Assert.All(Coordinator.Controllers, controller => Assert.False(controller.Engine.IsUserAway));
        Assert.Contains("presence: the user is back; welcome when the pets show", Log);
        Run(10);
        Assert.DoesNotContain(_said, line => line.Session.Event == SpeechEvent.WelcomedBack);

        var frame = Coordinator.Controllers[1].Window.Frame;
        _platform.Pointer.Position = _screens.Primary!.ToPixels(new PointD(frame.MidX, frame.MaxY + 150));
        Uncover();
        Run(EncounterSession.FloorWait + 3);

        var welcome = Assert.Single(_said, line => line.Session.Event == SpeechEvent.WelcomedBack);
        Assert.Equal(Coordinator.Controllers[1].Pet.Id, welcome.Pet);
    }

    [Fact]
    public void GoingAwayAgainWhileCoveredDropsTheWelcome()
    {
        Start(2);
        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);
        Cover();
        _platform.Idle.Seconds = 0;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);
        Uncover();
        Run(EncounterSession.FloorWait + 3);
        Assert.DoesNotContain(_said, line => line.Session.Event == SpeechEvent.WelcomedBack);
    }

    // The lead's final welcome rule (held, not dropped): owed while covered; welcomer chosen and floor wait started
    // when the pets show, in pet time; said at most once; going away before the show cancels it and the next return
    // owes a new one; a morning welcome is recorded only when said.

    /// <summary>The pointer is unknown when the pets show (the secure desktop): the first shown pet in library order
    /// welcomes, not the pet nearest pixel (0,0).</summary>
    [Fact]
    public void WithThePointerUnknownAtTheShowTheFirstPetWelcomes()
    {
        // Pixel (0,0) at the right end of the work area, so the pet nearest it is not the first.
        _screens.Primary = new ScreenSpace(new PixelRect(-1920, 0, 1920, 1040), 1.25);
        Start(3);
        GoAway();
        Run(30);
        Cover();
        ComeBack();
        var origin = _screens.Primary!.CursorPoint(new PixelPoint(0, 0));
        Assert.NotEqual(Coordinator.Controllers[0].Pet.Id, PetCoordinator.Nearest(
            Coordinator.Controllers.Select(controller => (controller.Pet.Id, controller.Window.Frame)).ToArray(), origin));
        _platform.Pointer.Position = null;
        Uncover();
        Run(EncounterSession.FloorWait + 3);
        Assert.Equal(Coordinator.Controllers[0].Pet.Id, Assert.Single(Welcomes).Pet);
    }

    /// <summary>The floor wait starts when the pets show: a floor held 1.5 s of pet time after the show still gets
    /// the welcome, one held 2.5 s drops it (Swift's 2 s wait), however long the cover lasted after the return.</summary>
    [Theory]
    [InlineData(1.5, true)]
    [InlineData(2.5, false)]
    public void TheFloorWaitStartsWhenThePetsShow(double held, bool welcomed)
    {
        Start(2);
        GoAway();
        Run(30);
        Cover();
        ComeBack();
        Run(20);
        // Pet time stands still while hidden, so this claim runs from the show on.
        var shownAt = Coordinator.PetTime;
        Assert.True(Coordinator.Floor.Arbiter.Claim("someone", shownAt, shownAt + held));
        Uncover();
        Run(EncounterSession.FloorWait + 3);
        if (welcomed)
        {
            Assert.Single(Welcomes);
        }
        else
        {
            Assert.Empty(Welcomes);
            Assert.True(Coordinator.PetTime - shownAt > EncounterSession.FloorWait);
        }
    }

    /// <summary>Away again before the pets show cancels the owed welcome; the next return owes a new one, said once.
    /// </summary>
    [Fact]
    public void ANewReturnAfterACancelledWelcomeOwesANewOne()
    {
        Start(2);
        GoAway();
        Cover();
        ComeBack();
        GoAway();
        Run(5);
        ComeBack();
        Run(5);
        Uncover();
        Run(EncounterSession.FloorWait + 10);
        Assert.Single(Welcomes);
    }

    /// <summary>A morning welcome owed during a cover and cancelled is not recorded: the next return that morning
    /// still gets the morning welcome.</summary>
    [Fact]
    public void ACancelledMorningWelcomeStaysOwed()
    {
        _wall.SetLocal(new DateTime(2026, 12, 8, 8, 0, 0));
        Start(2);
        GoAway();
        Run(30);
        Cover();
        ComeBack();
        GoAway();
        Uncover();
        Run(EncounterSession.FloorWait + 3);
        Assert.Empty(Welcomes);

        _wall.SetLocal(new DateTime(2026, 12, 8, 9, 0, 0));
        ComeBack();
        Run(EncounterSession.FloorWait + 4);
        Assert.True(IsMorningWelcome(Assert.Single(Welcomes).Session.Text));
    }

    /// <summary>A welcome waiting for the floor when the cover comes keeps the rest of its wait (pet time stands
    /// still) and is said after the pets return.</summary>
    [Fact]
    public void APendingWelcomeWaitsInPetTimeWhileCovered()
    {
        Start(2);
        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);
        TickUntil(FloorIsFree, limit: SpeechSession.MaximumLife + 1);
        // Someone holds the floor, so the welcome waits 1.5 s; the cover (a shell state, which hides at its first
        // sample) comes before that, within a second.
        Assert.True(Coordinator.Floor.Arbiter.Claim("someone", Now, Now + 100));
        _platform.Idle.Seconds = 0;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        Coordinator.Floor.Arbiter.Release("someone");
        Assert.True(Coordinator.Floor.Arbiter.Claim("someone", Now, Now + 1.5));
        Cover(FullScreenCover.NotificationState);
        Run(30);
        Assert.DoesNotContain(_said, line => line.Session.Event == SpeechEvent.WelcomedBack);

        Uncover();
        Run(EncounterSession.FloorWait + 3);
        Assert.Single(_said, line => line.Session.Event == SpeechEvent.WelcomedBack);
    }

    // The demo option

    [Fact]
    public void TheDemoHidesFromItsTimeForFiveSeconds()
    {
        Start(2, demoFullScreen: 3);
        Run(2.5);
        Assert.False(Coordinator.PetsHidden);
        Run(1.6);
        Assert.True(Coordinator.PetsHidden);
        Assert.Equal(1, LogCount("full screen: pets hidden (demo-fullscreen)"));
        Run(3.5);
        Assert.True(Coordinator.PetsHidden);
        Run(3);
        Assert.False(Coordinator.PetsHidden);
        Assert.All(_windows.Created, window => Assert.True(window.Visible));
    }

    /// <summary>Task 6 must #4: after a cover longer than the longest ambient wait, no pet says more than one line in
    /// 15 s and no two bubbles show at once (pet time stood still, so no timer ran out in the meantime).</summary>
    [Fact]
    public void AfterALongCoverNoPetSaysMoreThanOneLineAndNoBubblesOverlap()
    {
        Start(3, sleeps: false);
        Run(20);
        Cover();
        Run(SpeechRules.AmbientRange.Upper + 60);
        var before = _said.Count;
        Uncover();

        for (var tick = 0; tick < 15 * 30; tick++)
        {
            Tick();
            Assert.True(Coordinator.Speeches.Count(speech => speech.Session is not null) <= 1, "Two bubbles at once.");
        }
        Assert.All(_said.Skip(before).GroupBy(line => line.Pet), lines => Assert.Single(lines));
    }

    // p3-6 review fix round 1

    /// <summary>I3(b): Alt-Tab through full-monitor windows (a new foreground window every sample) never hides the
    /// pets; the same window twice does.</summary>
    [Fact]
    public void ForegroundCoversOfChangingWindowsDoNotHideThePets()
    {
        Start(2);
        Run(2);
        Watch.Value = FullScreenCover.ForegroundCoversMonitor;
        for (var read = 0; read < 8; read++)
        {
            Watch.Window = read % 3;
            TickUntilRead();
            Assert.False(Coordinator.PetsHidden);
        }
        Assert.All(_windows.Created, window => Assert.Equal(0, window.Hides));

        TickUntilRead();
        Assert.True(Coordinator.PetsHidden);
    }

    /// <summary>I4: a hide logs the snapshot that decided it, once per change.</summary>
    [Fact]
    public void AHideLogsTheDecidingSnapshotOnce()
    {
        Start(1);
        Watch.Detail = "class=Chrome_WidgetWin_1 exe=chrome.exe style=popup quns=busy";
        Cover(FullScreenCover.NotificationState);
        Run(5);
        Assert.Equal(1, LogCount(
            "full screen: pets hidden (notification-state: class=Chrome_WidgetWin_1 exe=chrome.exe style=popup quns=busy); paused where they are"));
        Uncover();
        Watch.Detail = null;
        Cover(FullScreenCover.NotificationState);
        Assert.Equal(1, LogCount("full screen: pets hidden (notification-state); paused where they are"));
    }

    /// <summary>I5: a display-mode change while covered (an exclusive full-screen game at another resolution) does not
    /// move the hidden pets; when the mode is back by the uncover they show exactly where they were.</summary>
    [Fact]
    public void AModeChangeWhileCoveredDoesNotMoveThePets()
    {
        Start(3);
        Run(3);
        var usual = _screens.Primary!;
        Cover(FullScreenCover.NotificationState);
        var frames = Coordinator.Controllers.Select(controller => controller.Frame).ToArray();
        var applies = _windows.Created.Select(window => window.Applies).ToArray();

        _screens.Change(new ScreenSpace(new PixelRect(0, 0, 1280, 680), 1));
        Run(2);
        _screens.Change(usual);
        Run(2);
        Assert.Equal(applies, _windows.Created.Select(window => window.Applies).ToArray());
        Assert.Equal(frames, Coordinator.Controllers.Select(controller => controller.Frame).ToArray());

        Uncover();
        Assert.Equal(frames, _windows.Created.Select(window => window.ShownFrame!.Value).ToArray());
    }

    /// <summary>I5: a screen that changed for good while covered is applied once, when the pets show.</summary>
    [Fact]
    public void AScreenThatChangedWhileCoveredIsAppliedWhenThePetsShow()
    {
        Start(2);
        Run(3);
        Cover(FullScreenCover.NotificationState);
        var applies = _windows.Created.Select(window => window.Applies).ToArray();
        var small = new ScreenSpace(new PixelRect(0, 0, 1280, 680), 1);
        _screens.Change(small);
        Run(2);
        Assert.Equal(applies, _windows.Created.Select(window => window.Applies).ToArray());
        Assert.All(Coordinator.Controllers, controller => Assert.NotSame(small, controller.Space));

        Uncover();
        Assert.All(Coordinator.Controllers, controller => Assert.Same(small, controller.Space));
        Assert.All(_windows.Created, window =>
        {
            var shown = window.ShownFrame!.Value;
            Assert.InRange(shown.WindowPosition.X, 0, 1280 - shown.WindowPixelSize.Width);
            Assert.Equal(window.Controller.Frame, shown);
            // The window's top is inside the small area (its transparent bottom margin may reach below the floor).
            Assert.InRange(shown.WindowPosition.Y, 0, 679);
        });
    }

    /// <summary>Minor M1: started while covered, the pets do not flash up before the first tick hides them.</summary>
    [Fact]
    public void StartedWhileCoveredThePetsNeverShowUntilUncovered()
    {
        Watch.Value = FullScreenCover.NotificationState;
        Start(2);
        Assert.True(Coordinator.PetsHidden);
        Run(3);
        Assert.All(_windows.Created, window => Assert.Equal(0, window.Shows));
        Assert.Equal(1, LogCount("full screen: pets hidden (notification-state)"));

        Uncover();
        Assert.All(_windows.Created, window => Assert.Equal(1, window.Shows));
    }

    // p3-6 re-review R1: a lock during a full-screen cover. While locked, Windows reports no foreground window and
    // "not present"; that is no information, not an uncover.

    /// <param name="shellSaysNotPresent">False: the shell's state is unknown and only the session lock tells.</param>
    /// <param name="lockAppInFront">The LockApp CoreWindow is the foreground (a shell class: no cover) instead of
    /// none (p3-6 re-review R2).</param>
    private void Lock(bool shellSaysNotPresent = true, bool lockAppInFront = false)
    {
        Watch.Locked(lockAppInFront);
        if (!shellSaysNotPresent)
        {
            Watch.Notification = null;
        }
        _platform.Locked = true;
    }

    private void Unlock(FullScreenCover cover = FullScreenCover.None, long? window = null)
    {
        Watch.Unlocked(cover, window);
        _platform.Locked = false;
        _platform.Idle.Seconds = 0;
    }

    /// <summary>A game covers, the user locks for a minute and unlocks with the game still in front: the pets never
    /// show, the welcome is held while covered and said once when the cover really ends, and it is the morning one
    /// (not recorded early).</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void ALockDuringACoverKeepsThePetsHiddenAndHoldsTheWelcome(bool shellSaysNotPresent, bool lockAppInFront)
    {
        _wall.SetLocal(new DateTime(2026, 12, 8, 8, 0, 0));
        Start(2);
        Run(2);
        Watch.Window = 5;
        Cover();
        var shows = _windows.Created.Select(window => window.Shows).ToArray();

        Lock(shellSaysNotPresent, lockAppInFront);
        for (var tick = 0; tick < 60 * 30; tick++)
        {
            Tick();
            Assert.True(Coordinator.PetsHidden, $"shown at {tick / 30.0:0.0} s into the lock");
        }
        Assert.True(Coordinator.Presence!.Current.IsAway);

        Unlock(FullScreenCover.ForegroundCoversMonitor, window: 5);
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        Run(10);
        Assert.True(Coordinator.PetsHidden);
        Assert.Equal(shows, _windows.Created.Select(window => window.Shows).ToArray());
        Assert.Empty(Welcomes);

        Uncover();
        Run(EncounterSession.FloorWait + 3);
        Assert.True(IsMorningWelcome(Assert.Single(Welcomes).Session.Text));
    }

    /// <summary>Not covered: a lock and an unlock leave the pets as they were, and the welcome comes after the unlock
    /// as before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALockWithoutACoverLeavesThePetsShownAndWelcomesAfterUnlock(bool lockAppInFront)
    {
        Start(2);
        Run(2);
        Lock(lockAppInFront: lockAppInFront);
        Run(60);
        Assert.False(Coordinator.PetsHidden);
        Assert.All(_windows.Created, window => Assert.Equal(0, window.Hides));
        Assert.True(Coordinator.Presence!.Current.IsAway);
        Assert.Empty(Welcomes);

        Unlock();
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        Run(EncounterSession.FloorWait + 3);
        Assert.Single(Welcomes);
        Assert.False(Coordinator.PetsHidden);
    }

    /// <summary>Locked at startup: the pets start as usual (no information is not a cover), the user is away after
    /// the lock's minimum, and the unlock gives one welcome; unlocking into a full screen hides them and holds it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LockedAtStartup(bool gameAfterUnlock)
    {
        Lock();
        Start(2);
        Run(20);
        Assert.False(Coordinator.PetsHidden);
        Assert.True(Coordinator.Presence!.Current.IsAway);

        if (gameAfterUnlock)
        {
            Unlock(FullScreenCover.ForegroundCoversMonitor, window: 9);
            TickUntil(() => Coordinator.PetsHidden);
            Run(5);
            Assert.Empty(Welcomes);
            Uncover();
        }
        else
        {
            Unlock();
        }
        Run(EncounterSession.FloorWait + 3);
        Assert.Single(Welcomes);
    }

    /// <summary>p3-6 re-review P1: presence sampled half a second out of phase with the visibility (the pets started
    /// when a screen appeared). Unlocking into a game right after a visibility sample: the return comes first, and its
    /// forced visibility sample sees the game, so the welcome is held, not said and cut.</summary>
    [Fact]
    public void AReturnOutOfPhaseWithTheVisibilityStillSeesTheGame()
    {
        var usual = _screens.Primary!;
        _screens.Primary = null;
        Lock();
        Start(2);
        // No screen: no pets and no ticks yet; the screen comes half a second later.
        _platform.Clock.Seconds += 0.5;
        _screens.Change(usual);
        Run(20);
        Assert.True(Coordinator.Presence!.Current.IsAway);

        TickUntilRead();
        Unlock(FullScreenCover.ForegroundCoversMonitor, window: 9);
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        TickUntil(() => Coordinator.PetsHidden);
        Run(5);
        Assert.Empty(Welcomes);
        Uncover();
        Run(EncounterSession.FloorWait + 3);
        Assert.Single(Welcomes);
    }

    /// <summary>p3-6 re-review P2: two covering windows alternating every sample never hide the pets (the same-window
    /// rule) and hold an owed welcome for at most <see cref="Visibility.HideAfterSameWindow"/> samples; then it is
    /// said.</summary>
    [Fact]
    public void AlternatingCoversHoldTheWelcomeForAtMostTwoSamples()
    {
        Start(2);
        GoAway();
        Run(30);
        Watch.Value = FullScreenCover.ForegroundCoversMonitor;
        var reads = Watch.Reads;
        void Step()
        {
            Tick();
            if (Watch.Reads != reads)
            {
                reads = Watch.Reads;
                Watch.Window = (Watch.Window ?? 0) + 1;
            }
            Assert.False(Coordinator.PetsHidden);
        }
        for (var tick = 0; tick < 3 * 30; tick++)
        {
            Step();
        }
        _platform.Idle.Seconds = 0;
        while (Coordinator.Presence!.Current.IsAway)
        {
            Step();
        }
        var back = Now;
        var readsAtReturn = Watch.Reads;
        while (!Welcomes.Any())
        {
            Assert.True(Now - back < 10, "No welcome under alternating covers.");
            Step();
        }
        Assert.InRange(Watch.Reads - readsAtReturn, Visibility.HideAfterSameWindow, Visibility.HideAfterSameWindow + 1);
        for (var tick = 0; tick < 10 * 30; tick++)
        {
            Step();
        }
        Assert.Single(Welcomes);
    }

    /// <summary>A foreground query that fails while unlocked, with the shell state normal, still counts as uncovered.
    /// </summary>
    [Fact]
    public void AFailedForegroundQueryWhileUnlockedStillUncovers()
    {
        Start(1);
        Cover(FullScreenCover.NotificationState);
        Watch.Value = FullScreenCover.None;
        Watch.ForegroundUnknown = true;
        TickUntil(() => !Coordinator.PetsHidden, what: "The pets did not come back.");
    }

    /// <summary>(b): the detail, with the exe name, is asked for once per hide, not every covered second.</summary>
    [Fact]
    public void TheDetailIsAskedForOncePerHide()
    {
        Start(1);
        Cover();
        Run(30);
        Assert.Equal(1, Watch.Describes);
        Uncover();
        Cover(FullScreenCover.NotificationState);
        Run(5);
        Assert.Equal(2, Watch.Describes);
    }

    private sealed class FakePlatform : IPlatform
    {
        public IWindowStyler Windows { get; } = new FakeStyler();
        public MovablePointer Pointer { get; } = new();
        IPointer IPlatform.Pointer => Pointer;
        public ManualClock Clock { get; } = new() { Seconds = 100 };
        IMonotonicClock IPlatform.Clock => Clock;
        public FakeIdleTime Idle { get; } = new();
        IIdleTime IPlatform.IdleTime => Idle;
        public FakeFullScreenWatch Watch { get; } = new();
        IFullScreenWatch IPlatform.FullScreen => Watch;
        public bool Locked { get; set; }
        bool IPlatform.SessionLocked => Locked;
        public ISingleInstance SingleInstance => throw new NotSupportedException();
        public IReadOnlyList<string> PreferredUiLanguages() => [];
        public string DescribeGraphics() => "";
    }

    private sealed class FakeStyler : IWindowStyler
    {
        public void MakeOverlay(Window window, OverlayKind kind)
        {
        }

        public void SetClickThrough(Window window, bool passThrough)
        {
        }

        public void SetHitArea(Window window, PixelRect? area)
        {
        }
    }

    private sealed class MovablePointer : IPointer
    {
        public ScreenPixelPoint? Position { get; set; } = new ScreenPixelPoint(-10_000, -10_000);
        public bool AnyButtonDown { get; set; }
    }

    private sealed class FakeScreens : IScreenSource
    {
        public ScreenSpace? Primary { get; set; }

        public event EventHandler? Changed;

        /// <summary>Sets the primary screen and raises <see cref="Changed"/>.</summary>
        public void Change(ScreenSpace? primary)
        {
            Primary = primary;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class FakePetWindows : IPetWindowFactory
    {
        public List<FakePetWindow> Created { get; } = [];

        public IPetWindow Create(PetController controller, Action<Exception> onFailure)
        {
            var window = new FakePetWindow(controller);
            Created.Add(window);
            return window;
        }
    }

    private sealed class FakePetWindow(PetController controller) : IPetWindow
    {
        public PetController Controller { get; } = controller;
        public bool Visible { get; private set; }
        public bool Closed { get; private set; }
        public int Shows { get; private set; }
        public int Hides { get; private set; }
        public int Applies { get; private set; }
        /// <summary>The frame applied by the last <see cref="ShowPet"/>.</summary>
        public PetFrame? ShownFrame { get; private set; }
        public PointerType? HeldPointer => null;

        public void DropStalePress()
        {
        }

        public void ShowPet()
        {
            ShownFrame = Controller.Frame;
            Visible = true;
            Shows++;
        }

        public void HidePet()
        {
            Visible = false;
            Hides++;
        }

        public void Apply(PetFrame frame) => Applies++;

        public void ClosePet()
        {
            Closed = true;
            Visible = false;
        }
    }

    private sealed class FakeBubbleWindows : IBubbleWindowFactory
    {
        public List<FakeBubbleWindow> Created { get; } = [];

        public IBubbleWindow Create(PetSpeech speech, Action<Exception> onFailure)
        {
            var window = new FakeBubbleWindow();
            Created.Add(window);
            return window;
        }
    }

    private sealed class FakeBubbleWindow : IBubbleWindow
    {
        public bool Visible { get; private set; }
        public bool Closed { get; private set; }

        public void Apply(BubbleFrame? frame) => Visible = frame is not null;

        public void CloseBubble()
        {
            Closed = true;
            Visible = false;
        }
    }
}

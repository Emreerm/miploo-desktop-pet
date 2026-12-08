using Avalonia;
using Avalonia.Controls;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;
using Miploo.Core.Tests;
using PixelRect = Avalonia.PixelRect;
using PointerType = Avalonia.Input.PointerType;

namespace Miploo.App.Tests;

/// <summary>Presence and the time of day through the real coordinator, controllers, engines and speech (Swift
/// PetCoordinator.swift:156-215, PetController.swift:153-162), with fake idle time, a fake wall clock, scripted
/// monotonic time, a movable pointer and fake windows.</summary>
public sealed class PresenceTests : IDisposable
{
    private readonly TestLibrary _library = new("miploo-presence");
    private readonly FakePlatform _platform = new();
    private readonly ManualTickSource _ticks = new();
    private readonly FakeScreens _screens = new();
    private readonly BubbleResources _bubbles = SpeechBubbles.Bundled();
    private readonly TempDirectory _logRoot = new("miploo-presence-log");
    private readonly AppLog _log = new();
    private readonly FakeWallClock _wall = new(new DateTime(2026, 12, 8, 15, 0, 0));
    /// <summary>Every line shown: pet id, session, the monotonic time it was first seen.</summary>
    private readonly List<(string Pet, SpeechSession Session, double At)> _said = [];
    private PetCoordinator? _coordinator;

    public PresenceTests()
    {
        _log.Start(_logRoot.Path);
        _screens.Primary = new ScreenSpace(new PixelRect(0, 0, 1920, 1040), 1.25);
    }

    public bool BubblesOn { get; set; } = true;

    public void Dispose()
    {
        _coordinator?.Stop();
        _bubbles.Dispose();
        _logRoot.Dispose();
        _library.Dispose();
    }

    private PetCoordinator Coordinator => _coordinator ?? throw new InvalidOperationException("Not started.");

    private double Now => _platform.Clock.Seconds;

    private string Log => File.Exists(Path.Combine(_logRoot.Path, AppLog.FileName))
        ? File.ReadAllText(Path.Combine(_logRoot.Path, AppLog.FileName))
        : "";

    private IEnumerable<(string Pet, SpeechSession Session, double At)> Welcomes =>
        _said.Where(line => line.Session.Event == SpeechEvent.WelcomedBack);

    private PetCoordinator Start(int count, PresenceDemo demo = default, bool sleeps = true)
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
        var speech = new SpeechWiring(new FakeBubbleWindows(), _bubbles, () => BubblesOn, () => "en");
        _coordinator = new PetCoordinator(_library.Library, _platform, PetSize.Small, _ticks, new FakePetWindows(),
            _screens, _log, () => new SplitMix64(5), speech, presence: new PresenceWiring(_wall, demo));
        _coordinator.Start(_coordinator.LoadShown());
        return _coordinator;
    }

    private static RgbaImage Frame(int x, int y, int width, int height) =>
        TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(x, y, width, height));

    /// <summary>One 30 Hz tick, recording every line shown.</summary>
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
    }

    private void Run(double seconds)
    {
        var ticks = (int)Math.Round(seconds * 30);
        for (var index = 0; index < ticks; index++)
        {
            Tick();
        }
    }

    /// <summary>Idle far past the threshold, then ticks until the monitor reads it.</summary>
    private void GoAway()
    {
        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);
    }

    /// <summary>Input now, then ticks until the monitor reads it (the tick that read it is the coming back).</summary>
    private void ComeBack()
    {
        _platform.Idle.Seconds = 0;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
    }

    private void TickUntil(Func<bool> done, double limit = 2)
    {
        for (var tick = 0; !done(); tick++)
        {
            Assert.True(tick < limit * 30, "The condition never held.");
            Tick();
        }
    }

    /// <summary>The pointer 150 points above the window of pet <paramref name="index"/> (near it, not on it).</summary>
    private void PointAbove(int index)
    {
        var frame = Coordinator.Controllers[index].Window.Frame;
        _platform.Pointer.Position = _screens.Primary!.ToPixels(new PointD(frame.MidX, frame.MaxY + 150));
    }

    private static IReadOnlyList<string> Pool(int hour, bool firstReturnToday) =>
        SpeechLines.Lines(SpeechEvent.WelcomedBack, "en", hour, firstReturnToday);

    private static bool IsMorningWelcome(string text) =>
        Pool(8, true).Contains(text) && !Pool(8, false).Contains(text);

    // Away and back

    [Fact]
    public void AwayReachesEveryEngineThePetsFallAsleepAfterTheirStepAndBackWakesThem()
    {
        Start(3);
        Run(5);
        GoAway();
        Assert.All(Coordinator.Controllers, controller =>
        {
            Assert.True(controller.IsUserAway);
            Assert.True(controller.Engine.IsUserAway);
        });
        Run(90);
        Assert.All(Coordinator.Controllers, controller => Assert.Equal(PetAction.Sleep, controller.Snapshot.Action));
        var asleep = Coordinator.Controllers.Select(controller => controller.Snapshot.X).ToArray();
        Run(60);
        Assert.Equal(asleep, Coordinator.Controllers.Select(controller => controller.Snapshot.X));
        // While away no ambient line is said.
        Assert.DoesNotContain(_said, line => line.Session.Event == SpeechEvent.Ambient && line.At > 10);

        ComeBack();

        Assert.All(Coordinator.Controllers, controller => Assert.False(controller.Engine.IsUserAway));
        Run(20);
        Assert.All(Coordinator.Controllers, controller => Assert.NotEqual(PetAction.Sleep, controller.Snapshot.Action));
    }

    /// <summary>The pets' speech hears the same away state (Swift <c>isUserAway</c> in <c>startSpeech</c>): a pet
    /// without a sleep rests idle while away, where an ambient line would be due, and says none.</summary>
    [Fact]
    public void WhileAwayAPetRestingIdleSaysNoAmbientLine()
    {
        Start(2, sleeps: false);
        GoAway();
        var away = Now;
        Run(SpeechRules.AmbientRange.Upper + 60);
        Assert.All(Coordinator.Controllers, controller => Assert.Equal(PetAction.Idle, controller.Snapshot.Action));
        Assert.DoesNotContain(_said, line => line.At > away && line.Session.Event == SpeechEvent.Ambient);

        ComeBack();
        Run(SpeechRules.AmbientRange.Upper + 60);
        Assert.Contains(_said, line => line.At > away && line.Session.Event == SpeechEvent.Ambient);
    }

    [Fact]
    public void ExactlyOnePetWelcomesTheUserBackTheOneNearestThePointer()
    {
        Start(3);
        Run(3);
        GoAway();
        Run(60);
        PointAbove(2);
        var nearest = Coordinator.Controllers[2].Pet.Id;

        ComeBack();
        Run(EncounterSession.FloorWait + 3);

        var welcome = Assert.Single(Welcomes);
        Assert.Equal(nearest, welcome.Pet);
        Assert.Contains(welcome.Session.Text, Pool(15, true));
        Assert.Contains("presence: the user is back; welcome by " + nearest, Log);
    }

    /// <summary>p3-5 review I3(a): when the platform cannot read the pointer (the secure desktop) the welcomer is the
    /// first shown pet in library order, not the pet nearest pixel (0,0).</summary>
    [Fact]
    public void WithThePointerUnknownTheFirstPetInLibraryOrderWelcomes()
    {
        // Pixel (0,0) at the right end of the work area, so the pet nearest it is not the first.
        _screens.Primary = new ScreenSpace(new PixelRect(-1920, 0, 1920, 1040), 1.25);
        Start(3);
        GoAway();
        Run(30);
        var origin = _screens.Primary!.CursorPoint(new Avalonia.PixelPoint(0, 0));
        var nearestOrigin = PetCoordinator.Nearest(
            Coordinator.Controllers.Select(controller => (controller.Pet.Id, controller.Window.Frame)).ToArray(), origin);
        Assert.NotEqual(Coordinator.Controllers[0].Pet.Id, nearestOrigin);
        _platform.Pointer.Position = null;

        ComeBack();
        Run(EncounterSession.FloorWait + 3);

        Assert.Equal(Coordinator.Controllers[0].Pet.Id, Assert.Single(Welcomes).Pet);
    }

    [Fact]
    public void TheWelcomeWaitsForTheFloorUpToTwoSeconds()
    {
        Start(2);
        GoAway();
        Run(30);
        PointAbove(0);
        var welcomer = Coordinator.Controllers[0].Pet.Id;
        // Another speaker holds the floor until 1.9 s after the claim; the return is read within a second of it.
        var freeAt = Now + 1.9;
        Assert.True(Coordinator.Floor.Arbiter.Claim("someone", Now, freeAt));

        ComeBack();
        var back = Now;
        Assert.True(freeAt - back > 0.5, "The floor should still be taken when the user is back.");
        Run(EncounterSession.FloorWait + 2);

        var welcome = Assert.Single(Welcomes);
        Assert.Equal(welcomer, welcome.Pet);
        Assert.InRange(welcome.At, freeAt, freeAt + 0.05);
        Assert.True(welcome.At - back <= EncounterSession.FloorWait);
    }

    [Fact]
    public void AWelcomeThatCannotBeSaidWithinTwoSecondsIsDropped()
    {
        Start(2);
        GoAway();
        Run(30);
        var freeAt = Now + 4;
        Assert.True(Coordinator.Floor.Arbiter.Claim("someone", Now, freeAt));

        ComeBack();
        Assert.True(freeAt - Now > EncounterSession.FloorWait);
        Run(10);

        Assert.Empty(Welcomes);
    }

    [Fact]
    public void WithBubblesOffNoWelcomeIsSaidAndNoneIsLeftForLater()
    {
        BubblesOn = false;
        Start(2);
        GoAway();
        Run(30);

        ComeBack();
        Run(3);
        BubblesOn = true;
        Run(10);

        Assert.Empty(Welcomes);
    }

    [Fact]
    public void GoingAwayAgainDropsAWelcomeNotYetSaid()
    {
        Start(2);
        GoAway();
        Run(30);
        Assert.True(Coordinator.Floor.Arbiter.Claim("someone", Now, Now + 5));
        ComeBack();
        GoAway();
        Run(5);
        Assert.Empty(Welcomes);
    }

    // The morning welcome

    [Fact]
    public void TheFirstWelcomeOfALocalMorningIsTheMorningOneOncePerDay()
    {
        _wall.SetLocal(new DateTime(2026, 12, 8, 7, 30, 0));
        Start(2);
        GoAway();
        Run(30);

        ComeBack();
        Run(EncounterSession.FloorWait + 4);
        Assert.True(IsMorningWelcome(Assert.Single(Welcomes).Session.Text));

        // Later the same morning: the general welcome.
        _wall.SetLocal(new DateTime(2026, 12, 8, 9, 0, 0));
        GoAway();
        Run(30);
        ComeBack();
        Run(EncounterSession.FloorWait + 4);
        Assert.Equal(2, Welcomes.Count());
        Assert.Contains(Welcomes.Last().Session.Text, Pool(9, false));

        // Midnight passes; the next morning it is the morning welcome again.
        _wall.SetLocal(new DateTime(2026, 12, 8, 23, 59, 0));
        GoAway();
        Run(30);
        _wall.SetLocal(new DateTime(2026, 12, 9, 6, 15, 0));
        ComeBack();
        Run(EncounterSession.FloorWait + 4);
        Assert.Equal(3, Welcomes.Count());
        Assert.True(IsMorningWelcome(Welcomes.Last().Session.Text));
    }

    // Session lock (p3-5 review I3(b), a Windows addition with no Mac origin). The idle time stays 0 throughout:
    // input on the lock screen or a UAC prompt is not the user being at their desktop.

    /// <summary>Records whether the monitor ever read away while running.</summary>
    private bool RunWatchingAway(double seconds)
    {
        var away = false;
        for (var tick = 0; tick < (int)Math.Round(seconds * 30); tick++)
        {
            Tick();
            away |= Coordinator.Presence!.Current.IsAway;
        }
        return away;
    }

    [Fact]
    public void AThreeSecondUacPromptChangesNothing()
    {
        Start(2);
        Run(5);
        _platform.Locked = true;
        Assert.False(RunWatchingAway(3));
        _platform.Locked = false;
        Assert.False(RunWatchingAway(10));
        Assert.Empty(Welcomes);
        Assert.DoesNotContain("presence: the user is away", Log);
        Assert.All(Coordinator.Controllers, controller => Assert.NotEqual(PetAction.Sleep, controller.Snapshot.Action));
    }

    [Fact]
    public void LockedForAMinuteIsAwayThenOneWelcomeAfterUnlock()
    {
        Start(2);
        Run(5);
        _platform.Locked = true;
        var lockedAt = Now;
        Assert.False(RunWatchingAway(PresenceMonitor.LockedAwayAfter - 1));
        TickUntil(() => Coordinator.Presence!.Current.IsAway);
        Assert.InRange(Now - lockedAt, PresenceMonitor.LockedAwayAfter, PresenceMonitor.LockedAwayAfter + 1.1);
        Run(60 - (Now - lockedAt));
        Assert.True(Coordinator.Presence!.Current.IsAway);
        Assert.Empty(Welcomes);

        _platform.Locked = false;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        Run(EncounterSession.FloorWait + 10);
        Assert.Single(Welcomes);
    }

    [Fact]
    public void ALockWhileAlreadyAwayKeepsTheUserAwayUntilUnlock()
    {
        Start(2);
        GoAway();
        Run(30);
        _platform.Locked = true;
        // Input on the lock screen: the idle time drops, but the session is locked.
        _platform.Idle.Seconds = 0;
        Run(60);
        Assert.True(Coordinator.Presence!.Current.IsAway);
        Assert.Empty(Welcomes);

        _platform.Locked = false;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        Run(EncounterSession.FloorWait + 10);
        Assert.Single(Welcomes);
    }

    [Fact]
    public void LockedAtElevenAndUnlockedAtSixGivesTheMorningWelcomeOnce()
    {
        _wall.SetLocal(new DateTime(2026, 12, 8, 23, 0, 0));
        Start(2);
        Run(5);
        _platform.Locked = true;
        Run(30);
        Assert.True(Coordinator.Presence!.Current.IsAway);
        _wall.SetLocal(new DateTime(2026, 12, 9, 6, 0, 0));
        Run(5);

        _platform.Locked = false;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        Run(EncounterSession.FloorWait + 10);
        Assert.True(IsMorningWelcome(Assert.Single(Welcomes).Session.Text));
    }

    [Fact]
    public void AMorningWelcomeThatWasNeverSaidLeavesTheMorningOneForTheNextReturn()
    {
        _wall.SetLocal(new DateTime(2026, 12, 8, 8, 0, 0));
        BubblesOn = false;
        Start(2);
        GoAway();
        Run(30);
        ComeBack();
        Run(5);
        Assert.Empty(Welcomes);

        BubblesOn = true;
        GoAway();
        Run(30);
        ComeBack();
        Run(EncounterSession.FloorWait + 4);
        Assert.True(IsMorningWelcome(Assert.Single(Welcomes).Session.Text));
    }

    [Fact]
    public void AnAfternoonReturnIsTheGeneralWelcomeAndDoesNotUseUpTheMorning()
    {
        _wall.SetLocal(new DateTime(2026, 12, 8, 15, 0, 0));
        Start(2);
        GoAway();
        Run(30);
        ComeBack();
        Run(EncounterSession.FloorWait + 4);
        Assert.Contains(Assert.Single(Welcomes).Session.Text, Pool(15, true));

        // The clock is set back to that morning (a clock change): the morning welcome was never said that day.
        _wall.SetLocal(new DateTime(2026, 12, 8, 8, 0, 0));
        GoAway();
        Run(30);
        ComeBack();
        Run(EncounterSession.FloorWait + 4);
        Assert.True(IsMorningWelcome(Welcomes.Last().Session.Text));
    }

    [Fact]
    public void AClockSetBackADayMakesTheMorningWelcomeComeAgain()
    {
        _wall.SetLocal(new DateTime(2026, 12, 9, 8, 0, 0));
        Start(2);
        GoAway();
        Run(30);
        ComeBack();
        Run(EncounterSession.FloorWait + 4);
        Assert.True(IsMorningWelcome(Assert.Single(Welcomes).Session.Text));

        // Swift compares local dates only: the day before is another day.
        _wall.SetLocal(new DateTime(2026, 12, 8, 9, 0, 0));
        GoAway();
        Run(30);
        ComeBack();
        Run(EncounterSession.FloorWait + 4);
        Assert.True(IsMorningWelcome(Welcomes.Last().Session.Text));
    }

    // The time of day

    [Fact]
    public void DayPartChangesReachEveryEngine()
    {
        _wall.SetLocal(new DateTime(2026, 12, 8, 10, 59, 0));
        Start(3);
        Assert.All(Coordinator.Controllers, controller => Assert.Equal(DayPart.Morning, controller.Engine.DayPart));

        _wall.SetLocal(new DateTime(2026, 12, 8, 11, 0, 0));
        Run(1.1);
        Assert.All(Coordinator.Controllers, controller =>
        {
            Assert.Equal(11, controller.Hour);
            Assert.Equal(DayPart.Day, controller.Engine.DayPart);
        });

        _wall.SetLocal(new DateTime(2026, 12, 8, 23, 0, 0));
        Run(1.1);
        Assert.All(Coordinator.Controllers, controller => Assert.Equal(DayPart.Night, controller.Engine.DayPart));
    }

    [Fact]
    public void NewPetsStartWithTheCurrentPresenceAndHour()
    {
        _wall.SetLocal(new DateTime(2026, 12, 8, 23, 30, 0));
        _platform.Idle.Seconds = 1000;

        Start(2);

        Assert.All(Coordinator.Controllers, controller =>
        {
            Assert.True(controller.Engine.IsUserAway);
            Assert.False(controller.Engine.CanEncounter);
            Assert.Equal(DayPart.Night, controller.Engine.DayPart);
            Assert.Equal(23, controller.Hour);
        });
    }

    // Coming back after hours

    /// <summary>Review Focus: the machine slept for hours (the monotonic clock jumps, the idle time is huge, then the
    /// user's input): one welcome, the right one, no burst of lines, and no pet jumps.</summary>
    [Fact]
    public void AfterASleepOfHoursThereIsOneWelcomeAndNoBurst()
    {
        _wall.SetLocal(new DateTime(2026, 12, 8, 22, 0, 0));
        Start(3);
        Run(5);
        GoAway();
        Run(60);
        var before = Coordinator.Controllers.Select(controller => controller.Snapshot.X).ToArray();
        var linesBefore = _said.Count;

        // Seven hours of sleep: the next tick comes 7 h later, the user's key press woke the machine.
        _wall.SetLocal(new DateTime(2026, 12, 9, 7, 0, 0));
        _platform.Idle.Seconds = 0;
        Tick(7 * 3600);

        Assert.False(Coordinator.Presence!.Current.IsAway);
        Assert.All(Coordinator.Controllers.Zip(before), pair => Assert.InRange(pair.First.Snapshot.X - pair.Second, -50, 50));
        Run(15);
        var welcome = Assert.Single(Welcomes);
        Assert.True(IsMorningWelcome(welcome.Session.Text));
        // The welcome comes first, and no pet says more than one line: nothing piled up while asleep. (Other pets'
        // ambient lines may follow one at a time: their timers ran out while the user was away, as on the Mac, where
        // nothing re-arms them on the return either.)
        var after = _said.Skip(linesBefore).ToList();
        Assert.Equal(SpeechEvent.WelcomedBack, after[0].Session.Event);
        Assert.All(after.GroupBy(line => line.Pet), lines => Assert.Single(lines));
        Assert.All(Coordinator.Controllers, controller => Assert.Equal(DayPart.Morning, controller.Engine.DayPart));
    }

    [Fact]
    public void AClockJumpWithoutAwayGivesNoWelcome()
    {
        Start(2);
        Run(5);
        _wall.SetLocal(new DateTime(2026, 12, 9, 8, 0, 0));
        Tick(3600);
        Run(10);
        Assert.Empty(Welcomes);
    }

    [Fact]
    public void AFailingIdleSourceChangesNothingAndIsLoggedOnce()
    {
        Start(2);
        _platform.Idle.Throws = true;
        Run(5);
        Assert.False(Coordinator.Presence!.Current.IsAway);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(Log, "presence: a source failed"));
        Assert.Equal(2, Coordinator.Controllers.Count);
    }

    // The demo options

    [Fact]
    public void DemoAwayAndBackScriptOneAwayAndOneWelcome()
    {
        Start(2, new PresenceDemo(awayAfter: 3, backAfter: 40, hour: 8));
        Assert.All(Coordinator.Controllers, controller => Assert.Equal(DayPart.Morning, controller.Engine.DayPart));
        Run(4);
        Assert.True(Coordinator.Presence!.Current.IsAway);
        Run(37);
        Assert.False(Coordinator.Presence.Current.IsAway);
        Run(EncounterSession.FloorWait + 3);
        Assert.True(IsMorningWelcome(Assert.Single(Welcomes).Session.Text));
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
        public PixelPoint? Position { get; set; } = new PixelPoint(-10_000, -10_000);
        public bool AnyButtonDown { get; set; }
    }

    private sealed class FakeScreens : IScreenSource
    {
        public ScreenSpace? Primary { get; set; }

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class FakePetWindows : IPetWindowFactory
    {
        public IPetWindow Create(PetController controller, Action<Exception> onFailure) => new FakePetWindow();
    }

    private sealed class FakePetWindow : IPetWindow
    {
        public PointerType? HeldPointer => null;

        public void DropStalePress()
        {
        }

        public void ShowPet()
        {
        }

        public void HidePet()
        {
        }

        public void Apply(PetFrame frame)
        {
        }

        public void ClosePet()
        {
        }
    }

    private sealed class FakeBubbleWindows : IBubbleWindowFactory
    {
        public IBubbleWindow Create(PetSpeech speech, Action<Exception> onFailure) => new FakeBubbleWindow();
    }

    private sealed class FakeBubbleWindow : IBubbleWindow
    {
        public void Apply(BubbleFrame? frame)
        {
        }

        public void CloseBubble()
        {
        }
    }
}

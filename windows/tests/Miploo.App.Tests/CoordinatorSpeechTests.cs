using Avalonia;
using Avalonia.Controls;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;
using Miploo.Core.Tests;
using PixelRect = Avalonia.PixelRect;
using PointerType = Avalonia.Input.PointerType;

namespace Miploo.App.Tests;

/// <summary>The coordinator's speech wiring with fake windows: one floor for all pets, lazy bubble windows, bubbles
/// off, and what happens to a bubble when its pet or its speech fails.</summary>
public sealed class CoordinatorSpeechTests : IDisposable
{
    private static readonly ScreenSpace Space = new(new PixelRect(0, 0, 1920, 1040), 1.25);

    private readonly TestLibrary _library = new("miploo-coordinator-speech");
    private readonly FakePlatform _platform = new();
    private readonly ManualTickSource _ticks = new();
    private readonly FakePetWindows _windows = new();
    private readonly FakeBubbleWindows _bubbleWindows = new();
    private readonly FakeScreens _screens = new() { Primary = Space };
    private readonly BubbleResources _bubbles = SpeechBubbles.Bundled();
    private readonly TempDirectory _logRoot = new("miploo-coordinator-speech-log");
    private readonly AppLog _log = new();

    public CoordinatorSpeechTests()
    {
        _log.Start(_logRoot.Path);
    }

    public bool BubblesOn { get; set; } = true;

    /// <summary>The language input throws: a speech failure with no line showing.</summary>
    public bool LanguageThrows { get; set; }

    private string Language() => LanguageThrows ? throw new InvalidOperationException("languages broke") : "en";

    public void Dispose()
    {
        _bubbles.Dispose();
        _library.Dispose();
        _logRoot.Dispose();
    }

    private string Log => File.Exists(Path.Combine(_logRoot.Path, AppLog.FileName))
        ? File.ReadAllText(Path.Combine(_logRoot.Path, AppLog.FileName))
        : "";

    private PetCoordinator Start(int pets, string? demo = "Hello!")
    {
        for (var index = 0; index < pets; index++)
        {
            var record = _library.Library.AddPet($"Pet {index + 1}");
            _library.Library.Writing(record.Id, store =>
            {
                TestFrames.Save(store, PetAction.Walk, [TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(4, 4, 12, 10)), TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(4, 3, 12, 11))]);
                TestFrames.Save(store, PetAction.Idle, [TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(4, 4, 12, 10)), TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(4, 3, 12, 11))]);
            });
        }
        var speech = new SpeechWiring(_bubbleWindows, _bubbles, () => BubblesOn, Language, demo);
        var coordinator = new PetCoordinator(_library.Library, _platform, PetSize.Small, _ticks, _windows, _screens,
            _log, () => new SplitMix64(3), speech, presence: AtThreePm);
        coordinator.Start(coordinator.LoadShown());
        return coordinator;
    }

    /// <summary>15:00 local, the user present (the idle time of the fake platform is 0).</summary>
    private static PresenceWiring AtThreePm => new(new FakeWallClock(new DateTime(2026, 12, 8, 15, 0, 0)));

    private void Tick(double seconds)
    {
        var ticks = (int)Math.Round(seconds * 30);
        for (var index = 0; index < ticks; index++)
        {
            _platform.Clock.Seconds += 1.0 / 30;
            _ticks.Fire();
        }
    }

    [Fact]
    public void TheFloorIsSharedSoOnlyOnePetSpeaksAtATime()
    {
        var coordinator = Start(2);

        var bothShown = 0;
        var shown = new HashSet<int>();
        for (var tick = 0; tick < 60; tick++)
        {
            Tick(1.0 / 30);
            var showing = _bubbleWindows.Created.Where(window => window.Visible).ToList();
            bothShown += showing.Count > 1 ? 1 : 0;
            foreach (var window in showing)
            {
                shown.Add(_bubbleWindows.Created.IndexOf(window));
            }
        }

        Assert.Equal(0, bothShown);
        // The demo line: the first pet takes the floor, the other one loses its turn.
        Assert.Single(_bubbleWindows.Created);
        Assert.Equal(coordinator.Speeches[0].Label, _bubbleWindows.Created[0].Label);
        Assert.Equal("Hello!", coordinator.Speeches[0].Session?.Text);
        Assert.Null(coordinator.Speeches[1].Session);
        Assert.Same(coordinator.Floor, coordinator.Floor);
        Assert.True(coordinator.Floor.Arbiter.Holds(coordinator.Speeches[0].Label, _platform.Clock.Seconds));
    }

    [Fact]
    public void TheBubbleWindowIsMadeOnTheFirstBubbleAndHiddenNotClosedAfterIt()
    {
        var coordinator = Start(1);
        Tick(0.5);
        Assert.Empty(_bubbleWindows.Created);

        Tick(1);
        var window = Assert.Single(_bubbleWindows.Created);
        Assert.True(window.Visible);
        Assert.Equal(coordinator.Speeches[0].Frame, window.Applied[^1]);

        Tick(SpeechSession.MaximumLife);
        Assert.Single(_bubbleWindows.Created);
        Assert.False(window.Visible);
        Assert.False(window.Closed);
    }

    [Fact]
    public void SayShowsTheBubbleAtOnce()
    {
        var coordinator = Start(1, demo: null);
        Tick(0.2);

        var session = coordinator.Say(coordinator.Speeches[0].Label, SpeechEvent.WelcomedBack);

        Assert.NotNull(session);
        var window = Assert.Single(_bubbleWindows.Created);
        Assert.True(window.Visible);
        Assert.Null(coordinator.Say("no such pet", SpeechEvent.WelcomedBack));
    }

    [Fact]
    public void WithBubblesOffNoWindowIsEverCreated()
    {
        BubblesOn = false;
        var coordinator = Start(2);

        Tick(400);

        Assert.Empty(_bubbleWindows.Created);
        Assert.Null(coordinator.Say(coordinator.Speeches[0].Label, SpeechEvent.WelcomedBack));
        Assert.Empty(_bubbleWindows.Created);
    }

    [Fact]
    public void TurningBubblesOffHidesTheBubbleInTheSameTickAndFreesTheFloor()
    {
        var coordinator = Start(1);
        Tick(1.2);
        var window = Assert.Single(_bubbleWindows.Created);
        Assert.True(window.Visible);

        BubblesOn = false;
        Tick(1.0 / 30);

        Assert.False(window.Visible);
        Assert.True(coordinator.Floor.Arbiter.Claim("other", _platform.Clock.Seconds, _platform.Clock.Seconds + 1));
    }

    [Fact]
    public void APetHiddenAfterFailuresTakesItsBubbleAndFreesTheFloorInTheSameTick()
    {
        var coordinator = Start(2);
        Tick(1.2);
        var bubble = Assert.Single(_bubbleWindows.Created);
        var label = bubble.Label;
        Assert.True(coordinator.Floor.Arbiter.Holds(label, _platform.Clock.Seconds));

        _windows.Created.Single(window => window.Controller.Pet.Id == label).ThrowOnApply = true;
        Tick(PetCoordinator.FailureLimit / 30.0);

        Assert.DoesNotContain(coordinator.Controllers, controller => controller.Pet.Id == label);
        Assert.True(bubble.Closed);
        Assert.False(coordinator.Floor.Arbiter.Holds(label, _platform.Clock.Seconds));
        // The other pet goes on and can speak: the floor is free.
        Assert.Single(coordinator.Controllers);
        Assert.NotNull(coordinator.Say(coordinator.Speeches[0].Label, SpeechEvent.WelcomedBack));
    }

    [Fact]
    public void AFailingBubbleWindowTurnsOffSpeechForThatPetOnlyAndThePetWalksOn()
    {
        _bubbleWindows.ThrowOnApply = true;
        var coordinator = Start(1);
        var controller = coordinator.Controllers[0];
        var label = controller.Pet.Id;

        Tick(1.2);
        var x = controller.Snapshot.X;
        Tick(10);

        Assert.Single(coordinator.Controllers);
        Assert.Empty(coordinator.Speeches);
        Assert.True(_bubbleWindows.Created[0].Closed);
        Assert.False(coordinator.Floor.Arbiter.Holds(label, _platform.Clock.Seconds));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(Log, "speech turned off after an error"));
        Assert.Contains(_windows.Created[0].Applied, frame => frame.WindowPosition != _windows.Created[0].Applied[0].WindowPosition);
        Assert.NotEqual(x, controller.Snapshot.X);
    }

    [Fact]
    public void ASpeechFailureFreesAFloorClaimTheLineNeverShowedInTheSameTick()
    {
        var coordinator = Start(1, demo: null);
        Tick(0.2);
        var label = coordinator.Speeches[0].Label;
        // As a failure between the floor's Claim and the bubble showing leaves it (PetSpeech.Begin): claimed, no line.
        Assert.True(coordinator.Floor.Arbiter.Claim(label, _platform.Clock.Seconds, _platform.Clock.Seconds + 5));
        Assert.Null(coordinator.Speeches[0].Session);

        LanguageThrows = true;
        // The language source is read at most once a second (p3 final review I1).
        Tick(PetCoordinator.LanguageInterval);

        Assert.Empty(coordinator.Speeches);
        Assert.False(coordinator.Floor.Arbiter.Holds(label, _platform.Clock.Seconds));
        Assert.True(coordinator.Floor.Arbiter.Claim("other", _platform.Clock.Seconds, _platform.Clock.Seconds + 1));
    }

    [Fact]
    public void StoppingClosesTheBubblesAndFreesTheFloor()
    {
        var coordinator = Start(1);
        Tick(1.2);
        var bubble = Assert.Single(_bubbleWindows.Created);

        coordinator.Stop();

        Assert.True(bubble.Closed);
        Assert.True(coordinator.Floor.Arbiter.Claim("other", _platform.Clock.Seconds, _platform.Clock.Seconds + 1));
    }

    [Fact]
    public void BadBubbleResourcesMeanNoBubblesAndOneLogLine()
    {
        using var broken = new BubbleResources(() => throw new InvalidDataException("no sprite"), line => _log.Write(line));
        for (var index = 0; index < 2; index++)
        {
            var record = _library.Library.AddPet($"Pet {index + 1}");
            _library.Library.Writing(record.Id, store =>
                TestFrames.Save(store, PetAction.Walk, [TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(4, 4, 12, 10)), TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(4, 3, 12, 11))]));
        }
        var speech = new SpeechWiring(_bubbleWindows, broken, () => true, () => "en", "Hello!");
        var coordinator = new PetCoordinator(_library.Library, _platform, PetSize.Small, _ticks, _windows, _screens,
            _log, () => new SplitMix64(3), speech);
        coordinator.Start(coordinator.LoadShown());

        Tick(2);
        coordinator.Say(coordinator.Speeches[1].Label, SpeechEvent.WelcomedBack);

        Assert.Empty(_bubbleWindows.Created);
        Assert.Equal(2, coordinator.Controllers.Count);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(Log, "no speech bubbles"));
    }

    private sealed class FakePlatform : IPlatform
    {
        public IWindowStyler Windows { get; } = new FakeStyler();
        public IPointer Pointer { get; } = new FarPointer();
        public ManualClock Clock { get; } = new() { Seconds = 100 };
        IMonotonicClock IPlatform.Clock => Clock;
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

    private sealed class FarPointer : IPointer
    {
        public PixelPoint? Position => new PixelPoint(-10_000, -10_000);
        public bool AnyButtonDown => false;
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
        public List<PetFrame> Applied { get; } = [];
        public bool ThrowOnApply { get; set; }
        public PointerType? HeldPointer => null;

        public void DropStalePress()
        {
        }

        public void ShowPet() => Apply(Controller.Frame);

        public void HidePet()
        {
        }

        public void Apply(PetFrame frame)
        {
            if (ThrowOnApply)
            {
                throw new InvalidOperationException("window gone");
            }
            Applied.Add(frame);
        }

        public void ClosePet()
        {
        }
    }

    private sealed class FakeBubbleWindows : IBubbleWindowFactory
    {
        public List<FakeBubbleWindow> Created { get; } = [];
        public bool ThrowOnApply { get; set; }

        public IBubbleWindow Create(PetSpeech speech, Action<Exception> onFailure)
        {
            var window = new FakeBubbleWindow(speech.Label, this);
            Created.Add(window);
            return window;
        }
    }

    private sealed class FakeBubbleWindow(string label, FakeBubbleWindows factory) : IBubbleWindow
    {
        public string Label { get; } = label;
        public List<BubbleFrame?> Applied { get; } = [];
        public bool Visible { get; private set; }
        public bool Closed { get; private set; }

        public void Apply(BubbleFrame? frame)
        {
            if (factory.ThrowOnApply)
            {
                throw new InvalidOperationException("bubble window gone");
            }
            Assert.False(Closed, "A closed bubble window was used.");
            Applied.Add(frame);
            Visible = frame is not null;
        }

        public void CloseBubble()
        {
            Closed = true;
            Visible = false;
        }
    }
}

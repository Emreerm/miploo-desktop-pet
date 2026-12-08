using Avalonia;
using Avalonia.Controls;
using PointerType = Avalonia.Input.PointerType;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;
using Miploo.Core.Tests;
using PixelRect = Avalonia.PixelRect;

namespace Miploo.App.Tests;

public sealed class PetCoordinatorTests : IDisposable
{
    private static readonly ScreenSpace Space = new(new PixelRect(0, 0, 1920, 1040), 1.25);

    private readonly TestLibrary _library = new("miploo-coordinator");
    private readonly FakePlatform _platform = new();
    private readonly ManualTickSource _ticks = new();
    private readonly FakeWindows _windows = new();
    private readonly FakeScreens _screens = new() { Primary = Space };
    private readonly string _logRoot = Path.Combine(Path.GetTempPath(), $"miploo-coordinator-log-{Guid.NewGuid():N}");
    private readonly AppLog _log = new();

    public PetCoordinatorTests()
    {
        _log.Start(_logRoot);
    }

    public void Dispose()
    {
        _library.Dispose();
        try
        {
            Directory.Delete(_logRoot, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private string Log => File.Exists(Path.Combine(_logRoot, AppLog.FileName)) ? File.ReadAllText(Path.Combine(_logRoot, AppLog.FileName)) : "";

    private PetCoordinator Coordinator(PetSize size = PetSize.Medium) =>
        new(_library.Library, _platform, size, _ticks, _windows, _screens, _log, () => new SplitMix64(3));

    private string AddPet(string name, bool withWalk = true)
    {
        var record = _library.Library.AddPet(name);
        if (withWalk)
        {
            _library.Library.Writing(record.Id, store =>
            {
                TestFrames.Save(store, PetAction.Walk, [
                    TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(4, 4, 12, 10)),
                    TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(4, 3, 12, 11)),
                ]);
                TestFrames.Save(store, PetAction.Idle, [
                    TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(4, 4, 12, 10)),
                    TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(5, 4, 12, 10)),
                ]);
            });
        }
        return record.Id;
    }

    [Fact]
    public void EveryShownPetGetsOneControllerAndOneShownWindow()
    {
        var first = AddPet("Ada");
        var second = AddPet("Bob");
        var coordinator = Coordinator();
        var pets = coordinator.LoadShown();
        Assert.Equal([first, second], pets.Select(pet => pet.Id));

        coordinator.Start(pets);

        Assert.Equal([first, second], coordinator.Controllers.Select(controller => controller.Pet.Id));
        Assert.Equal(2, _windows.Created.Count);
        Assert.All(_windows.Created, window => Assert.True(window.Shown));
        Assert.Same(coordinator.Controllers[0], _windows.Created[0].Controller);
        Assert.True(_ticks.IsRunning);
        Assert.Contains($"pet started: id={first}; frames: walk 2, idle 2; skipped: none", Log);
        Assert.Contains("screen: primary work area x=0 y=0 1920x1040 px; scale=1.25", Log);
    }

    [Fact]
    public void HiddenPetsAreNotShown()
    {
        var shown = AddPet("Ada");
        var hidden = AddPet("Bob");
        _library.Library.SetHidden(true, hidden);

        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());

        Assert.Equal([shown], coordinator.Controllers.Select(controller => controller.Pet.Id));
        Assert.Single(_windows.Created);
    }

    [Fact]
    public void APetThatFailsToLoadIsLoggedAndSkipped()
    {
        var empty = AddPet("Ada", withWalk: false);
        var broken = AddPet("Bob");
        File.WriteAllText(Path.Combine(_library.FolderOf(broken), "pet.json"), "{ not json");
        var good = AddPet("Cem");

        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());

        Assert.Equal([good], coordinator.Controllers.Select(controller => controller.Pet.Id));
        Assert.Contains($"pet {empty}: not shown", Log);
        Assert.Contains($"pet {broken}: could not read pet.json", Log);
        Assert.Contains($"pet {broken}: not shown", Log);
    }

    [Fact]
    public void AtMostTheLibraryLimitIsShownInLibraryOrder()
    {
        var ids = Enumerable.Range(0, PetLibrary.MaximumPets).Select(index => AddPet($"Pet {index + 10}")).ToArray();
        var coordinator = Coordinator();
        var pets = coordinator.LoadShown();
        Assert.Equal(ids, pets.Select(pet => pet.Id));
    }

    [Fact]
    public void StartPositionsAreSpreadOverThePrimaryScreen()
    {
        AddPet("Ada");
        AddPet("Bob");
        AddPet("Cem");
        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());

        var visible = Space.VisibleFrame;
        var expected = SpawnLayout.Positions(3, [], visible.MinX, visible.MaxX);
        Assert.Equal(expected, coordinator.Controllers.Select(controller => controller.Snapshot.X));
        Assert.Equal(3, coordinator.Controllers.Select(controller => controller.Window.Position.X).Distinct().Count());
    }

    [Fact]
    public void EachTickAppliesTheControllersFrame()
    {
        AddPet("Ada");
        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());
        var window = _windows.Created[0];
        _platform.Pointer.Position = new PixelPoint(5, 5);

        _platform.Clock.Seconds = 10;
        _ticks.Fire();
        _platform.Clock.Seconds = 10 + 1.0 / 30;
        _ticks.Fire();

        // One frame when shown, then one per tick.
        Assert.Equal(3, window.Applied.Count);
        Assert.Equal(coordinator.Controllers[0].Frame, window.Applied[^1]);
    }

    private void FireTicks(int count, double from = 1)
    {
        for (var i = 0; i < count; i++)
        {
            _platform.Clock.Seconds = from + i / 30.0;
            _ticks.Fire();
        }
    }

    private int LinesContaining(string text) =>
        Log.Split('\n').Count(line => line.Contains(text, StringComparison.Ordinal));

    [Fact]
    public void APetWhoseTickKeepsFailingIsHiddenAndTheOthersGoOn()
    {
        var first = AddPet("Ada");
        AddPet("Bob");
        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());
        var failing = _windows.Created[0];
        failing.ThrowOnApply = true;

        FireTicks(PetCoordinator.FailureLimit - 1);
        Assert.False(failing.Closed);
        Assert.Equal(2, coordinator.Controllers.Count);

        FireTicks(1, from: 5);

        Assert.True(failing.Closed);
        Assert.Single(coordinator.Controllers);
        Assert.Equal(1 + PetCoordinator.FailureLimit, _windows.Created[1].Applied.Count);
        // Thirty failures in one second: one error line, one hidden line.
        Assert.Equal(1, LinesContaining($"pet {first}: error (InvalidOperationException: window gone)"));
        Assert.Equal(1, LinesContaining($"pet {first}: hidden after an error"));
        Assert.True(_ticks.IsRunning);
    }

    [Fact]
    public void AGoodTickClearsTheFailureCount()
    {
        AddPet("Ada");
        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());
        var window = _windows.Created[0];

        for (var round = 0; round < 3; round++)
        {
            window.ThrowOnApply = true;
            FireTicks(PetCoordinator.FailureLimit - 1, from: 1 + round);
            window.ThrowOnApply = false;
            _platform.Pointer.Position = new PixelPoint(round, 0); // A new frame, so the window applies it.
            FireTicks(1, from: 1.99 + round);
        }

        Assert.False(window.Closed);
        Assert.Single(coordinator.Controllers);
    }

    [Fact]
    public void AnInputFailureIsLoggedAndThePetStays()
    {
        var id = AddPet("Ada");
        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());

        _windows.Created[0].OnFailure(new InvalidOperationException("boom"));

        Assert.False(_windows.Created[0].Closed);
        Assert.Single(coordinator.Controllers);
        Assert.Contains($"pet {id}: error (InvalidOperationException: boom)", Log);
    }

    [Fact]
    public void RepeatedInputFailuresHideThePet()
    {
        AddPet("Ada");
        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());

        for (var i = 0; i < PetCoordinator.FailureLimit; i++)
        {
            _windows.Created[0].OnFailure(new InvalidOperationException("boom"));
        }

        Assert.True(_windows.Created[0].Closed);
        Assert.Empty(coordinator.Controllers);
        Assert.False(_ticks.IsRunning);
        Assert.Contains("hidden after an error (InvalidOperationException: boom)", Log);
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    [InlineData(PointerType.Mouse, false, false)]
    [InlineData(PointerType.Mouse, true, true)]
    [InlineData(PointerType.Touch, false, true)]
    [InlineData(PointerType.Touch, true, true)]
    [InlineData(PointerType.Pen, false, true)]
    [InlineData(PointerType.Pen, true, true)]
    public void OnlyAHeldTouchOrPenPressOverridesThePoll(PointerType? held, bool polled, bool expected) =>
        Assert.Equal(expected, PetCoordinator.ButtonDownForTick(held, polled));

    /// <summary>Starts a drag on the only pet, as the window would for a press of <paramref name="type"/>.</summary>
    private (PetController Controller, FakeWindow Window) StartDrag(PointerType type)
    {
        AddPet("Ada");
        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());
        var controller = coordinator.Controllers[0];
        var window = _windows.Created[0];
        FireTicks(1);
        var area = Space.ToWindowPixels(controller.HitRect, controller.Window);
        var down = new PixelPoint(controller.Frame.WindowPosition.X + area.X + area.Width / 2,
            controller.Frame.WindowPosition.Y + area.Y + area.Height / 2);
        _platform.Pointer.Position = down;
        _platform.Pointer.AnyButtonDown = true;
        controller.PointerPressed(down);
        window.HeldPointer = type;
        var moved = new PixelPoint(down.X + 20, down.Y - 20);
        _platform.Pointer.Position = moved;
        controller.PointerMoved(moved);
        Assert.True(controller.IsDragging);
        return (controller, window);
    }

    /// <summary>Touch and pen: Windows can poll the left button as up while a finger drags the pet. While the window
    /// holds the touch press, ticks keep the drag going; once it lets go, the polled "up" ends it.</summary>
    [Theory]
    [InlineData(PointerType.Touch)]
    [InlineData(PointerType.Pen)]
    public void ATouchDragSurvivesAPolledButtonUp(PointerType type)
    {
        var (controller, window) = StartDrag(type);

        _platform.Pointer.AnyButtonDown = false; // What GetAsyncKeyState may say during a touch drag.
        FireTicks(5, from: 2);
        Assert.True(controller.IsDragging);
        Assert.Equal(0, window.StaleDrops);

        window.HeldPointer = null; // The release event.
        FireTicks(1, from: 3);
        Assert.False(controller.IsDragging);
    }

    /// <summary>A mouse drag whose release and capture-lost were both missed: the window still believes it holds the
    /// press, but the poll says up, so the next tick ends the drag and the window's stale press is dropped (capture
    /// released), so the pet does not stay stuck to the cursor.</summary>
    [Fact]
    public void AMouseDragWithALostReleaseEndsOnTheNextTick()
    {
        var (controller, window) = StartDrag(PointerType.Mouse);

        _platform.Pointer.AnyButtonDown = false;
        FireTicks(1, from: 2);

        Assert.False(controller.IsDragging);
        Assert.False(controller.IsPressed);
        Assert.Equal(1, window.StaleDrops);
        Assert.Null(window.HeldPointer);
    }

    [Fact]
    public void AHeldMouseDragGoesOnWhileTheButtonIsDown()
    {
        var (controller, window) = StartDrag(PointerType.Mouse);
        FireTicks(5, from: 2);
        Assert.True(controller.IsDragging);
        Assert.Equal(0, window.StaleDrops);
    }

    [Fact]
    public void AScreenChangeReLaysOutEveryPet()
    {
        AddPet("Ada");
        AddPet("Bob");
        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());
        var moved = new ScreenSpace(new PixelRect(0, 0, 2560, 1380), 1.5);

        _screens.Primary = moved;
        _screens.RaiseChanged();

        Assert.All(coordinator.Controllers, controller => Assert.Same(moved, controller.Space));
        foreach (var (window, controller) in _windows.Created.Zip(coordinator.Controllers))
        {
            Assert.Equal(controller.Frame, window.Applied[^1]);
            Assert.Equal(moved.WorkArea.Bottom,
                controller.Window.Position.Y + controller.Window.PixelSize.Height - controller.Window.FeetInsetPixels);
        }
        Assert.Contains("screen: primary work area x=0 y=0 2560x1380 px; scale=1.5", Log);
    }

    [Fact]
    public void WithoutAScreenPetsWaitForOne()
    {
        AddPet("Ada");
        _screens.Primary = null;
        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());
        Assert.Empty(coordinator.Controllers);

        _screens.Primary = Space;
        _screens.RaiseChanged();

        Assert.Single(coordinator.Controllers);
        Assert.True(_windows.Created[0].Shown);
    }

    [Fact]
    public void ThePetSizeSettingIsUsed()
    {
        AddPet("Ada");
        var coordinator = Coordinator(PetSize.Large);
        coordinator.Start(coordinator.LoadShown());
        Assert.Equal(PetSize.Large, coordinator.Controllers[0].Size);
    }

    [Fact]
    public void StoppingClosesEveryWindowAndTheTimer()
    {
        AddPet("Ada");
        AddPet("Bob");
        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());

        coordinator.Stop();

        Assert.All(_windows.Created, window => Assert.True(window.Closed));
        Assert.False(_ticks.IsRunning);
        _screens.RaiseChanged();
        Assert.All(_windows.Created, window => Assert.Single(window.Applied));
    }

    [Fact]
    public void AnEmptyLibraryShowsNothing()
    {
        var coordinator = Coordinator();
        coordinator.Start(coordinator.LoadShown());
        Assert.Empty(coordinator.Controllers);
        Assert.False(_ticks.IsRunning);
    }

    private sealed class FakePlatform : IPlatform
    {
        public FakeStyler Styler { get; } = new();
        public IWindowStyler Windows => Styler;
        public FakePointer Pointer { get; } = new();
        IPointer IPlatform.Pointer => Pointer;
        public ManualClock Clock { get; } = new();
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

    private sealed class FakePointer : IPointer
    {
        public PixelPoint? Position { get; set; } = new PixelPoint(0, 0);
        public bool AnyButtonDown { get; set; }
    }

    private sealed class FakeScreens : IScreenSource
    {
        public ScreenSpace? Primary { get; set; }

        public event EventHandler? Changed;

        public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class FakeWindows : IPetWindowFactory
    {
        public List<FakeWindow> Created { get; } = [];

        public IPetWindow Create(PetController controller, Action<Exception> onFailure)
        {
            var window = new FakeWindow(controller, onFailure);
            Created.Add(window);
            return window;
        }
    }

    private sealed class FakeWindow(PetController controller, Action<Exception> onFailure) : IPetWindow
    {
        public PetController Controller { get; } = controller;
        public Action<Exception> OnFailure { get; } = onFailure;
        public List<PetFrame> Applied { get; } = [];
        public bool Shown { get; private set; }
        public bool Closed { get; private set; }
        public bool ThrowOnApply { get; set; }
        public PointerType? HeldPointer { get; set; }
        public int StaleDrops { get; private set; }

        public void DropStalePress()
        {
            StaleDrops++;
            HeldPointer = null;
        }

        public void ShowPet()
        {
            Apply(Controller.Frame);
            Shown = true;
        }

        public void HidePet() => Shown = false;

        public void Apply(PetFrame frame)
        {
            if (ThrowOnApply)
            {
                throw new InvalidOperationException("window gone");
            }
            Applied.Add(frame);
        }

        public void ClosePet() => Closed = true;
    }
}

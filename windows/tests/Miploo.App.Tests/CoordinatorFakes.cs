using System.Collections.Concurrent;
using Avalonia.Controls;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;
using PixelRect = Avalonia.PixelRect;
using PointerType = Avalonia.Input.PointerType;
using ScreenPixelPoint = Avalonia.PixelPoint;

namespace Miploo.App.Tests;

// The one harness for the coordinator suites (PetCoordinatorTests, CoordinatorSpeechTests, EncountersTests,
// PresenceTests, FullScreenTests, LiveSettingsTests): fakes for every port the coordinator has, each with the
// switchable failures and the records the suites assert on. No window opens; time, idle, the cover and the lock are
// set by the test.

/// <summary>The platform as the coordinator sees it. The clock starts at 100 s and the pointer far off every screen.
/// </summary>
internal sealed class FakePlatform : IPlatform
{
    private readonly AlternatingWatch _fullScreen;

    public FakePlatform()
    {
        _fullScreen = new AlternatingWatch(this);
    }

    public FakeStyler Styler { get; } = new();
    public IWindowStyler Windows => Styler;
    public MovablePointer Pointer { get; } = new();
    IPointer IPlatform.Pointer => Pointer;
    public ManualClock Clock { get; } = new() { Seconds = 100 };
    IMonotonicClock IPlatform.Clock => Clock;
    public FakeIdleTime Idle { get; } = new();
    IIdleTime IPlatform.IdleTime => Idle;
    public FakeFullScreenWatch Watch { get; } = new();
    IFullScreenWatch IPlatform.FullScreen => _fullScreen;

    /// <summary>Every read of the watch reports a new foreground window (two covering windows taking turns).</summary>
    public bool Alternating { get; set; }

    public bool Locked { get; set; }
    bool IPlatform.SessionLocked => Locked;
    public ISingleInstance SingleInstance => throw new NotSupportedException();
    public IReadOnlyList<string> PreferredUiLanguages() => [];
    public string DescribeGraphics() => "";

    /// <summary><see cref="Watch"/>, moving to a new foreground window after each read while
    /// <see cref="Alternating"/>.</summary>
    private sealed class AlternatingWatch(FakePlatform platform) : IFullScreenWatch
    {
        public FullScreenCover Cover => platform.Watch.Cover;

        public FullScreenReading Read()
        {
            var reading = platform.Watch.Read();
            if (platform.Alternating)
            {
                platform.Watch.Window++;
            }
            return reading;
        }

        public string? Describe(FullScreenReading reading) => ((IFullScreenWatch)platform.Watch).Describe(reading);
    }
}

internal sealed class FakeStyler : IWindowStyler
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

internal sealed class MovablePointer : IPointer
{
    private ScreenPixelPoint? _position = new ScreenPixelPoint(-10_000, -10_000);

    public ScreenPixelPoint? Position
    {
        get => Throws ? throw new InvalidOperationException("pointer broke") : _position;
        set => _position = value;
    }

    public bool AnyButtonDown { get; set; }

    /// <summary>Makes reading <see cref="Position"/> throw.</summary>
    public bool Throws { get; set; }
}

internal sealed class FakeScreens : IScreenSource
{
    public ScreenSpace? Primary { get; set; }

    public event EventHandler? Changed;

    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>Sets the primary screen and raises <see cref="Changed"/>.</summary>
    public void Change(ScreenSpace? primary)
    {
        Primary = primary;
        RaiseChanged();
    }
}

internal sealed class FakePetWindows : IPetWindowFactory
{
    public List<FakePetWindow> Created { get; } = [];

    public IPetWindow Create(PetController controller, Action<Exception> onFailure)
    {
        var window = new FakePetWindow(controller, onFailure);
        Created.Add(window);
        return window;
    }
}

internal sealed class FakePetWindow(PetController controller, Action<Exception> onFailure) : IPetWindow
{
    public PetController Controller { get; } = controller;

    /// <summary>The coordinator's failure callback, for the test to call as the real window's input handler would.
    /// </summary>
    public Action<Exception> OnFailure { get; } = onFailure;

    /// <summary>Every frame given, by <see cref="ShowPet"/> and by <see cref="Apply"/>.</summary>
    public List<PetFrame> Applied { get; } = [];

    /// <summary>Calls of <see cref="Apply"/> only.</summary>
    public int Applies { get; private set; }

    public PetFrame? LastApplied { get; private set; }

    /// <summary>The frame of the last <see cref="ShowPet"/>.</summary>
    public PetFrame? ShownFrame { get; private set; }

    public bool Visible { get; private set; }
    public bool Shown => Visible;
    public bool Closed { get; private set; }
    public int Shows { get; private set; }

    /// <summary>Hides of a visible window (the real window does nothing when already hidden).</summary>
    public int Hides { get; private set; }

    /// <summary>Makes <see cref="ShowPet"/> and <see cref="Apply"/> throw (the window gone).</summary>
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
        Record(Controller.Frame);
        ShownFrame = Controller.Frame;
        Visible = true;
        Shows++;
    }

    /// <summary>Makes <see cref="HidePet"/> throw.</summary>
    public bool ThrowOnHide { get; set; }

    public void HidePet()
    {
        if (ThrowOnHide)
        {
            throw new InvalidOperationException("window cannot hide");
        }
        if (!Visible)
        {
            return;
        }
        Visible = false;
        Hides++;
    }

    public void Apply(PetFrame frame)
    {
        Record(frame);
        Applies++;
    }

    public void ClosePet()
    {
        Closed = true;
        Visible = false;
    }

    private void Record(PetFrame frame)
    {
        if (ThrowOnApply)
        {
            throw new InvalidOperationException("window gone");
        }
        Applied.Add(frame);
        LastApplied = frame;
    }
}

internal sealed class FakeBubbleWindows : IBubbleWindowFactory
{
    public List<FakeBubbleWindow> Created { get; } = [];

    /// <summary>Makes every bubble window's <see cref="FakeBubbleWindow.Apply"/> throw (the window gone).</summary>
    public bool ThrowOnApply { get; set; }

    public IBubbleWindow Create(PetSpeech speech, Action<Exception> onFailure)
    {
        var window = new FakeBubbleWindow(speech.Label, this);
        Created.Add(window);
        return window;
    }
}

internal sealed class FakeBubbleWindow(string label, FakeBubbleWindows factory) : IBubbleWindow
{
    public string Label { get; } = label;

    /// <summary>Every frame given, null for hidden.</summary>
    public List<BubbleFrame?> Applied { get; } = [];

    /// <summary>The last bubble shown (not cleared by a hide).</summary>
    public BubbleFrame? Last { get; private set; }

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
        if (frame is not null)
        {
            Last = frame;
        }
    }

    public void CloseBubble()
    {
        Closed = true;
        Visible = false;
    }
}

/// <summary>The UI thread is the thread that made this; posted work runs when the test calls
/// <see cref="RunPending"/>.</summary>
internal sealed class FakeUiThread : IUiThread
{
    private readonly int _owner = Environment.CurrentManagedThreadId;
    private readonly ConcurrentQueue<Action> _posted = new();

    public int Pending => _posted.Count;

    public bool CheckAccess() => Environment.CurrentManagedThreadId == _owner;

    public void Post(Action action) => _posted.Enqueue(action);

    public void RunPending()
    {
        Assert.True(CheckAccess());
        while (_posted.TryDequeue(out var action))
        {
            action();
        }
    }
}

/// <summary>Probes and readers the coordinator suites share.</summary>
internal static class CoordinatorProbe
{
    /// <summary>Nobody holds the floor (a probe at time 0 gets it: any claim ends after 0).</summary>
    public static bool FloorIsFree(PetCoordinator coordinator)
    {
        var free = coordinator.Floor.Arbiter.Claim("probe", 0, 0);
        coordinator.Floor.Arbiter.Release("probe");
        return free;
    }

    /// <summary>The app log written under <paramref name="root"/>; empty before the first line.</summary>
    public static string Log(string root)
    {
        var path = Path.Combine(root, AppLog.FileName);
        return File.Exists(path) ? File.ReadAllText(path) : "";
    }

    /// <summary>Lines of <paramref name="log"/> that contain <paramref name="text"/>.</summary>
    public static int Count(string log, string text) =>
        log.Split('\n').Count(line => line.Contains(text, StringComparison.Ordinal));
}

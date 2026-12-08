using Avalonia.Input;
using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>A pet's window as the coordinator sees it. The real one is <c>Views.PetWindow</c>; tests use a fake.</summary>
public interface IPetWindow
{
    /// <summary>Applies the controller's current frame and shows the window without activating it.</summary>
    void ShowPet();

    /// <summary>Applies <paramref name="frame"/> (position, size, bitmap, region, click-through); does nothing when it
    /// equals the last applied frame.</summary>
    void Apply(PetFrame frame);

    /// <summary>Closes the window for good and releases its bitmaps.</summary>
    void ClosePet();

    /// <summary>The pointer type of a press the window forwarded to the controller and holds captured, until the
    /// release, the capture is lost, or <see cref="DropStalePress"/>; null while none is held.</summary>
    PointerType? HeldPointer { get; }

    /// <summary>Forgets a held press the controller no longer has (it ended the press itself, for example on a polled
    /// button-up) and releases the pointer capture.</summary>
    void DropStalePress();
}

public interface IPetWindowFactory
{
    /// <summary>A window for <paramref name="controller"/>'s pet, not yet shown. The window forwards pointer input to
    /// the controller and reports anything that throws while doing so to <paramref name="onFailure"/>.</summary>
    IPetWindow Create(PetController controller, Action<Exception> onFailure);
}

/// <summary>The primary screen as a <see cref="ScreenSpace"/>, and a signal when screens change (resolution, display
/// scale, taskbar moved or resized).</summary>
public interface IScreenSource
{
    /// <summary>The primary screen's work area and scale; null when there is no usable screen.</summary>
    ScreenSpace? Primary { get; }

    event EventHandler? Changed;
}

/// <summary>Runs one <see cref="PetController"/> and one window per shown pet, all stepped by one shared
/// <see cref="PetTicker"/> (Swift <c>PetCoordinator</c>, without encounters, presence, speech and the tour).</summary>
/// <remarks>
/// <para>Shown pets are the library's pets not marked hidden in <c>pets.json</c>, at most
/// <see cref="PetLibrary.MaximumPets"/>, in library order. They are read once (<see cref="LoadShown"/>, off the UI
/// thread) and started once (<see cref="Start"/>, on the UI thread): changes to the library made while the app runs
/// are seen at the next launch.</para>
/// <para>Nothing a pet does stops the app or the other pets: a pet that fails to load or to start is logged and left
/// out. An exception from a pet's tick, input handling or screen change is logged (through an
/// <see cref="ErrorThrottle"/>: the first of each message at once, then at most once a minute with a count) and the
/// pet goes on; after <see cref="FailureLimit"/> failures in a row without a good tick in between it is hidden (its
/// window closed, its ticks stopped).</para>
/// <para>Not thread-safe except <see cref="LoadShown"/>: use it on the UI thread.</para>
/// </remarks>
public sealed class PetCoordinator
{
    private readonly PetLibrary _library;
    private readonly IPlatform _platform;
    private readonly IPetWindowFactory _windows;
    private readonly IScreenSource _screens;
    private readonly AppLog? _log;
    private readonly Func<IRandomSource> _random;
    private readonly PetTicker _ticker;
    private readonly List<Entry> _entries = [];
    private IReadOnlyList<LoadedPet>? _pending;
    private ScreenSpace? _space;
    private readonly ErrorThrottle _errors;
    private bool _started;
    private bool _stopped;

    /// <summary>Failures in a row (about one second of ticks) after which a pet is hidden.</summary>
    public const int FailureLimit = 30;

    /// <param name="library">The pet library, read by <see cref="LoadShown"/>.</param>
    /// <param name="platform">Clock, pointer and window styles.</param>
    /// <param name="size">The Pet Size setting.</param>
    /// <param name="ticks">The timer behind the shared ticker (Avalonia's dispatcher timer in the app).</param>
    /// <param name="windows">Makes each pet's window.</param>
    /// <param name="screens">The primary screen and its changes.</param>
    /// <param name="log">Diagnostic log; null logs nothing.</param>
    /// <param name="random">Each pet engine's random source; the system's by default.</param>
    public PetCoordinator(PetLibrary library, IPlatform platform, PetSize size, ITickSource ticks,
                          IPetWindowFactory windows, IScreenSource screens, AppLog? log = null,
                          Func<IRandomSource>? random = null)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(ticks);
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(screens);
        _ = size.WalkHeightPoints; // Rejects an unknown size now.
        _library = library;
        _platform = platform;
        Size = size;
        _windows = windows;
        _screens = screens;
        _log = log;
        _random = random ?? (() => new SystemRandomSource());
        _ticker = new PetTicker(platform.Clock, ticks);
        _errors = new ErrorThrottle(() => platform.Clock.Seconds, line => _log?.Write(line));
        // Steps catch their own exceptions; this hears anything else the ticker runs (later after-tick work).
        _ticker.OnError = error => _errors.Report($"ticker|{error.GetType().Name}|{error.Message}",
            FormattableString.Invariant($"ticker: {error.GetType().Name}: {error.Message}"));
    }

    public PetSize Size { get; }

    /// <summary>The running pets' controllers, in library order.</summary>
    public IReadOnlyList<PetController> Controllers => _entries.Select(entry => entry.Controller).ToArray();

    /// <summary>The shared ticker (for later after-tick work: encounters, presence, the tour).</summary>
    public PetTicker Ticker => _ticker;

    /// <summary>Reads the library and loads every shown pet (not hidden, at most <see cref="PetLibrary.MaximumPets"/>,
    /// library order). A pet that cannot be loaded is logged and left out. Slow (decodes every frame): call it off
    /// the UI thread; it touches no coordinator state.</summary>
    /// <exception cref="Exception">Reading the library index failed (<see cref="PetLibrary.Pets"/>); no pet is
    /// loaded.</exception>
    public IReadOnlyList<LoadedPet> LoadShown()
    {
        var shown = _library.Pets().Where(record => record.IsShown(allHidden: false)).Take(PetLibrary.MaximumPets);
        var pets = new List<LoadedPet>();
        foreach (var record in shown)
        {
            try
            {
                var pet = PetLoader.Load(_library.Store(record.Id), (action, error) =>
                    Write($"pet {record.Id}: could not read {(action is { } a ? a.RawValue : "pet.json")} ({error.GetType().Name})"));
                if (pet is null)
                {
                    Write($"pet {record.Id}: not shown, it has no usable walk");
                    continue;
                }
                pets.Add(pet);
            }
            catch (Exception error)
            {
                Write($"pet {record.Id}: not shown, loading failed ({error.GetType().Name}: {error.Message})");
            }
        }
        return pets;
    }

    /// <summary>Starts a controller and a window for each of <paramref name="pets"/> (from <see cref="LoadShown"/>),
    /// spread over the primary screen with <see cref="SpawnLayout"/>, and starts following screen changes. Without a
    /// usable screen the pets wait for the next screen change. Call once.</summary>
    public void Start(IReadOnlyList<LoadedPet> pets)
    {
        ArgumentNullException.ThrowIfNull(pets);
        if (_started || _stopped)
        {
            throw new InvalidOperationException("The coordinator was already started.");
        }
        _started = true;
        _screens.Changed += OnScreensChanged;
        _pending = pets;
        _space = _screens.Primary;
        LogSpace();
        StartPending();
    }

    /// <summary>Closes every window and stops the ticker.</summary>
    public void Stop()
    {
        if (_stopped)
        {
            return;
        }
        _stopped = true;
        _screens.Changed -= OnScreensChanged;
        _ticker.Stop();
        foreach (var entry in _entries.ToArray())
        {
            Close(entry);
        }
        _entries.Clear();
        _pending = null;
    }

    private void StartPending()
    {
        if (_pending is not { } pets || _space is not { } space)
        {
            return;
        }
        _pending = null;
        var visible = space.VisibleFrame;
        var starts = SpawnLayout.Positions(pets.Count, _entries.Select(entry => entry.Controller.Snapshot.X),
            visible.MinX, visible.MaxX);
        for (var index = 0; index < pets.Count; index++)
        {
            StartPet(pets[index], space, index < starts.Count ? starts[index] : double.NaN);
        }
    }

    private void StartPet(LoadedPet pet, ScreenSpace space, double startX)
    {
        Entry? entry = null;
        try
        {
            var controller = new PetController(pet, Size, space, startX, _random());
            entry = new Entry(pet.Id, controller);
            var current = entry;
            entry.Window = _windows.Create(controller, error => Failed(current, error));
            _entries.Add(entry);
            entry.Window.ShowPet();
            _ticker.Add(entry, tick => Step(current, tick));
            LogStarted(pet);
        }
        catch (Exception error)
        {
            if (entry is not null)
            {
                Fail(entry, error);
            }
            else
            {
                Write($"pet {pet.Id}: not shown, starting failed ({error.GetType().Name}: {error.Message})");
            }
        }
    }

    /// <summary>One tick of one pet. Wiring from the ticker: the first tick after the timer (re)started only lays
    /// out.</summary>
    private void Step(Entry entry, PetTick tick)
    {
        if (entry.Failed)
        {
            return;
        }
        try
        {
            if (tick.IsFirst)
            {
                entry.Controller.ResetClock();
            }
            var pointer = _platform.Pointer;
            var down = ButtonDownForTick(entry.Window?.HeldPointer, pointer.AnyButtonDown);
            var frame = entry.Controller.Tick(tick.Now, pointer.Position, down);
            entry.Window?.Apply(frame);
            if (entry.Window is { HeldPointer: not null } window && !entry.Controller.IsPressed
                && !entry.Controller.IsDragging)
            {
                window.DropStalePress();
            }
            entry.Failures = 0;
        }
        catch (Exception error)
        {
            Failed(entry, error);
        }
    }

    /// <summary>The button state a tick hands the controller. For a touch or pen press the window holds captured, the
    /// press is still on whatever the poll says: on Windows <c>GetAsyncKeyState(VK_LBUTTON)</c> can read "up" while a
    /// finger or pen is down, which would end every touch drag after one tick; the window's release and capture-lost
    /// events end such a press. For the mouse, and with no held press, the poll decides: a mouse-up lost to another
    /// window (release and capture-lost both missed) still ends the press, and the stale held press is then dropped
    /// (<see cref="IPetWindow.DropStalePress"/>).</summary>
    internal static bool ButtonDownForTick(PointerType? heldPointer, bool polledButtonDown) =>
        heldPointer is PointerType.Touch or PointerType.Pen || polledButtonDown;

    private void OnScreensChanged(object? sender, EventArgs e)
    {
        if (_stopped)
        {
            return;
        }
        if (_screens.Primary is not { } space)
        {
            // No usable screen for now (for example while displays reconfigure): keep the last layout.
            return;
        }
        if (_space is { } previous && previous.WorkArea == space.WorkArea && previous.Scale.Equals(space.Scale))
        {
            return;
        }
        _space = space;
        LogSpace();
        foreach (var entry in _entries.ToArray())
        {
            try
            {
                entry.Window?.Apply(entry.Controller.SetSpace(space));
            }
            catch (Exception error)
            {
                Failed(entry, error);
            }
        }
        StartPending();
    }

    /// <summary>One failure of a running pet: logged (throttled per pet and message); the pet is hidden once
    /// <see cref="FailureLimit"/> failures came in a row.</summary>
    private void Failed(Entry entry, Exception error)
    {
        if (entry.Failed)
        {
            return;
        }
        var what = $"{error.GetType().Name}: {error.Message}";
        _errors.Report($"pet|{entry.Id}|{what}", FormattableString.Invariant($"pet {entry.Id}: error ({what})"));
        entry.Failures++;
        if (entry.Failures >= FailureLimit)
        {
            Fail(entry, error);
        }
    }

    /// <summary>Hides a pet: logs once, stops its ticks and closes its window. The other pets go on.</summary>
    private void Fail(Entry entry, Exception error)
    {
        if (entry.Failed)
        {
            return;
        }
        entry.Failed = true;
        Write($"pet {entry.Id}: hidden after an error ({error.GetType().Name}: {error.Message})");
        _entries.Remove(entry);
        _ticker.Remove(entry);
        Close(entry);
    }

    private void Close(Entry entry)
    {
        try
        {
            entry.Window?.ClosePet();
        }
        catch (Exception error)
        {
            Write($"pet {entry.Id}: closing its window failed ({error.GetType().Name})");
        }
        entry.Window = null;
    }

    private void LogStarted(LoadedPet pet)
    {
        var frames = string.Join(", ", PetAction.GridOrder
            .Where(pet.Actions.ContainsKey)
            .Select(action => $"{action.RawValue} {pet.Actions[action].Frames.Count}"));
        var skipped = pet.Skipped.Count == 0
            ? "none"
            : string.Join(", ", pet.Skipped.Select(skip => $"{skip.Action.RawValue} ({skip.Reason.GetType().Name})"));
        Write($"pet started: id={pet.Id}; frames: {frames}; skipped: {skipped}");
    }

    private void LogSpace()
    {
        if (_space is not { } space)
        {
            Write($"screen: no primary screen; pets wait for one");
            return;
        }
        var area = space.WorkArea;
        Write($"screen: primary work area x={area.X} y={area.Y} {area.Width}x{area.Height} px; scale={space.Scale}");
    }

    private void Write(FormattableString message) => _log?.Write(FormattableString.Invariant(message));

    private sealed class Entry(string id, PetController controller)
    {
        public string Id { get; } = id;
        public PetController Controller { get; } = controller;
        public IPetWindow? Window { get; set; }
        public bool Failed { get; set; }

        /// <summary>Failures since the last good tick.</summary>
        public int Failures { get; set; }
    }
}

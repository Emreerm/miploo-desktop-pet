using Avalonia.Input;
using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>Runs one <see cref="PetController"/> and one window per shown pet, all stepped by one shared
/// <see cref="PetTicker"/> (Swift <c>PetCoordinator</c>, without the tour), each pet's speech and bubble window when
/// <see cref="SpeechWiring"/> is given, encounters between pets when <see cref="EncounterWiring"/> is given, and the
/// user's presence and the time of day when <see cref="PresenceWiring"/> is given.</summary>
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
/// <para>Speech: one <see cref="SpeechFloor"/> for all pets. Each tick, after a pet's own tick, its
/// <see cref="PetSpeech"/> ticks and its bubble window (made on the first bubble) shows the result. A pet that is
/// hidden, fails or stops ends its line and frees the floor in the same tick. An exception from a pet's speech or bubble
/// window is logged once (through the same <see cref="ErrorThrottle"/>) and turns speech off for that pet only; the pet
/// itself goes on. Bad bubble resources turn speech off for every pet (<see cref="BubbleResources"/>).</para>
/// <para>Encounters (<see cref="Shell.Encounters"/>) step once per tick after every pet stepped (Swift
/// <c>afterTick</c>). A pet that fails, is hidden or stops leaves its greeting on that step: the other pet is released
/// and the pair's session ends. An exception there is logged through the same <see cref="ErrorThrottle"/>, and both
/// pets are released.</para>
/// <para>Presence (<see cref="PresenceMonitor"/>, Swift PetCoordinator.swift:156-215) is sampled at most once a second
/// in the same after-tick step, before the welcome and the encounters. Each reading reaches every pet
/// (<see cref="PetController.SetPresence"/>: day part and away go to its engine); one reading is the away state for the
/// pets' speech and the encounters, and its hour the hour for both. When the user comes back, the shown pet nearest
/// the pointer (library order on a tie) says the welcome, waiting up to <see cref="EncounterSession.FloorWait"/> for the
/// floor; the first welcome said on a local morning is the morning one. Without presence the pets behave as a Mac pet
/// before its first sample: hour 12, the user present.</para>
/// <para>Full-screen apps (<see cref="Visibility"/>, <see cref="IPlatform.FullScreen"/>; the Mac's panels never show
/// over one): sampled at most once a second, first in the after-tick step. While the primary monitor is covered every
/// pet and bubble window is hidden (not closed), a press or drag ends as a lost release does, each line ends and frees
/// the floor, a greeting in progress ends as for a hidden pet, and the pets are paused: they do not tick, and no pet
/// time passes (<see cref="PetNow"/>), so their speech timers, encounter cooldowns and a pending welcome's floor wait
/// stand still and nothing piles up for their return. Presence goes on. When the cover ends the windows show again
/// where they were, in the same action, frame and facing, and the next tick only lays out. A pet's visibility is one
/// value for its speech, the encounters and the welcome (<see cref="IsShown"/>).</para>
/// <para>Settings (<see cref="Follow"/>, Swift PetCoordinator.swift:293-300 and PetController.swift:278-296): each
/// <see cref="SettingsStore.Changed"/> applies at once. A new Pet Size re-lays every pet out where it stands (x kept,
/// feet on the floor, inside the work area) and its bubble with it. Hide Pets hides every pet through the full-screen
/// cover's path above (it is its own reason: the pets show only when neither applies); a welcome owed or waiting is
/// dropped, and a return while the user has them hidden owes none (on the Mac the hidden pets are stopped, so no pet
/// is there to welcome). Speech Bubbles off ends every line and frees the floor; on again speaks at the next natural
/// line. A language change goes to <c>L10n</c>, so the next line chosen (and the menu) is in it; a line showing stays.
/// The stored values apply when <see cref="Follow"/> is called, before the pets start; launch options win (the store
/// answers with them).</para>
/// <para>Not thread-safe except <see cref="LoadShown"/> and the <see cref="SettingsStore.Changed"/> handler (which
/// posts itself to the UI thread when raised elsewhere): use it on the UI thread.</para>
/// </remarks>
public sealed partial class PetCoordinator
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
    private readonly SpeechWiring? _speech;
    private readonly SpeechFloor _floor = new();
    private readonly EncounterWiring? _encounterWiring;
    private readonly Encounters? _encounters;
    private readonly PresenceWiring? _presenceWiring;
    private readonly PresenceMonitor? _presence;
    /// <summary>Every pet's name by id (Swift <c>names</c>), written by <see cref="LoadShown"/> off the UI thread and
    /// replaced whole, so the UI thread reads a complete map.</summary>
    private IReadOnlyDictionary<string, string> _names = new Dictionary<string, string>(StringComparer.Ordinal);
    private bool _started;
    private bool _stopped;
    private readonly Visibility _visibility;

    /// <summary>Failures in a row (about one second of ticks) after which a pet is hidden.</summary>
    public const int FailureLimit = 30;

    /// <param name="library">The pet library, read by <see cref="LoadShown"/>.</param>
    /// <param name="platform">Clock, pointer and window styles.</param>
    /// <param name="size">The Pet Size setting.</param>
    /// <param name="ticks">The timer behind the shared ticker (Avalonia's dispatcher timer in the app).</param>
    /// <param name="windows">Makes each pet's window.</param>
    /// <param name="screens">The primary screen and its changes.</param>
    /// <param name="log">Diagnostic log; null logs nothing.</param>
    /// <param name="random">Each pet engine's (and speech rules') random source; the system's by default.</param>
    /// <param name="speech">Speech bubbles; null for none.</param>
    /// <param name="encounters">Encounters between pets; null for none.</param>
    /// <param name="presence">Presence and the time of day (idle time from <see cref="IPlatform.IdleTime"/>); null for
    /// none.</param>
    /// <param name="demoFullScreen"><c>--demo-fullscreen</c>: covered from this many seconds after the coordinator is
    /// made, for <see cref="FullScreenDemo.Duration"/> seconds; null for none.</param>
    public PetCoordinator(PetLibrary library, IPlatform platform, PetSize size, ITickSource ticks,
                          IPetWindowFactory windows, IScreenSource screens, AppLog? log = null,
                          Func<IRandomSource>? random = null, SpeechWiring? speech = null,
                          EncounterWiring? encounters = null, PresenceWiring? presence = null,
                          double? demoFullScreen = null)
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
        _speech = speech;
        _encounterWiring = encounters;
        _encounters = encounters is null ? null : new Encounters(encounters.DeckRandom, line => _log?.Write(line));
        _ticker = new PetTicker(platform.Clock, ticks);
        _ticker.AfterSteps = AfterTick;
        _errors = new ErrorThrottle(() => platform.Clock.Seconds, line => _log?.Write(line));
        // Steps catch their own exceptions; this hears anything else the ticker runs (later after-tick work).
        _ticker.OnError = error => _errors.Report($"ticker|{error.GetType().Name}|{error.Message}",
            FormattableString.Invariant($"ticker: {error.GetType().Name}: {error.Message}"));
        var launch = platform.Clock.Seconds;
        _visibility = new Visibility(
            FullScreenDemo.Watch(platform.FullScreen, demoFullScreen, launch, () => platform.Clock.Seconds),
            error => _errors.Report($"fullscreen|{error.GetType().Name}|{error.Message}",
                FormattableString.Invariant($"full screen: the watch failed ({error.GetType().Name}: {error.Message}); read as not covered")),
            // The lock as presence last read it (once a second, the same Win32 reading; p3-6 re-review R1).
            () => _presence?.IsLocked ?? false,
            platform.FullScreen.Describe);
        _presenceWiring = presence;
        if (presence is not null)
        {
            // Swift `presence = PresenceMonitor(demo:launchTime:clock:)` with `launch` taken when the coordinator is made.
            _presence = PresenceMonitor.Make(presence.Demo, platform.IdleTime, presence.WallClock, platform.Clock.Seconds,
                () => platform.Clock.Seconds,
                error => _errors.Report($"presence|{error.GetType().Name}|{error.Message}",
                    FormattableString.Invariant($"presence: a source failed ({error.GetType().Name}: {error.Message}); the sample changes nothing")),
                () => platform.SessionLocked);
        }
    }

    /// <summary>The pets are out of the way of a full-screen app (windows hidden, pets paused).</summary>
    public bool PetsHidden => _visibility.IsHidden;

    /// <summary>Pet time now, for tests.</summary>
    internal double PetTime => PetNow(_platform.Clock.Seconds);

    /// <summary>The pets' own time for monotonic <paramref name="now"/>: the time spent hidden is left out, and it
    /// stands still while hidden. Equal to <paramref name="now"/> until the first cover. Every speech, floor and
    /// encounter time is pet time; presence and the error throttle use the monotonic clock.</summary>
    private double PetNow(double now) => (_coveredSince ?? now) - _pausedFor;

    /// <summary>The pet's window is open, it has not failed and the pets are not hidden: one value for its speech, the
    /// encounters and the welcome.</summary>
    private bool IsShown(Entry entry) => entry.Window is not null && !entry.Failed && !_visibility.IsHidden;

    /// <summary>The Pet Size in use: the constructor's until <see cref="Follow"/>, then the setting's.</summary>
    public PetSize Size { get; private set; }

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
        var records = _library.Pets();
        // Swift `names` (:126): every pet, shown or not, the first of a repeated id kept.
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            names.TryAdd(record.Id, record.Name);
        }
        Volatile.Write(ref _names, names);
        // Keep: a reload (or the import window) must call Encounters.Rules.Keep(ids of the pets that still exist) on
        // the UI thread, as the Mac does on every reload (PetCoordinator.swift:127). Today pets load once per start.
        var shown = records.Where(record => record.IsShown(allHidden: false)).Take(PetLibrary.MaximumPets);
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
        // p3-6 review M1: covered at start, the pets start hidden instead of flashing up for a tick.
        SampleVisibility(_platform.Clock.Seconds, force: true);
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
        if (_settings is { } settings)
        {
            settings.Changed -= OnSettingsChanged;
        }
        _ticker.Stop();
        foreach (var entry in _entries.ToArray())
        {
            Close(entry);
        }
        _entries.Clear();
        _pending = null;
        // Swift stop() (:87-89): the pets are gone, so the session and the welcome are only forgotten.
        _encounters?.Reset();
        DropWelcome();
    }

    private void StartPending()
    {
        if (_pending is not { } pets || _space is not { } space)
        {
            return;
        }
        _pending = null;
        // Swift :125-126: new controllers start with the current hour and presence, sampled now.
        if (pets.Count > 0)
        {
            SamplePresence(_platform.Clock.Seconds, force: true);
        }
        var visible = space.VisibleFrame;
        var starts = SpawnLayout.Positions(pets.Count, _entries.Select(entry => entry.Controller.Snapshot.X),
            visible.MinX, visible.MaxX).ToArray();
        // Swift --demo-meet (:132-141, meetPositions :217-222): the first two pets 300 points apart around the middle
        // of the work area, facing each other; on the first listing only.
        var meets = _encounterWiring is { DemoMeet: true } && pets.Count >= 2 && starts.Length >= 2;
        if (meets)
        {
            starts[0] = visible.MidX - 150;
            starts[1] = visible.MidX + 150;
        }
        for (var index = 0; index < pets.Count; index++)
        {
            Facing? meet = meets && index < 2 ? (index == 0 ? Facing.Right : Facing.Left) : null;
            StartPet(pets[index], space, index < starts.Length ? starts[index] : double.NaN, meet);
        }
    }

    private void StartPet(LoadedPet pet, ScreenSpace space, double startX, Facing? meet = null)
    {
        Entry? entry = null;
        try
        {
            var controller = new PetController(pet, Size, space, startX, _random());
            // Swift :137, before start and the meet demo.
            if (_presence is { } presence)
            {
                controller.SetPresence(presence.Current.Hour, presence.Current.IsAway);
            }
            if (meet is { } facing)
            {
                controller.StartDemoMeet(facing);
            }
            entry = new Entry(pet.Id, controller);
            if (_speech is { } wiring)
            {
                var now = PetNow(_platform.Clock.Seconds);
                entry.Speech = new PetSpeech(controller, _floor, new SpeechRules(now, _random()), wiring.Resources,
                    line => Write($"pet {pet.Id}: {line}"));
                if (wiring.DemoSpeech is { } demo)
                {
                    entry.Speech.ScheduleDemo(demo, now + PetSpeech.DemoSpeechDelay);
                }
            }
            var current = entry;
            entry.Window = _windows.Create(controller, error => Failed(current, error));
            _entries.Add(entry);
            if (!_visibility.IsHidden)
            {
                entry.Window.ShowPet();
            }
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
        // Paused while hidden: no tick, no speech.
        if (entry.Failed || _visibility.IsHidden)
        {
            return;
        }
        var now = PetNow(tick.Now);
        try
        {
            if (tick.IsFirst)
            {
                entry.Controller.ResetClock();
            }
            var pointer = _platform.Pointer;
            var down = ButtonDownForTick(entry.Window?.HeldPointer, pointer.AnyButtonDown);
            var frame = entry.Controller.Tick(now, pointer.Position, down);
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
        StepSpeech(entry, now);
    }

    /// <summary>Swift <c>afterTick</c> (PetCoordinator.swift:157-164), once per tick after every pet stepped: the
    /// full-screen check (Windows), presence, then the pending welcome, then the encounters (the tour joins here later).
    /// Never throws.</summary>
    private void AfterTick(PetTick tick)
    {
        if (_stopped)
        {
            return;
        }
        SampleVisibility(tick.Now);
        SamplePresence(tick.Now, force: false);
        SayPendingWelcome(tick.Now);
        StepEncounters(tick.Now);
    }

    /// <summary>The button state a tick hands the controller. For a touch or pen press the window holds captured, the
    /// press is still on whatever the poll says: on Windows <c>GetAsyncKeyState(VK_LBUTTON)</c> can read "up" while a
    /// finger or pen is down, which would end every touch drag after one tick; the window's release and capture-lost
    /// events end such a press. For the mouse, and with no held press, the poll decides: a mouse-up lost to another
    /// window (release and capture-lost both missed) still ends the press, and the stale held press is then dropped
    /// (<see cref="IPetWindow.DropStalePress"/>).</summary>
    internal static bool ButtonDownForTick(PointerType? heldPointer, bool polledButtonDown) =>
        heldPointer is PointerType.Touch or PointerType.Pen || polledButtonDown;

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
        EndSpeech(entry);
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
        public PetSpeech? Speech { get; set; }
        public IBubbleWindow? Bubble { get; set; }
        public bool Failed { get; set; }

        /// <summary>Failures since the last good tick.</summary>
        public int Failures { get; set; }
    }
}

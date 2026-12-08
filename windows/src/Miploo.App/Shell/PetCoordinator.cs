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

    /// <summary>Hides the window without closing it (out of the way of a full-screen app); <see cref="ShowPet"/> shows
    /// it again. Drops a held press. Does nothing when closed or already hidden.</summary>
    void HidePet();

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

/// <summary>The UI thread as the coordinator sees it (Avalonia's dispatcher in the app; tests use a fake).</summary>
public interface IUiThread
{
    /// <summary>The caller is on the UI thread.</summary>
    bool CheckAccess();

    /// <summary>Runs <paramref name="action"/> on the UI thread later.</summary>
    void Post(Action action);
}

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
    private readonly SpeechWiring? _speech;
    private readonly SpeechFloor _floor = new();
    private readonly EncounterWiring? _encounterWiring;
    private readonly Encounters? _encounters;
    private readonly PresenceWiring? _presenceWiring;
    private readonly PresenceMonitor? _presence;
    /// <summary>The welcome still to be said after the user came back (Swift <c>pendingWelcome</c>).
    /// <c>Until</c> is pet time (<see cref="PetNow"/>); <c>Pet</c> is null when the user came back while the pets were
    /// hidden: the welcomer is chosen when they show.</summary>
    private (string? Pet, double Until)? _pendingWelcome;
    /// <summary>The visibility sample count when an owed welcome began waiting on a pending cover (p3-6 re-review P2).
    /// </summary>
    private long? _pendingHoldFrom;
    /// <summary>When (UTC) a morning welcome was last said, so it comes once per local day (Swift
    /// <c>lastMorningWelcome</c>, in memory only).</summary>
    private DateTime? _lastMorningWelcome;
    /// <summary>Every pet's name by id (Swift <c>names</c>), written by <see cref="LoadShown"/> off the UI thread and
    /// replaced whole, so the UI thread reads a complete map.</summary>
    private IReadOnlyDictionary<string, string> _names = new Dictionary<string, string>(StringComparer.Ordinal);
    private bool _started;
    private bool _stopped;
    private readonly Visibility _visibility;
    /// <summary>The newest primary screen seen while the pets were hidden; applied when they show (p3-6 review I5).
    /// </summary>
    private ScreenSpace? _hiddenSpace;
    /// <summary>Monotonic seconds the pets spent hidden by earlier covers.</summary>
    private double _pausedFor;
    /// <summary>When the hide in progress began (monotonic seconds); null while shown.</summary>
    private double? _coveredSince;
    /// <summary>The settings followed (<see cref="Follow"/>); null before.</summary>
    private SettingsStore? _settings;
    private IUiThread? _ui;
    private Action<AppLanguage> _setLanguage = L10n.SetLanguage;
    /// <summary>The language last handed to <c>L10n</c>; null before the first.</summary>
    private AppLanguage? _appliedLanguage;
    /// <summary>The lines' language code as last read (p3 final review I1: the source reads the Windows UI languages
    /// through Win32, so it is read at most once a second, and at once on a settings change); null before the first
    /// read.</summary>
    private string? _language;
    /// <summary>When (monotonic seconds) <see cref="_language"/> was read.</summary>
    private double? _languageReadAt;

    /// <summary>Least time between two reads of the language source, in seconds (the presence sample's interval).
    /// </summary>
    public const double LanguageInterval = 1;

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

    /// <summary>The presence monitor; null without <see cref="PresenceWiring"/>.</summary>
    public PresenceMonitor? Presence => _presence;

    /// <summary>The Pet Size in use: the constructor's until <see cref="Follow"/>, then the setting's.</summary>
    public PetSize Size { get; private set; }

    /// <summary>The running pets' controllers, in library order.</summary>
    public IReadOnlyList<PetController> Controllers => _entries.Select(entry => entry.Controller).ToArray();

    /// <summary>The shared ticker (for later after-tick work: encounters, presence, the tour).</summary>
    public PetTicker Ticker => _ticker;

    /// <summary>The one bubble across all pets.</summary>
    public SpeechFloor Floor => _floor;

    /// <summary>Encounters between pets; null without <see cref="EncounterWiring"/>.</summary>
    public Encounters? Encounters => _encounters;

    /// <summary>The running pets' speech, in library order; empty without <see cref="SpeechWiring"/> (and for a pet
    /// whose speech was turned off after an error).</summary>
    public IReadOnlyList<PetSpeech> Speeches =>
        _entries.Where(entry => entry.Speech is not null).Select(entry => entry.Speech!).ToArray();

    /// <summary>Says <paramref name="speechEvent"/> for pet <paramref name="petId"/> now, from outside its tick
    /// (welcome, greetings; Swift <c>PetController.say</c>), and shows the bubble at once (Swift shows it inside
    /// <c>say</c>, :121). Null when nothing was said.</summary>
    public SpeechSession? Say(string petId, SpeechEvent speechEvent, IReadOnlyList<string>? pool = null,
                              bool isFirstReturnToday = false)
    {
        if (_entries.FirstOrDefault(candidate => candidate.Id == petId) is not { Speech: { } speech } entry)
        {
            return null;
        }
        try
        {
            var session = speech.Say(speechEvent, PetNow(_platform.Clock.Seconds), Context(entry), pool, isFirstReturnToday);
            if (session is not null)
            {
                ShowBubble(entry, speech.Frame);
            }
            return session;
        }
        catch (Exception error)
        {
            SpeechFailed(entry, error);
            return null;
        }
    }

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

    /// <summary>Follows <paramref name="settings"/> from now on (Swift: the coordinator's and every controller's
    /// <c>Settings.changedNotification</c> observers, PetCoordinator.swift:293-300, PetController.swift:278-296) and
    /// applies its values now: call it once, on the UI thread, before <see cref="Start"/> so the stored size, language
    /// and Hide Pets are in force when the pets appear (Settings.swift:107-110 <c>applyLanguage</c> at launch).
    /// <see cref="SettingsStore.Changed"/> raised on the UI thread applies in the handler; raised on any other thread it
    /// is posted to <paramref name="ui"/> (marshalled, never acted on off the UI thread).</summary>
    /// <param name="setLanguage">Hands the language to <c>L10n</c> (<see cref="L10n.SetLanguage"/>; tests record it).
    /// </param>
    public void Follow(SettingsStore settings, IUiThread ui, Action<AppLanguage>? setLanguage = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(ui);
        if (_settings is not null || _stopped)
        {
            throw new InvalidOperationException("The coordinator already follows settings, or was stopped.");
        }
        _settings = settings;
        _ui = ui;
        _setLanguage = setLanguage ?? L10n.SetLanguage;
        settings.Changed += OnSettingsChanged;
        ApplySettings();
    }

    /// <summary><see cref="SettingsStore.Changed"/>: on the setter's thread.</summary>
    private void OnSettingsChanged()
    {
        if (_ui is not { } ui)
        {
            return;
        }
        if (ui.CheckAccess())
        {
            ApplySettings();
        }
        else
        {
            ui.Post(ApplySettings);
        }
    }

    /// <summary>Brings the pets in line with every setting the store holds now (each change of one notification is
    /// applied; an unchanged value does nothing). UI thread only. Never throws for a pet's failure.</summary>
    private void ApplySettings()
    {
        if (_stopped || _settings is not { } settings)
        {
            return;
        }
        var now = _platform.Clock.Seconds;
        // First, so a line chosen below is already in it (Settings.swift:82 sets L10n before posting).
        ApplyLanguage(settings.Language);
        // Read again now, so a menu choice (or a bubbles change, which may start a line) uses it at once. A source that
        // throws is read again at the next use.
        try
        {
            ReadLanguage(now);
        }
        catch (Exception error)
        {
            _errors.Report($"language|{error.GetType().Name}|{error.Message}",
                FormattableString.Invariant($"language: could not be read ({error.GetType().Name}: {error.Message})"));
        }
        ApplyHidden(settings.IsHidden, now);
        ApplySize(settings.PetSize, now);
        // Swift settingsChanged → update(dt: 0) → updateSpeech (PetController.swift:293-296,
        // PetController+Speech.swift:45-70): bubbles off end the line and free the floor now; a size change moves the
        // bubble with its pet. Hidden pets have no line to step.
        if (!_visibility.IsHidden)
        {
            var petNow = PetNow(now);
            foreach (var entry in _entries.ToArray())
            {
                StepSpeech(entry, petNow);
            }
        }
    }

    private void ApplyLanguage(AppLanguage language)
    {
        if (_appliedLanguage == language)
        {
            return;
        }
        _appliedLanguage = language;
        try
        {
            _setLanguage(language);
            Write($"settings: language {language.RawValue}");
        }
        catch (Exception error)
        {
            Write($"settings: the language could not be applied ({error.GetType().Name}: {error.Message})");
        }
    }

    /// <summary>Hide Pets / Show Pets (Swift PetCoordinator.swift:296-297 reloads when <c>isHidden</c> changed): the
    /// cover's hide and show, as the user's own reason.</summary>
    private void ApplyHidden(bool hidden, double now)
    {
        if (hidden == _visibility.HiddenByUser)
        {
            return;
        }
        if (hidden)
        {
            // Mac: hiding stops the pets, so a welcome owed or waiting for the floor is never said.
            DropWelcome();
        }
        var change = _visibility.SetHiddenByUser(hidden);
        if (change is { IsHidden: true })
        {
            HidePets(now, "settings: pets hidden (Hide Pets); paused where they are");
            // The greeting in progress ends now, not at the next tick.
            StepEncounters(now);
        }
        else if (change is { IsHidden: false })
        {
            ShowPets(now, "settings: pets shown again after {0:0.0} s (Show Pets)");
        }
        else
        {
            Write($"settings: {(hidden ? "Hide Pets" : "Show Pets")}; a full-screen app still hides the pets");
        }
    }

    /// <summary>Pet Size (Swift PetController.swift:293-296: <c>lastTickTime = nil; update(dt: 0)</c>, the size read
    /// in <c>pointsPerPixel</c>): every pet is laid out again at once where it stands, its window clamped to the work
    /// area. A hidden pet's window gets the frame too and shows with it.</summary>
    private void ApplySize(PetSize size, double now)
    {
        if (size == Size)
        {
            return;
        }
        Size = size;
        Write($"settings: pet size {size.RawValue}");
        foreach (var entry in _entries.ToArray())
        {
            try
            {
                entry.Window?.Apply(entry.Controller.SetSize(size));
            }
            catch (Exception error)
            {
                Failed(entry, error);
            }
        }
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

    /// <summary>Samples <see cref="Visibility"/> (at most once a second) and hides or shows the pets on a change.
    /// Never throws.</summary>
    private void SampleVisibility(double now, bool force = false)
    {
        if (_visibility.Sample(now, force) is not { } change)
        {
            return;
        }
        if (change.IsHidden)
        {
            // p3-6 review I4: the snapshot that decided, so a wrong hide can be diagnosed from the log (no window title).
            var why = change.Detail is null ? change.Reason.LogName() : $"{change.Reason.LogName()}: {change.Detail}";
            HidePets(now, $"full screen: pets hidden ({why}); paused where they are");
        }
        else
        {
            ShowPets(now, "full screen: pets shown again after {0:0.0} s (nothing covers the primary monitor)");
        }
    }

    /// <summary>Out of the way: pet time stops; a held pet is released as a lost release would; every window hides;
    /// every line ends (the speech's own hidden-pet rule: the pet is no longer shown) and frees the floor. The greeting
    /// in progress ends in this tick's encounter step, which sees no pet shown.</summary>
    private void HidePets(double now, string message)
    {
        _coveredSince = now;
        _log?.Write(message);
        var petNow = PetNow(now);
        foreach (var entry in _entries.ToArray())
        {
            try
            {
                if (entry.Controller.IsPressed || entry.Controller.IsDragging)
                {
                    entry.Window?.Apply(entry.Controller.ReleaseHeld());
                }
                entry.Window?.HidePet();
            }
            catch (Exception error)
            {
                Failed(entry, error);
            }
            StepSpeech(entry, petNow);
        }
    }

    /// <summary>Back where they were: pet time runs again from where it stopped, every window shows with the frame it
    /// hid with, and the next tick only lays out (no catch-up, no jump). <paramref name="message"/> is logged with the
    /// seconds hidden as <c>{0}</c>.</summary>
    private void ShowPets(double now, string message)
    {
        var hidden = _coveredSince is { } since ? now - since : 0;
        _pausedFor += hidden;
        _coveredSince = null;
        _log?.Write(string.Format(System.Globalization.CultureInfo.InvariantCulture, message, hidden));
        // p3-6 review I5: a screen that changed while hidden is applied now, once (usually the mode is back by now).
        if (_hiddenSpace is { } newest)
        {
            _hiddenSpace = null;
            ApplySpace(newest);
        }
        foreach (var entry in _entries.ToArray())
        {
            try
            {
                entry.Controller.ResetClock();
                entry.Window?.ShowPet();
            }
            catch (Exception error)
            {
                Failed(entry, error);
            }
        }
    }

    /// <summary>Swift <c>samplePresence(now:force:)</c> (:168-181): samples at most once a second (or now, when
    /// <paramref name="force"/>) and pushes the reading into every pet. Coming back picks the pet that welcomes; going
    /// away drops a welcome not yet said. Never throws.</summary>
    private void SamplePresence(double now, bool force)
    {
        if (_presence?.Sample(now, force) is not { } reading)
        {
            return;
        }
        foreach (var entry in _entries.ToArray())
        {
            try
            {
                entry.Controller.SetPresence(reading.Hour, reading.IsAway);
            }
            catch (Exception error)
            {
                Failed(entry, error);
            }
        }
        switch (reading.Change)
        {
            case PresenceRules.Change.CameBack:
                // p3-6 re-review P1: the two samplers run on their own one-second phases; a fresh visibility sample
                // makes the decision below see a full-screen app that appeared since the last one (unlocking into a
                // game).
                SampleVisibility(now, force: true);
                if (_visibility.HiddenByUser)
                {
                    // Mac: the pets the user hid are stopped, so none is there to welcome (PetCoordinator.swift:114-118,
                    // :184-192), and showing them later starts nothing owed.
                    DropWelcome();
                    Write($"presence: the user is back; no welcome, the pets are hidden (Hide Pets)");
                    break;
                }
                if (_visibility.IsHidden || _visibility.CoverPending)
                {
                    // No pet is shown to choose (or a full-screen app is about to hide them: unlocking into a game):
                    // the welcome is owed until they show; the welcomer and the floor wait come then, in pet time.
                    DropWelcome();
                    _pendingWelcome = (null, double.PositiveInfinity);
                    Write($"presence: the user is back; welcome when the pets show");
                    break;
                }
                var welcomer = Welcomer();
                DropWelcome();
                if (welcomer is not null)
                {
                    _pendingWelcome = (welcomer, PetNow(now) + EncounterSession.FloorWait);
                }
                Write($"presence: the user is back; welcome by {welcomer ?? "no pet"}");
                break;
            case PresenceRules.Change.WentAway:
                DropWelcome();
                Write($"presence: the user is away");
                break;
        }
    }

    /// <summary>Swift <c>welcomer()</c> (:184-197): the shown pet whose window's centre is nearest the pointer; the
    /// first in library order on a tie. Distances in core points (<see cref="ScreenSpace.CursorPoint"/> and the window
    /// frame).</summary>
    private string? Welcomer()
    {
        var candidates = _entries.Where(IsShown).ToArray();
        if (candidates.Length == 0)
        {
            return null;
        }
        // Windows: an unknown pointer (the secure desktop) cannot decide; the first in library order, as on a tie.
        if (_space is not { } space || _platform.Pointer.Position is not { } position)
        {
            return candidates[0].Id;
        }
        var pointer = space.CursorPoint(position);
        return Nearest(candidates.Select(entry => (entry.Id, entry.Controller.Window.Frame)).ToArray(), pointer);
    }

    /// <summary>The id whose frame's centre is nearest <paramref name="pointer"/> (Swift <c>hypot</c> to
    /// <c>frame.midX/midY</c>); the first in order on a tie, as Swift <c>min</c> keeps the first of equal elements.
    /// Null for none.</summary>
    internal static string? Nearest(IReadOnlyList<(string Id, RectD Frame)> candidates, PointD pointer)
    {
        string? nearest = null;
        var best = double.PositiveInfinity;
        foreach (var (id, frame) in candidates)
        {
            var distance = Math.Sqrt(Math.Pow(pointer.X - frame.MidX, 2) + Math.Pow(pointer.Y - frame.MidY, 2));
            if (nearest is null || distance < best)
            {
                nearest = id;
                best = distance;
            }
        }
        return nearest;
    }

    /// <summary>Swift <c>sayPendingWelcome(now:)</c> (:202-215): the welcome waits up to
    /// <see cref="EncounterSession.FloorWait"/> for the pet's own bubble to close and the floor to be free; after that,
    /// with the pet gone or the user away again, it is dropped. Only the chosen pet says it, once. It is the morning
    /// welcome until one has actually been said that local day ("today" on the wall clock, in its current zone; the
    /// morning from the pet's hour). Never throws.</summary>
    private void SayPendingWelcome(double now)
    {
        if (_pendingWelcome is not { } welcome || _presence is not { } presence || _presenceWiring is not { } wiring)
        {
            return;
        }
        var petNow = PetNow(now);
        if (!(petNow <= welcome.Until) || presence.Current.IsAway)
        {
            DropWelcome();
            return;
        }
        // While hidden no pet time passes: the welcome waits for the pets. An owed welcome also waits while a
        // full-screen app is about to hide them. A welcome whose pet was chosen before the cover keeps that pet and
        // the rest of its floor wait (the lead's ruling is about returns during a cover; not re-chosen on show).
        if (_visibility.IsHidden)
        {
            _pendingHoldFrom = null;
            return;
        }
        // p3-6 re-review P2: a pending cover that never decides (two covering windows alternating) holds an owed
        // welcome for at most as many samples as a cover needs to hide; then it goes on as if uncovered.
        if (welcome.Pet is null && _visibility.CoverPending)
        {
            _pendingHoldFrom ??= _visibility.Samples;
            if (_visibility.Samples - _pendingHoldFrom < Visibility.HideAfterSameWindow)
            {
                return;
            }
        }
        _pendingHoldFrom = null;
        if (welcome.Pet is null)
        {
            // The pets show: the welcomer is chosen now and the floor wait starts now, in pet time.
            var chosen = Welcomer();
            var until = petNow + EncounterSession.FloorWait;
            if (chosen is null)
            {
                DropWelcome();
            }
            else
            {
                _pendingWelcome = (chosen, until);
            }
            Write($"presence: welcome by {chosen ?? "no pet"} now that the pets show");
            if (chosen is null)
            {
                return;
            }
            welcome = (chosen, until);
        }
        var entry = _entries.FirstOrDefault(candidate => candidate.Id == welcome.Pet && !candidate.Failed);
        if (entry is null)
        {
            DropWelcome();
            return;
        }
        try
        {
            var today = wiring.WallClock.UtcNow;
            var morningSaidToday = _lastMorningWelcome is { } last && wiring.WallClock.IsSameLocalDay(last, today);
            if (Say(entry.Id, SpeechEvent.WelcomedBack, isFirstReturnToday: !morningSaidToday) is null)
            {
                return;
            }
            DropWelcome();
            if (DayPart.FromHour(entry.Controller.Hour) == DayPart.Morning && !morningSaidToday)
            {
                _lastMorningWelcome = today;
            }
        }
        catch (Exception error)
        {
            DropWelcome();
            var what = $"{error.GetType().Name}: {error.Message}";
            _errors.Report($"welcome|{what}", FormattableString.Invariant($"presence: welcome dropped after an error ({what})"));
        }
    }

    /// <summary>The lines' language code: the source's value as read at most <see cref="LanguageInterval"/> ago (a
    /// system language change is picked up within that; a clock that went back reads again). A source that throws
    /// throws here, to the caller, as it did when it was read on every use (that pet's speech is turned off, the
    /// encounter step is abandoned), and is read again at the next use.</summary>
    private string Language(double now)
    {
        if (_language is null || _languageReadAt is not { } at || now - at >= LanguageInterval || now < at)
        {
            ReadLanguage(now);
        }
        return _language!;
    }

    private void ReadLanguage(double now)
    {
        _languageReadAt = null;
        _language = _speech is { } speech ? speech.Language() : L10n.CurrentLanguage;
        _languageReadAt = now;
    }

    /// <summary>Forgets the welcome still to be said, and with it its hold on a pending cover (p3-6 approval minor).
    /// </summary>
    private void DropWelcome()
    {
        _pendingWelcome = null;
        _pendingHoldFrom = null;
    }

    /// <summary>Swift <c>stepEncounters(now:)</c> with this tick's presence (monotonic <paramref name="now"/>). Never
    /// throws.</summary>
    private void StepEncounters(double monotonicNow)
    {
        if (_encounters is null || _encounterWiring is null)
        {
            return;
        }
        var pets = _entries
            .Select(entry => new EncounterPet(entry.Id, entry.Controller, entry.Speech, IsShown(entry)))
            .ToArray();
        var now = PetNow(monotonicNow);
        try
        {
            var speech = _speech;
            var view = new EncounterView(pets, _space, _presence?.Current.IsAway ?? false,
                BubblesOn: speech?.BubblesOn() ?? false,
                Language: Language(monotonicNow),
                Hour: _presence?.Current.Hour ?? 12,
                CanDraw: speech is null ? _ => false : speech.Resources.CanDraw,
                Names: _names,
                SpeechFloor: _floor,
                Say: (id, speechEvent, pool) => Say(id, speechEvent, pool));
            _encounters.Step(now, view);
        }
        catch (Exception error)
        {
            var what = $"{error.GetType().Name}: {error.Message}";
            _errors.Report($"encounters|{what}", FormattableString.Invariant($"encounters: greeting abandoned after an error ({what})"));
            _encounters.Abandon(pets, now);
        }
    }

    /// <summary>Swift <c>updateSpeech</c>, run after the pet's own update: the pet's bubble for this tick. Never throws;
    /// a failure turns this pet's speech off.</summary>
    private void StepSpeech(Entry entry, double now)
    {
        if (entry.Failed || entry.Speech is not { } speech)
        {
            return;
        }
        try
        {
            ShowBubble(entry, speech.Tick(now, Context(entry)));
        }
        catch (Exception error)
        {
            SpeechFailed(entry, error);
        }
    }

    /// <summary>What the pet's speech needs to know this tick: presence and the hour as last pushed to the pet (Swift
    /// <c>isUserAway</c> and <c>hour</c> of the controller).</summary>
    private SpeechContext Context(Entry entry)
    {
        var wiring = _speech!;
        return new SpeechContext(IsShown: IsShown(entry), BubblesOn: wiring.BubblesOn(),
            UserAway: entry.Controller.IsUserAway, Hour: entry.Controller.Hour,
            Language: Language(_platform.Clock.Seconds));
    }

    /// <summary>Applies a bubble frame: the window is made on the first bubble and hidden, not closed, for none.</summary>
    private void ShowBubble(Entry entry, BubbleFrame? frame)
    {
        if (frame is null)
        {
            entry.Bubble?.Apply(null);
            return;
        }
        if (entry.Bubble is null)
        {
            var current = entry;
            entry.Bubble = _speech!.Windows.Create(entry.Speech!, error => SpeechFailed(current, error));
        }
        entry.Bubble.Apply(frame);
    }

    /// <summary>A failure in a pet's speech or bubble window: logged once, the line ended and the floor freed, the
    /// window closed, and speech turned off for this pet. The pet goes on walking.</summary>
    private void SpeechFailed(Entry entry, Exception error)
    {
        if (entry.Speech is null)
        {
            return;
        }
        var what = $"{error.GetType().Name}: {error.Message}";
        _errors.Report($"speech|{entry.Id}|{what}",
            FormattableString.Invariant($"pet {entry.Id}: speech turned off after an error ({what})"));
        EndSpeech(entry);
        entry.Speech = null;
    }

    /// <summary>Ends the pet's line (freeing the floor) and closes its bubble window. Never throws.</summary>
    private void EndSpeech(Entry entry)
    {
        try
        {
            entry.Speech?.End();
        }
        catch (Exception error)
        {
            Write($"pet {entry.Id}: ending its speech failed ({error.GetType().Name})");
        }
        // A failure between the floor's Claim and the bubble showing leaves a claim End() does not know about: free
        // it now rather than when it runs out (Release does nothing when another pet holds the floor).
        _floor.Arbiter.Release(entry.Id);
        try
        {
            entry.Bubble?.CloseBubble();
        }
        catch (Exception error)
        {
            Write($"pet {entry.Id}: closing its bubble window failed ({error.GetType().Name})");
        }
        entry.Bubble = null;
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
        if (_space is not null && _visibility.IsHidden)
        {
            // p3-6 review I5: a display-mode change during an exclusive full-screen game must not re-lay out the
            // hidden pets; the newest space is applied when they show, if it differs from the one in use.
            _hiddenSpace = space;
            return;
        }
        ApplySpace(space);
    }

    /// <summary>Lays every pet out in <paramref name="space"/> unless it is the one in use (the existing
    /// <see cref="PetController.SetSpace"/> rule), then starts the pets that waited for a screen.</summary>
    private void ApplySpace(ScreenSpace space)
    {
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

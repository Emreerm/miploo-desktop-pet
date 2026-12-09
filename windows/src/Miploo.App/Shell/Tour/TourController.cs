using Miploo.App.Platform;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Shell.Tour;

/// <summary>Runs the first-run tour (Swift <c>TourController</c>, TourController.swift): picks the guide pet
/// (installing the sample pet into an empty library), feeds <see cref="TourScript"/> what the guide and the user did,
/// and carries out its commands on the guide's sticky bubble and on the card by the tray icon. The coordinator pumps
/// it after every tick and every reload (<see cref="ITourHost"/>), so it needs no timer of its own; Skip and the card's
/// buttons pump it at once.</summary>
/// <remarks>
/// <para>Under <c>--demo-tour</c> (<c>persists</c> false) it writes no setting and changes no pet: <c>tourSeen</c> and
/// <c>samplePetInstalled</c> stay as they were, Hide All Pets is not turned off and a hidden pet is not shown (a tour
/// asked for then does not start). Only an empty library still gets the sample pet.</para>
/// <para>Windows differences, each so the UI thread never blocks and the tour can always be ended:</para>
/// <list type="bullet">
/// <item>Library calls (the read when starting, showing a hidden guide, installing the sample) run through
/// <see cref="IImportWork"/>; the Mac reads the library on the main thread. While the read runs the tour counts as
/// starting: <see cref="IsRunning"/> is true and Skip ends it, and the late read is then ignored.</item>
/// <item>Menu actions go through <see cref="ShowFromMenu"/> and <see cref="SkipFromMenu"/>, which post to the UI
/// thread, so nothing opens while the menu is still handling its click (part 4 review).</item>
/// <item><see cref="StateChanged"/> tells the menu when <see cref="IsRunning"/> changes (the setting
/// <c>tourSeen</c> raises no settings change; part 4 review); the Mac's menu pumps the tour when it opens.</item>
/// <item>A full-screen app covering the pets counts as the user being away for the script: nothing is shown, no
/// step's time passes (the stage's clock stands still while covered), the step shows again when the cover ends, and
/// Skip and the card still end the tour. The card is left as it is.</item>
/// <item>The card's Done ends the tour as Skip does (the Mac closes the card, which the script then sees closed).
/// </item>
/// </list>
/// <para>UI thread only.</para>
/// </remarks>
public sealed class TourController : ITourHost
{
    /// <summary>How long a guide may take to appear on screen before the tour gives up (Swift <c>guideWait</c>), in
    /// the stage's time.</summary>
    public const double GuideWait = 15;

    private readonly ITourLibrary _library;
    private readonly ITourStage _stage;
    private readonly ITourCard _card;
    private readonly SettingsStore _settings;
    private readonly IImportWork _work;
    private readonly IUiThread _ui;
    private readonly IClipboardText _clipboard;
    private readonly Action _openImport;
    private readonly IRandomSource _random;
    private readonly bool _persists;
    private readonly Action<string>? _log;

    private State _state = State.Idle;
    private TourScript? _script;
    private bool _skipRequested;

    /// <param name="library">The library calls, run through <paramref name="work"/>.</param>
    /// <param name="stage">The running pets (the coordinator).</param>
    /// <param name="card">The last card.</param>
    /// <param name="settings"><c>tourSeen</c>, <c>samplePetInstalled</c>, Hide All Pets and Speech Bubbles.</param>
    /// <param name="work">Runs the library calls off the UI thread.</param>
    /// <param name="ui">Where the menu's actions are posted.</param>
    /// <param name="clipboard">The card's Copy Prompt.</param>
    /// <param name="openImport">The card's Import…: opens the import window.</param>
    /// <param name="random">Picks each cheer (Swift <c>randomElement</c>).</param>
    /// <param name="persists">False under <c>--demo-tour</c>.</param>
    /// <param name="log">Hears why a tour did not start or ended early.</param>
    public TourController(ITourLibrary library, ITourStage stage, ITourCard card, SettingsStore settings,
                          IImportWork work, IUiThread ui, IClipboardText clipboard, Action openImport,
                          IRandomSource random, bool persists = true, Action<string>? log = null)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _stage = stage ?? throw new ArgumentNullException(nameof(stage));
        _card = card ?? throw new ArgumentNullException(nameof(card));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _work = work ?? throw new ArgumentNullException(nameof(work));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _clipboard = clipboard ?? throw new ArgumentNullException(nameof(clipboard));
        _openImport = openImport ?? throw new ArgumentNullException(nameof(openImport));
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _persists = persists;
        _log = log;
    }

    /// <summary><see cref="IsRunning"/> changed: the menu shows Skip Tour instead of Show Tour, or back.</summary>
    public event Action? StateChanged;

    /// <summary>A tour is starting or running: the menu offers Skip Tour instead of Show Tour.</summary>
    public bool IsRunning => _state.Kind != StateKind.Idle;

    /// <summary>The guide pet while the tour holds it (waiting for it or guiding): no encounters, no welcome.</summary>
    public string? GuideId => _state.Kind is StateKind.Waiting or StateKind.Running ? _state.Guide : null;

    // Starting (TourController.swift:80-175)

    /// <summary>First launch: only when the library has no pet at all, the tour was never seen and the sample pet was
    /// never installed (a user who deleted it before the tour was marked seen does not get it back). Call after the
    /// coordinator's first reload, which migrates and repairs the library, so "no pet" is the repaired index.</summary>
    public void StartIfFirstLaunch()
    {
        if (IsRunning || _settings.TourSeen || _settings.SamplePetInstalled)
        {
            return;
        }
        Read(firstLaunch: true);
    }

    /// <summary>Show Tour (or <c>--demo-tour</c>): the guide is the first running pet, else the first not hidden on
    /// its own, else the first (shown first); with no pet the sample is installed; with Hide All Pets on the pets are
    /// shown first. With speech bubbles off from the menu only the card opens. Nothing while a tour runs.</summary>
    public void Start(bool fromMenu)
    {
        if (IsRunning)
        {
            return;
        }
        if (fromMenu && !_settings.SpeechBubbles)
        {
            Begin(guide: null);
            return;
        }
        Read(firstLaunch: false);
    }

    /// <summary>The menu's Show Tour: starts after the menu has handled its click.</summary>
    public void ShowFromMenu() => _ui.Post(() => Start(fromMenu: true));

    /// <summary>The menu's Skip Tour: ends the tour after the menu has handled its click.</summary>
    public void SkipFromMenu() => _ui.Post(Skip);

    /// <summary>Reads the pets off the UI thread, then picks the guide; a read finishing after the tour ended (Skip)
    /// changes nothing.</summary>
    private void Read(bool firstLaunch)
    {
        var reading = State.Reading();
        SetState(reading);
        IReadOnlyList<PetRecord> records = [];
        _work.Run(() => records = _library.Pets(), failure =>
        {
            if (!ReferenceEquals(_state, reading))
            {
                return;
            }
            if (failure is not null)
            {
                Log($"tour: not started, the library is unreadable ({LogText.Failure(failure)})");
                SetState(State.Idle);
                return;
            }
            if (firstLaunch && records.Count > 0)
            {
                SetState(State.Idle);
                return;
            }
            Choose(records);
        });
    }

    /// <summary>Swift <c>start(fromMenu:)</c> after its read (:111-131).</summary>
    private void Choose(IReadOnlyList<PetRecord> records)
    {
        if (_settings.IsHidden)
        {
            if (!_persists)
            {
                Log("tour: --demo-tour does not change Hide All Pets; the tour starts only with pets shown");
                SetState(State.Idle);
                return;
            }
            _settings.IsHidden = false;
        }
        var guide = records.FirstOrDefault(record => _stage.IsLoaded(record.Id))
                    ?? records.FirstOrDefault(record => !record.Hidden)
                    ?? records.FirstOrDefault();
        if (guide is null)
        {
            InstallSample();
            return;
        }
        if (guide.Hidden)
        {
            if (!_persists)
            {
                Log("tour: --demo-tour does not show hidden pets; the tour starts only with a pet shown");
                SetState(State.Idle);
                return;
            }
            ShowPet(guide.Id);
        }
        Wait(guide.Id);
    }

    /// <summary>Skipped while installing, the install still completes: Boncuk then shows as an ordinary pet with no
    /// tour bubble, and the tour already counts as seen (Swift :134-147).</summary>
    private void InstallSample()
    {
        var installing = State.Installing();
        SetState(installing);
        PetRecord? installed = null;
        _work.Run(() => installed = _library.InstallSample(), failure =>
        {
            if (failure is not null)
            {
                Log($"tour: the sample pet could not be installed ({LogText.Failure(failure)})");
            }
            else if (installed is null)
            {
                Log("tour: the sample pet was not installed, the library has a pet now");
            }
            else
            {
                _stage.LibraryWritten();
                if (_persists)
                {
                    _settings.SamplePetInstalled = true;
                }
            }
            if (!ReferenceEquals(_state, installing))
            {
                return;
            }
            if (installed is not null)
            {
                Wait(installed.Id);
            }
            else
            {
                SetState(State.Idle);
            }
        });
    }

    /// <summary>Shows a pet hidden on its own, off the UI thread; the reload that follows starts it (Swift :149-160),
    /// asked for here as well as by the watcher.</summary>
    private void ShowPet(string id) =>
        _work.Run(() => _library.ShowPet(id), failure =>
        {
            if (failure is not null)
            {
                Log($"tour: could not show the guide ({LogText.Failure(failure)})");
                return;
            }
            _stage.LibraryWritten();
        });

    private void Wait(string guide)
    {
        SetState(State.Waiting(guide, _stage.Now + GuideWait));
        Pump();
    }

    private void Begin(string? guide)
    {
        var bubbles = _settings.SpeechBubbles;
        var shown = bubbles ? guide : null;
        _script = new TourScript(_stage.Now, bubbles);
        _skipRequested = false;
        SetState(State.Running(shown));
        if (shown is not null)
        {
            _stage.BeginGuide(shown);
        }
        Pump();
    }

    // Running (TourController.swift:177-251)

    /// <summary>Skip Tour: closes the bubble and the card and marks the tour seen, whatever state it is in.</summary>
    public void Skip()
    {
        switch (_state.Kind)
        {
            case StateKind.Idle:
                return;
            case StateKind.Running:
                _skipRequested = true;
                Pump();
                return;
            default:
                Finish();
                return;
        }
    }

    /// <summary>Steps the tour now: starts it once its guide is on screen (or gives up), or feeds the script one
    /// observation.</summary>
    public void Pump()
    {
        switch (_state.Kind)
        {
            case StateKind.Waiting:
                if (_stage.IsOnScreen(_state.Guide!))
                {
                    Begin(_state.Guide);
                }
                else if (_stage.Now > _state.Deadline)
                {
                    Log("tour: not started, its guide pet did not appear");
                    SetState(State.Idle);
                }
                return;
            case StateKind.Running:
                Step(_state.Guide);
                return;
            default:
                return;
        }
    }

    private void Step(string? guide)
    {
        if (_script is not { } script)
        {
            return;
        }
        if (guide is not null && !_stage.IsLoaded(guide) && _stage.LibraryUnreadable)
        {
            // The guide was stopped only because the library could not be read: end without marking it seen.
            Log("tour: ended, the library could not be read");
            Finish(markSeen: false);
            return;
        }
        var input = new TourScript.Input(
            Events: guide is null ? new HashSet<SpeechEvent>() : _stage.TakeGuideEvents(guide),
            GuideIsPresent: guide is not null && _stage.IsLoaded(guide) && !_settings.IsHidden,
            BubblesEnabled: _settings.SpeechBubbles,
            IsUserAway: _stage.IsUserAway || _stage.IsCovered,
            CardIsOpen: _card.IsShowing,
            SkipRequested: _skipRequested);
        // Finished is always the last command (TourScript.finish).
        foreach (var command in script.Step(_stage.Now, input))
        {
            CarryOut(command, guide);
        }
    }

    private void CarryOut(TourScript.Command command, string? guide)
    {
        var language = L10n.CurrentLanguage;
        switch (command)
        {
            case TourScript.Command.Show show when guide is not null:
                _stage.ShowGuideLine(guide, TourLines.Line(show.Step, _stage.NameOf(guide), language, _stage.CanDraw));
                break;
            case TourScript.Command.Cheer cheer when guide is not null:
                var cheers = TourLines.Cheers(cheer.Step, language);
                if (cheers.Count > 0)
                {
                    _stage.ShowGuideLine(guide, cheers[_random.NextIndex(cheers.Count)]);
                }
                break;
            case TourScript.Command.OpenCard:
                _card.Show(CopyPrompt, ImportFromCard, Skip);
                break;
            case TourScript.Command.CloseCard:
                _card.Hide();
                break;
            case TourScript.Command.Finished:
                Finish();
                break;
        }
    }

    private void CopyPrompt() => _clipboard.SetText(Prompts.Grid);

    /// <summary>The card's Import…: the tour ends (seen) and the import window opens (Swift :59-62).</summary>
    private void ImportFromCard()
    {
        Skip();
        _openImport();
    }

    /// <summary>Ends the tour: the bubble and the card close, and the tour counts as seen (except under
    /// <c>--demo-tour</c>, or when <paramref name="markSeen"/> is false).</summary>
    private void Finish(bool markSeen = true)
    {
        if (_state is { Kind: StateKind.Running, Guide: { } guide })
        {
            _stage.EndGuide(guide);
        }
        _card.Hide();
        _script = null;
        _skipRequested = false;
        SetState(State.Idle);
        if (_persists && markSeen)
        {
            _settings.TourSeen = true;
        }
    }

    /// <summary>Any state but idle keeps the pets' ticker running, so the tour reaches its end (and a guide that never
    /// appears is given up) even when no pet is ticking (Swift <c>state.didSet</c>).</summary>
    private void SetState(State state)
    {
        var wasRunning = IsRunning;
        _state = state;
        _stage.KeepTicking(this, IsRunning);
        if (wasRunning != IsRunning)
        {
            StateChanged?.Invoke();
        }
    }

    private void Log(string line) => _log?.Invoke(line);

    private enum StateKind
    {
        Idle,

        /// <summary>The library is being read (Windows; the Mac reads it at once).</summary>
        Reading,

        /// <summary>The sample pet is being installed.</summary>
        Installing,

        /// <summary>Waiting for the guide to show; given up at <see cref="State.Deadline"/>.</summary>
        Waiting,

        /// <summary>The script runs; <see cref="State.Guide"/> is null when only the card shows (bubbles were off).
        /// </summary>
        Running,
    }

    /// <summary>One state; a new instance each time, so a background result can tell whether its state is still the
    /// current one.</summary>
    private sealed class State
    {
        private State(StateKind kind, string? guide = null, double deadline = 0)
        {
            Kind = kind;
            Guide = guide;
            Deadline = deadline;
        }

        public static State Idle { get; } = new(StateKind.Idle);

        public StateKind Kind { get; }

        public string? Guide { get; }

        public double Deadline { get; }

        public static State Reading() => new(StateKind.Reading);

        public static State Installing() => new(StateKind.Installing);

        public static State Waiting(string guide, double deadline) => new(StateKind.Waiting, guide, deadline);

        public static State Running(string? guide) => new(StateKind.Running, guide);
    }
}

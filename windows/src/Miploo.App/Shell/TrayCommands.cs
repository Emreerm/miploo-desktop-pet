using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>Runs work off the UI thread (the thread pool in the app; inline or by hand in tests).</summary>
public interface IBackgroundWork
{
    void Run(Action work);
}

/// <summary>The thread pool.</summary>
public sealed class ThreadPoolWork : IBackgroundWork
{
    public static ThreadPoolWork Instance { get; } = new();

    private ThreadPoolWork()
    {
    }

    public void Run(Action work) => _ = Task.Run(work);
}

/// <summary>What the menu opens that this part does not own: the import window and the tour (part 5) and the
/// app's shutdown. A null hook does nothing (its item is disabled by <see cref="TrayMenuFeatures"/>).</summary>
public sealed record TrayHooks(Action Quit, Action? OpenImport = null, Action? ShowTour = null, Action? SkipTour = null)
{
    /// <summary>The menu items these hooks make available: Import with <see cref="OpenImport"/>, the tour items with
    /// both <see cref="ShowTour"/> and <see cref="SkipTour"/>.</summary>
    public TrayMenuFeatures Features => new(ImportWindow: OpenImport is not null, Tour: ShowTour is not null && SkipTour is not null);
}

/// <summary>What each tray menu item does (Swift <c>StatusMenu</c> actions, StatusMenu.swift:212-296). Call
/// <see cref="Run"/> on the UI thread. Settings go through <see cref="SettingsStore"/>, whose setters return at once
/// and write in the background; library work (the pet list write, the default pet read for a prompt) runs through
/// <see cref="IBackgroundWork"/>, so no item waits on the disk on the UI thread.</summary>
public sealed class TrayCommands
{
    private readonly SettingsStore _settings;
    private readonly PetLibrary _library;
    private readonly IStartWithWindows _start;
    private readonly IClipboardText _clipboard;
    private readonly Action _copied;
    private readonly IBackgroundWork _background;
    private readonly IUiThread _ui;
    private readonly TrayHooks _hooks;
    private readonly Action<string> _warn;

    /// <param name="copied">Called on the UI thread after each copy (the check-mark feedback).</param>
    /// <param name="warn">Gets a line for each failure (any thread).</param>
    public TrayCommands(SettingsStore settings, PetLibrary library, IStartWithWindows start, IClipboardText clipboard,
                        Action copied, IBackgroundWork background, IUiThread ui, TrayHooks hooks, Action<string> warn)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(copied);
        ArgumentNullException.ThrowIfNull(background);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(hooks);
        ArgumentNullException.ThrowIfNull(warn);
        _settings = settings;
        _library = library;
        _start = start;
        _clipboard = clipboard;
        _copied = copied;
        _background = background;
        _ui = ui;
        _hooks = hooks;
        _warn = warn;
    }

    /// <summary>Raised on the UI thread when the menu shows something that is not a setting and changed: the start
    /// entry was toggled, or a pet's Hide/Show finished or failed (the menu then shows the list as it is). Settings
    /// changes come from <see cref="SettingsStore.Changed"/>.</summary>
    public event Action? Changed;

    public void Run(TrayCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        switch (command)
        {
            case TrayCommand.OpenImport:
                _hooks.OpenImport?.Invoke();
                break;
            case TrayCommand.CopyPrompt { Action: null }:
                Copy(Prompts.Grid);
                break;
            case TrayCommand.CopyPrompt { Action: { } action, Full: var full }:
                CopyActionPrompt(action, full);
                break;
            case TrayCommand.SetSize { Size: var size }:
                _settings.PetSize = size;
                break;
            case TrayCommand.ToggleSpeechBubbles:
                _settings.SpeechBubbles = !_settings.SpeechBubbles;
                break;
            case TrayCommand.SetLanguage { Language: var language }:
                _settings.Language = language;
                break;
            case TrayCommand.TogglePet { Id: var id, Hide: var hide }:
                TogglePet(id, hide);
                break;
            case TrayCommand.ToggleHidden:
                _settings.IsHidden = !_settings.IsHidden;
                break;
            case TrayCommand.SetStartWithWindows { On: var on }:
                SetStartWithWindows(on);
                break;
            case TrayCommand.ShowTour:
                _hooks.ShowTour?.Invoke();
                break;
            case TrayCommand.SkipTour:
                _hooks.SkipTour?.Invoke();
                break;
            case TrayCommand.Quit:
                _settings.FlushAtExit();
                _hooks.Quit();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(command), command, "Unknown tray command.");
        }
    }

    /// <summary>The Mac reads the default pet again when the item is clicked (StatusMenu.swift:223-226): the follow-up
    /// prompt once anything is imported, the full one before that or when asked for. A library that cannot be read
    /// counts as nothing imported (<c>try?</c>), so the full prompt is copied.</summary>
    private void CopyActionPrompt(PetAction action, bool full)
    {
        _background.Run(() =>
        {
            IReadOnlySet<PetAction> imported = new HashSet<PetAction>();
            Guarded("copy prompt: the default pet could not be read", () => imported = ReadDefaultActions());
            var prompt = Prompts.MenuPrompt(action, hasImportedActions: imported.Count > 0, fullRequested: full);
            _ui.Post(() => Copy(prompt));
        });
    }

    private IReadOnlySet<PetAction> ReadDefaultActions()
    {
        var first = _library.DefaultPet(createIfNone: false);
        var pets = new TrayMenuPets.Readable(first is null ? [] : [first]);
        return TrayMenuState.ReadDefaultPetActions(_library, pets);
    }

    private void Copy(string prompt)
    {
        _clipboard.SetText(prompt);
        _copied();
    }

    /// <summary>Sets the entry off the UI thread: the Store copy's startup task answers asynchronously (and the Run key
    /// is the registry). The menu is built again when the call has returned, so the item shows what the system now
    /// says, never an assumed flip. A call still running at quit does not hold the exit (a pool thread).</summary>
    private void SetStartWithWindows(bool on)
    {
        _background.Run(() =>
        {
            _start.Set(on);
            _ui.Post(() => Changed?.Invoke());
        });
    }

    /// <summary>Writes off the UI thread: the library waits for its file lock (StatusMenu.swift:268-281). Success
    /// shows through the library watcher like any other change; failure is logged, and the menu is built again so it
    /// shows the list as it really is.</summary>
    private void TogglePet(string id, bool hide)
    {
        _background.Run(() =>
        {
            Guarded($"pets: {(hide ? "hiding" : "showing")} {id} failed", () => _library.SetHidden(hide, id));
            _ui.Post(() => Changed?.Invoke());
        });
    }

    /// <summary>Runs <paramref name="body"/>; the library's own failures (its documented exceptions) are logged with
    /// <paramref name="what"/>.</summary>
    private void Guarded(string what, Action body)
    {
        try
        {
            body();
        }
        catch (Exception error) when (error is PetLibraryException or PetStoreException or FileLockException
                                      || FileErrors.IsFileSystem(error))
        {
            _warn($"{what} ({LogText.Failure(error)})");
        }
    }
}

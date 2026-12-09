using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell.Import;

/// <summary>What the import window's views ask the controller to do; each one that drops work is confirmed there
/// (Swift <c>ImportWindowActions</c>).</summary>
public interface IImportWindowActions
{
    /// <summary>The selected pet's name while it is not shown on the desktop (hidden itself, or every pet hidden).</summary>
    string? HiddenPetName { get; }

    void Select(string id);

    void Add();

    void Delete(string id);

    /// <summary>The strip's pencil: opens the selected pet's name.</summary>
    void BeginRename();

    void UpdateDraft(string draft);

    /// <summary>Return, focus loss, Escape and the cancel button of the name field.</summary>
    void EndRename(RenameSession.Request request);

    /// <summary>Choose File (asks first when work would be dropped, then opens the file dialog).</summary>
    void ChooseFile();

    /// <summary>The file the dialog returned (already asked for).</summary>
    void FileChosen(string path);

    /// <summary>A file dropped anywhere on the window.</summary>
    void DropFile(string path);

    void SelectAction(PetAction action);

    void Save();

    /// <summary>The window's close button: true when the window may close now; otherwise the controller asks and
    /// closes it itself when the answer is Discard.</summary>
    bool CloseRequested();
}

/// <summary>The import window as its controller sees it. Call everything on the UI thread.</summary>
public interface IImportWindowView
{
    /// <summary>The window closed (by the user, the system or <see cref="Close"/>); it is not shown again.</summary>
    event Action? Closed;

    /// <summary>Shows the new window, activated (a normal window: focus and a taskbar button, unlike pet windows).</summary>
    void Open();

    /// <summary>Brings the open window forward and activates it (restored when minimised).</summary>
    void BringForward();

    /// <summary>Shows <paramref name="pets"/> and the selected pet's <paramref name="model"/> (null: no pet selected).</summary>
    void Show(PetLibraryModel pets, ImportModel? model);

    /// <summary>Draws everything again (a new language, the pets hidden or shown).</summary>
    void Refresh();

    /// <summary>Opens the file dialog; a chosen file comes back through <see cref="IImportWindowActions.FileChosen"/>.</summary>
    void PickFile();

    /// <summary>Asks <paramref name="question"/> in the window; <paramref name="answer"/> gets true for the button that
    /// goes ahead, false for Cancel, Escape or the dialog closing.</summary>
    void Ask(ImportQuestion question, Action<bool> answer);

    /// <summary>Closes the window without asking.</summary>
    void Close();
}

/// <summary>How a quit request was answered.</summary>
public enum QuitReply
{
    /// <summary>Nothing unsaved (or no window): quit at once.</summary>
    Now,

    /// <summary>The window asks first; the reply comes later.</summary>
    Later,

    /// <summary>An open name cannot be used, or a question is already up: do not quit.</summary>
    Cancel,
}

/// <summary>Owns the single import window (Swift <c>ImportWindowController</c>). Opening it again brings the same
/// window forward; a closed window is gone, so the next opening starts from what is saved, not a half-finished import.
/// <para>The window works on the pet selected in its strip: its <see cref="ImportModel"/> is rebuilt whenever the
/// selection changes, and every save is checked under the library lock against that pet still existing. Anything that
/// would drop unsaved work (another pet or action, New Pet, another file, closing, quitting) goes through
/// <see cref="WhenConfirmed"/>. An open rename is ended first by the core rule (<see cref="RenameSession"/>) before
/// selecting, adding, deleting, closing or quitting; an invalid name stops the request.</para>
/// <para>Call everything on the UI thread.</para></summary>
public sealed class ImportWindowController : IImportWindowActions
{
    private readonly PetLibrary _library;
    private readonly SettingsStore _settings;
    private readonly IImageFile _images;
    private readonly IImportWork _work;
    private readonly Func<IImportWindowActions, IImportWindowView> _create;
    private readonly Action<string>? _log;
    private IImportWindowView? _view;
    private PetLibraryModel? _pets;
    private ImportModel? _model;
    private string? _modelPetId;
    private bool _isConfirming;
    private bool _closeConfirmed;
    private string? _pendingPath;

    /// <param name="create">Builds a new window (not shown yet) that reports to the given actions.</param>
    /// <param name="log">Hears library failures (the Mac's logger).</param>
    public ImportWindowController(PetLibrary library, SettingsStore settings, IImageFile images, IImportWork work,
                                  Func<IImportWindowActions, IImportWindowView> create, Action<string>? log = null)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _images = images ?? throw new ArgumentNullException(nameof(images));
        _work = work ?? throw new ArgumentNullException(nameof(work));
        _create = create ?? throw new ArgumentNullException(nameof(create));
        _log = log;
    }

    public bool IsOpen => _view is not null;

    /// <summary>A question is up.</summary>
    public bool IsConfirming => _isConfirming;

    /// <summary>The window's pets (tests).</summary>
    internal PetLibraryModel? Pets => _pets;

    /// <summary>The selected pet's import (tests).</summary>
    internal ImportModel? Model => _model;

    public string? HiddenPetName =>
        _pets?.SelectedPet is { } pet && (pet.Hidden || _settings.IsHidden) ? pet.Name : null;

    /// <summary>Opens the window, or brings the open one forward; with <paramref name="path"/>, that file is then loaded
    /// as if dropped (asked first when work would be dropped).</summary>
    public void Open(string? path = null)
    {
        if (_view is { } open)
        {
            open.BringForward();
        }
        else
        {
            MakeWindow().Open();
        }
        if (!string.IsNullOrEmpty(path))
        {
            DropFile(path);
        }
    }

    /// <summary>A setting changed (the language, every pet hidden): the open window draws itself again.</summary>
    public void SettingsChanged() => _view?.Refresh();

    /// <summary>The library changed on disk (the coordinator's reload): the strip reads it again.</summary>
    public void LibraryChanged() => _pets?.Reload();

    /// <summary>The app is quitting (Swift <c>terminationReply</c>). No question when the window is closed or nothing
    /// is unsaved; an invalid open name, or a question already up, cancels the quit and brings the window forward.</summary>
    /// <param name="reply">With <see cref="QuitReply.Later"/>: true to quit, false to stay.</param>
    public QuitReply RequestQuit(Action<bool> reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        if (_view is not { } view)
        {
            return QuitReply.Now;
        }
        if (_isConfirming || !EndRenameNow(RenameSession.Request.CloseWindow))
        {
            view.BringForward();
            return QuitReply.Cancel;
        }
        if (!(_model?.UnsavedChanges.NeedsConfirmation ?? false))
        {
            return QuitReply.Now;
        }
        view.BringForward();
        WhenConfirmed(() => reply(true), boundToPet: false, cancelled: () => reply(false));
        return QuitReply.Later;
    }

    /// <summary>The tray's Quit (Swift <c>applicationShouldTerminate</c>): quits at once with no window or nothing
    /// unsaved; otherwise asks in the window and quits only on Discard. An invalid open name, or a question already
    /// up, keeps the app running.</summary>
    public static void Quit(ImportWindowController? import, Action shutdown)
    {
        ArgumentNullException.ThrowIfNull(shutdown);
        if (import is null)
        {
            shutdown();
            return;
        }
        if (import.RequestQuit(proceed =>
            {
                if (proceed)
                {
                    shutdown();
                }
            }) == QuitReply.Now)
        {
            shutdown();
        }
    }

    /// <summary>The tray's Quit hook, wired before any import window exists: the window is looked up when Quit is
    /// chosen, so one opened later still asks first.</summary>
    public static Action QuitHook(Func<ImportWindowController?> current, Action shutdown)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(shutdown);
        return () => Quit(current(), shutdown);
    }

    /// <summary>The library-change hook, subscribed at launch: the open window, if any, reloads its strip.</summary>
    public static Action LibraryHook(Func<ImportWindowController?> current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return () => current()?.LibraryChanged();
    }

    // MARK: - Actions

    public void Select(string id)
    {
        if (_pets is not { } pets || id == pets.SelectedId)
        {
            return;
        }
        pets.EndRename(RenameSession.Request.SelectOtherPet, () => WhenConfirmed(() => _pets?.Select(id)));
    }

    public void Add() =>
        _pets?.EndRename(RenameSession.Request.AddPet, () => WhenConfirmed(() => _pets?.Add()));

    public void Delete(string id)
    {
        if (_isConfirming || _pets is not { } pets)
        {
            return;
        }
        pets.EndRename(RenameSession.Request.DeletePet, () =>
        {
            // The question holds the id; a pet removed meanwhile is not deleted twice.
            if (_isConfirming || _view is not { } view || _pets?.Pets.FirstOrDefault(pet => pet.Id == id) is not { } pet)
            {
                return;
            }
            _isConfirming = true;
            view.Ask(new ImportQuestion.Delete(pet.Name), proceed =>
            {
                _isConfirming = false;
                if (proceed)
                {
                    _pets?.Delete(id);
                }
            });
        });
    }

    public void BeginRename()
    {
        if (_pets is { SelectedId: { } id } pets)
        {
            pets.BeginRename(id);
        }
    }

    public void UpdateDraft(string draft) => _pets?.UpdateDraft(draft);

    public void EndRename(RenameSession.Request request) => _pets?.EndRename(request, () => { });

    public void ChooseFile() => WhenConfirmed(() => _view?.PickFile());

    public void FileChosen(string path)
    {
        if (!string.IsNullOrEmpty(path))
        {
            _model?.Load(path);
        }
    }

    /// <summary>Before the library has been read (a file given with <c>--open-import</c>), the file waits for the
    /// selected pet's import.</summary>
    public void DropFile(string path)
    {
        if (string.IsNullOrEmpty(path) || _view is null)
        {
            return;
        }
        if (_model is null)
        {
            _pendingPath = _pets is { SelectedId: null, IsWorking: true } ? path : null;
            return;
        }
        WhenConfirmed(() => _model?.Load(path));
    }

    /// <summary>A stored sheet with changes is replaced by another action's sheet, so that asks first; a loaded file or
    /// a grid sheet stays on screen across tabs.</summary>
    public void SelectAction(PetAction action)
    {
        if (_model is not { } model || action == model.SelectedAction)
        {
            return;
        }
        WhenConfirmed(() =>
        {
            if (_model is { } current)
            {
                current.SelectedAction = action;
            }
        }, needed: model.ShowingAnotherActionNeedsConfirmation);
    }

    public void Save() => _model?.Save();

    public bool CloseRequested()
    {
        if (_closeConfirmed)
        {
            return true;
        }
        if (_isConfirming || !EndRenameNow(RenameSession.Request.CloseWindow))
        {
            return false;
        }
        if (!(_model?.UnsavedChanges.NeedsConfirmation ?? false))
        {
            return true;
        }
        WhenConfirmed(() =>
        {
            _closeConfirmed = true;
            _view?.Close();
        }, boundToPet: false);
        return false;
    }

    // MARK: - Building

    /// <summary>Reads the library as it opens; an unreadable library still opens, with the strip and Save disabled.</summary>
    private IImportWindowView MakeWindow()
    {
        var pets = new PetLibraryModel(_library, _settings, _work, _log);
        pets.SelectedPetRemoved = removed =>
        {
            var dropped = _model?.UnsavedChanges.NeedsConfirmation ?? false;
            pets.Notice = LocalizedText.Key(dropped ? L10n.Key.PetRemovedChangesDropped : L10n.Key.PetRemovedElsewhere,
                new LocalizedText.Argument.Text(removed.Name));
        };
        _pets = pets;
        var view = _create(this);
        _view = view;
        view.Closed += () =>
        {
            if (ReferenceEquals(_view, view))
            {
                WindowClosed();
            }
        };
        pets.Changed += () =>
        {
            if (ReferenceEquals(_pets, pets) && pets.SelectedId != _modelPetId)
            {
                SelectionChanged(pets.SelectedId);
            }
        };
        view.Show(pets, null);
        pets.Open(preferredName: null);
        return view;
    }

    /// <summary>The work on screen belongs to the previous pet; it was confirmed away or its pet is gone.</summary>
    private void SelectionChanged(string? id)
    {
        _modelPetId = id;
        _model = id is null || _pets is null ? null : MakeModel(_pets, id);
        if (_model is { } model && _pendingPath is { } path)
        {
            _pendingPath = null;
            model.Load(path);
        }
        if (_view is { } view && _pets is { } pets)
        {
            view.Show(pets, _model);
        }
    }

    private ImportModel MakeModel(PetLibraryModel pets, string id)
    {
        var model = new ImportModel(pets.Store(id), pets.GuardedWrite(id), _images, _work);
        model.PetGone = () => _pets?.Reload();
        var saved = false;
        model.Changed += () =>
        {
            // A save clears the strip's notice (Swift `saved`).
            var savedNow = model.LastSave is not null || model.LastGridSave is not null;
            if (savedNow && !saved && ReferenceEquals(_model, model) && _pets is { } current)
            {
                current.Notice = null;
            }
            saved = savedNow;
        };
        return model;
    }

    /// <summary>A fresh model next time, so the window reopens on what is saved, not a half-finished import.</summary>
    private void WindowClosed()
    {
        _pets?.Stop();
        _view = null;
        _pets = null;
        _model = null;
        _modelPetId = null;
        _closeConfirmed = false;
        _isConfirming = false;
        _pendingPath = null;
    }

    // MARK: - Confirmations

    /// <summary>Runs <paramref name="action"/> at once when nothing unsaved would be lost (or <paramref name="needed"/>
    /// is false); otherwise asks first. Cancel keeps everything and runs <paramref name="cancelled"/>. Ignored (and
    /// <paramref name="cancelled"/> run) while a question is already up, so a second drop cannot slip past the first.
    /// With <paramref name="boundToPet"/>, the answer only counts for the pet and the work it was asked about: if that
    /// pet was removed while the question was up (its work already dropped, with the footer notice), Discard does not
    /// run the action on the fallback pet.</summary>
    private void WhenConfirmed(Action action, bool? needed = null, bool boundToPet = true, Action? cancelled = null)
    {
        if (_isConfirming)
        {
            cancelled?.Invoke();
            return;
        }
        var loss = _model?.UnsavedChanges.Loss;
        if (_view is not { } view || !(needed ?? loss is not null))
        {
            action();
            return;
        }
        _isConfirming = true;
        var askedPet = _pets?.SelectedId;
        var askedModel = _model;
        var question = new ImportQuestion.Discard(loss ?? UnsavedChanges.LossKind.FrameMarks, _pets?.SelectedPet?.Name ?? "");
        view.Ask(question, proceed =>
        {
            _isConfirming = false;
            if (!proceed)
            {
                cancelled?.Invoke();
                return;
            }
            var stillThere = _pets?.SelectedId == askedPet && ReferenceEquals(_model, askedModel);
            if (stillThere || !boundToPet)
            {
                action();
            }
        });
    }

    /// <summary>Ends an open rename for closing or quitting, which cannot wait for a commit: true when nothing is open
    /// or the name is unchanged; a changed valid name is committed and the request stops this time (it is asked again
    /// once saved); an invalid one stays open with its reason.</summary>
    private bool EndRenameNow(RenameSession.Request request)
    {
        if (_pets is not { } pets || pets.Rename is null)
        {
            return true;
        }
        var ended = false;
        pets.EndRename(request, () => ended = true);
        return ended;
    }
}

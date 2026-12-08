namespace Miploo.App.Shell.Import;

/// <summary>The import window as its controller sees it. Call everything on the UI thread.</summary>
public interface IImportWindowView
{
    /// <summary>A file the user chose in the file picker or dropped anywhere on the window.</summary>
    event Action<string>? FileChosen;

    /// <summary>The window closed (by the user or the system); it is not shown again.</summary>
    event Action? Closed;

    /// <summary>Shows the new window, activated (it is a normal window: it takes the focus and has a taskbar
    /// button, unlike the pet windows).</summary>
    void Open();

    /// <summary>Brings the open window forward and activates it (restored when minimised).</summary>
    void BringForward();

    /// <summary>Draws every text again in <see cref="Miploo.Core.L10n"/>'s current language (no string is left in
    /// the old one).</summary>
    void ShowTexts();
}

/// <summary>Owns the single import window (Swift <c>ImportWindowController</c>): opening it again brings the same window
/// forward; a closed window is gone, so the next opening starts from what is saved, not a half-finished import.</summary>
/// <remarks>Part 5 Task 3, first slice: the window, its drop zone, file picker and whole-window drop. The pet strip,
/// the models and the confirmations before unsaved work is dropped come with the following tasks.</remarks>
public sealed class ImportWindowController
{
    private readonly Func<IImportWindowView> _create;
    private readonly Action<string> _fileChosen;
    private IImportWindowView? _view;

    /// <param name="create">Builds a new window (not shown yet).</param>
    /// <param name="fileChosen">Gets each file chosen or dropped in the window, and the file given to
    /// <see cref="Open"/>.</param>
    public ImportWindowController(Func<IImportWindowView> create, Action<string> fileChosen)
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(fileChosen);
        _create = create;
        _fileChosen = fileChosen;
    }

    /// <summary>The window is open.</summary>
    public bool IsOpen => _view is not null;

    /// <summary>Opens the window, or brings the open one forward; with <paramref name="path"/>, that file is then
    /// handled as if chosen in the window (the Mac's <c>show(loading:)</c>).</summary>
    public void Open(string? path = null)
    {
        if (_view is { } open)
        {
            open.BringForward();
        }
        else
        {
            var view = _create();
            view.FileChosen += OnFileChosen;
            view.Closed += () =>
            {
                view.FileChosen -= OnFileChosen;
                if (ReferenceEquals(_view, view))
                {
                    _view = null;
                }
            };
            _view = view;
            view.Open();
        }
        if (!string.IsNullOrEmpty(path) && _view is not null)
        {
            _fileChosen(path);
        }
    }

    /// <summary>The app's language changed: the open window draws its texts again.</summary>
    public void LanguageChanged() => _view?.ShowTexts();

    private void OnFileChosen(string path)
    {
        if (!string.IsNullOrEmpty(path))
        {
            _fileChosen(path);
        }
    }
}

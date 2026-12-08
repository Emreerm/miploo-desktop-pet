using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform.Storage;
using Miploo.App.Shell;
using Miploo.App.Shell.Import;
using Miploo.Core;
using IPointer = Miploo.App.Platform.IPointer;

namespace Miploo.App.Views.Import;

/// <summary>Picks one image file for the import window.</summary>
internal interface IImageFilePicker
{
    /// <summary>The chosen file's local path; null when cancelled or the item has no local path.</summary>
    Task<string?> Pick(TopLevel owner, string language);
}

/// <summary>The system's file dialog (Swift <c>NSOpenPanel</c> with images only), through Avalonia's storage provider.
/// The Mac's panel message is the dialog's title; Windows dialogs have no message line.</summary>
internal sealed class StorageImageFilePicker : IImageFilePicker
{
    /// <summary>The image types the import reads (Skia: PNG, JPEG, WebP, BMP, GIF).</summary>
    public static IReadOnlyList<string> Patterns { get; } = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"];

    public static StorageImageFilePicker Instance { get; } = new();

    /// <summary>The dialog's options in the window's language: the Mac panel's message as the title, one file, and one
    /// filter named in words (the patterns are not part of the name; Windows lists them after it).</summary>
    public static FilePickerOpenOptions Options(string language) => new()
    {
        Title = L10n.String(L10n.Key.ImportPanelMessage, language),
        AllowMultiple = false,
        FileTypeFilter = [new FilePickerFileType(L10n.String(L10n.Key.ImportFileFilterName, language)) { Patterns = [.. Patterns] }],
    };

    public async Task<string?> Pick(TopLevel owner, string language)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var files = await owner.StorageProvider.OpenFilePickerAsync(Options(language)).ConfigureAwait(true);
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }
}

/// <summary>The import window (Swift <c>ImportWindowController.makeWindow</c> and <c>ImportWindowContent</c>): a normal
/// titled window, not resizable, fitted to the work area of the display under the pointer and centred in it. The pet
/// strip runs along the top; below it the selected pet's import, or, with no pet selected, why not. The whole window
/// takes a dropped file while a pet is selected; while a file is dragged over it the drop zone lights up (or, when the
/// drop zone is not on screen, the whole window does).</summary>
/// <remarks>Light and dark follow the system. The window draws what its models say, again on every change; the
/// controller decides everything else. Call everything on the UI thread.</remarks>
internal sealed class ImportWindow : Window, IImportWindowView
{
    private readonly IImportWindowActions _actions;
    private readonly IImageFilePicker _picker;
    private readonly Func<string> _language;
    private readonly Action<string> _warn;
    private readonly IPointer? _pointer;
    private readonly Panel _highlight;
    private readonly TextBlock _highlightLabel;
    private readonly Panel _bodyHost = new();
    private readonly Avalonia.Controls.Shapes.Rectangle _stripDivider = new() { Height = 1, IsHitTestVisible = false };
    private PetLibraryModel? _pets;
    private ImportModel? _model;
    private ImportBodyView? _body;
    private readonly PreviewClock _clock;
    private string? _shownLanguage;
    private bool _picking;
    private bool _targeted;

    /// <param name="actions">Hears every request (the controller).</param>
    /// <param name="picker">The file dialog.</param>
    /// <param name="language">The language texts are drawn in (<see cref="L10n.CurrentLanguage"/> in the app).</param>
    /// <param name="warn">Gets a line for a failure (the file dialog refused to open).</param>
    /// <param name="pointer">Chooses the display the window opens on; the primary display without it.</param>
    /// <param name="clock">Drives the previews (tests script it); the window's own dispatcher timer without it.</param>
    public ImportWindow(IImportWindowActions actions, IImageFilePicker picker, Func<string> language, Action<string> warn,
                        IPointer? pointer = null, PreviewClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(picker);
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(warn);
        _actions = actions;
        _picker = picker;
        _language = language;
        _warn = warn;
        _pointer = pointer;
        _clock = clock ?? PreviewClock.Real();
        CanResize = false;
        CanMaximize = false;
        ShowInTaskbar = true;
        ShowActivated = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SizeToContent = SizeToContent.Manual;

        Strip = new PetStripView(actions);
        var root = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(Strip, Dock.Top);
        DockPanel.SetDock(_stripDivider, Dock.Top);
        root.Children.Add(Strip);
        root.Children.Add(_stripDivider);
        root.Children.Add(_bodyHost);
        _highlightLabel = new TextBlock { FontSize = 13, FontWeight = FontWeight.SemiBold };
        _highlight = new Panel
        {
            Margin = new Thickness(8),
            IsHitTestVisible = false,
            IsVisible = false,
            Children =
            {
                new Rectangle { RadiusX = ImportStyle.DropZoneCornerRadius, RadiusY = ImportStyle.DropZoneCornerRadius },
                new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    CornerRadius = new CornerRadius(100),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(14, 8),
                    Child = _highlightLabel,
                },
            },
        };
        // The strip and steps keep the Mac's width; a window narrowed to its work area scrolls them sideways.
        root.Width = ImportWindowFit.LayoutWidth;
        Sideways = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = root,
        };
        Content = new Panel { Children = { Sideways, _highlight } };

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => SetTargeted(false));
        AddHandler(DragDrop.DropEvent, OnDrop);
        ActualThemeVariantChanged += (_, _) => Refresh();
        Opened += (_, _) => FitToFrame();
        Closing += (_, e) =>
        {
            if (AsksOnClose(e.CloseReason, e.IsProgrammatic) && !_actions.CloseRequested())
            {
                e.Cancel = true;
            }
        };
        // Minimised or hidden, the previews stop.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty || e.Property == IsVisibleProperty)
            {
                _clock.IsPaused = WindowState == WindowState.Minimized || !IsVisible;
            }
        };
        Closed += (_, _) =>
        {
            _clock.IsPaused = true;
            Unbind();
            ClosedView?.Invoke();
        };

        Refresh();
        Fit(ImportWindowFit.EstimatedTitleBarHeight);
    }

    event Action? IImportWindowView.Closed
    {
        add => ClosedView += value;
        remove => ClosedView -= value;
    }

    private event Action? ClosedView;

    internal PetStripView Strip { get; }

    /// <summary>Scrolls the strip and steps sideways when the window is narrower than they are.</summary>
    internal ScrollViewer Sideways { get; }

    /// <summary>The selected pet's import (null with no pet selected).</summary>
    internal ImportBodyView? Body => _body;

    /// <summary>Step 1's drop zone (null with no pet selected).</summary>
    internal DropZoneView? DropZone => _body?.Sheet.DropZone;

    /// <summary>The text shown with no pet selected (null while a pet is).</summary>
    internal TextBlock? UnavailableText { get; private set; }

    /// <summary>The previews' clock (tests).</summary>
    internal PreviewClock Clock => _clock;

    /// <summary>The question on screen (tests).</summary>
    internal ConfirmDialog? Question { get; private set; }

    /// <summary>The window-wide drop highlight is on screen.</summary>
    internal bool ShowsWindowHighlight => _highlight.IsVisible;

    /// <summary>A file is being dragged over the window.</summary>
    internal bool IsDropTargeted => _targeted;

    /// <summary>Step 1's large drop zone is on screen; while it is, it lights up itself instead of the whole window.</summary>
    internal bool ShowsDropZone => DropZone is { IsVisible: true };

    internal string HighlightText => _highlightLabel.Text ?? "";

    void IImportWindowView.Open()
    {
        Show();
        Activate();
    }

    public void BringForward()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
    }

    public void Show(PetLibraryModel pets, ImportModel? model)
    {
        ArgumentNullException.ThrowIfNull(pets);
        if (!ReferenceEquals(pets, _pets))
        {
            if (_pets is not null)
            {
                _pets.Changed -= Refresh;
            }
            _pets = pets;
            pets.Changed += Refresh;
        }
        if (!ReferenceEquals(model, _model))
        {
            if (_model is not null)
            {
                _model.Changed -= Refresh;
            }
            _model = model;
            _body = null;
            if (model is not null)
            {
                model.Changed += Refresh;
                _body = new ImportBodyView(_actions, model, _clock);
            }
        }
        Refresh();
    }

    /// <summary>Draws everything again from the models, in the current language and theme.</summary>
    public void Refresh()
    {
        var language = _language();
        var palette = ImportStyle.For(ActualThemeVariant);
        _shownLanguage = language;
        Title = L10n.String(L10n.Key.ImportWindowTitle, language);
        _highlightLabel.Text = L10n.String(L10n.Key.ImportDropTitle, language);
        _stripDivider.Fill = new ImmutableSolidColorBrush(palette.Hairline);
        ApplyLook();
        if (_pets is not { } pets)
        {
            Strip.IsVisible = false;
            return;
        }
        Strip.IsVisible = true;
        Strip.Update(pets, language, palette);
        if (_body is { } body)
        {
            UnavailableText = null;
            if (!ReferenceEquals(_bodyHost.Children.FirstOrDefault(), body))
            {
                _bodyHost.Children.Clear();
                _bodyHost.Children.Add(body);
            }
            body.Update(pets, language, palette);
        }
        else
        {
            _bodyHost.Children.Clear();
            _bodyHost.Children.Add(Unavailable(pets, language, palette));
        }
        if (_targeted)
        {
            SetTargeted(true);
        }
    }

    public void PickFile() => _ = ChooseFile();

    public void Ask(ImportQuestion question, Action<bool> answer)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(answer);
        var dialog = new ConfirmDialog(question, _shownLanguage ?? _language(), ImportStyle.For(ActualThemeVariant), proceed =>
        {
            Question = null;
            answer(proceed);
        });
        Question = dialog;
        _ = dialog.ShowDialog(this);
    }

    void IImportWindowView.Close() => Close();

    /// <summary>The close button and Alt+F4 ask about unsaved work. The controller's own Close, the app quitting (it has
    /// asked already) and Windows ending the session do not: a question must never hold up a shutdown.</summary>
    internal static bool AsksOnClose(WindowCloseReason reason, bool isProgrammatic) =>
        !isProgrammatic && reason is WindowCloseReason.WindowClosing or WindowCloseReason.Undefined;

    /// <summary>The library was unreadable when the window opened, or an outside change left it with no pets (the
    /// window then waits for New Pet rather than creating one itself).</summary>
    private StackPanel Unavailable(PetLibraryModel pets, string language, ImportPalette palette)
    {
        var problem = LibraryNotice(pets, language);
        var icon = problem is null ? (Control)new PawGlyph(22, palette.Secondary) : Glyph.Of(Glyph.Warning, 22, palette.Orange);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        UnavailableText = Ui.Text(problem ?? L10n.String(L10n.Key.PetsEmpty, language), 12, palette.Secondary, wrap: true);
        UnavailableText.TextAlignment = TextAlignment.Center;
        UnavailableText.MaxWidth = 360;
        UnavailableText.HorizontalAlignment = HorizontalAlignment.Center;
        var panel = new StackPanel
        {
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { icon, UnavailableText },
        };
        if (pets.Notice is { } notice)
        {
            var line = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Margin = new Thickness(0, 4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Children = { Glyph.Of(Glyph.Info, 12, palette.Secondary), Ui.Text(notice.String(language), 12, palette.Secondary) },
            };
            panel.Children.Add(line);
        }
        return panel;
    }

    /// <summary>Why the strip and Save are disabled, while the library cannot be read.</summary>
    internal static string? LibraryNotice(PetLibraryModel pets, string language) =>
        pets.LibraryProblem is { } key
            ? $"{L10n.String(key, language)}. {L10n.String(L10n.Key.PetLibraryPaused, language)}"
            : null;

    private void Unbind()
    {
        if (_pets is not null)
        {
            _pets.Changed -= Refresh;
        }
        if (_model is not null)
        {
            _model.Changed -= Refresh;
        }
    }

    /// <summary>Opens the file dialog (Choose File). One at a time; a dialog that cannot open is logged and leaves
    /// the window as it was.</summary>
    internal async Task ChooseFile()
    {
        if (_picking)
        {
            return;
        }
        _picking = true;
        try
        {
            var path = await _picker.Pick(this, _shownLanguage ?? _language()).ConfigureAwait(true);
            if (!string.IsNullOrEmpty(path))
            {
                _actions.FileChosen(path);
            }
        }
#pragma warning disable CA1031 // A dialog the system refuses must not take the window down; it is logged.
        catch (Exception error)
#pragma warning restore CA1031
        {
            _warn($"import: the file dialog did not open ({error.GetType().Name}: {error.Message})");
        }
        finally
        {
            _picking = false;
        }
    }

    /// <summary>The first local file or folder in a drop; null when there is none (text, a web image).</summary>
    internal static string? DroppedPath(IDataTransfer? data)
    {
        if (data is null)
        {
            return null;
        }
        foreach (var item in data.TryGetFiles() ?? [])
        {
            if (item.TryGetLocalPath() is { Length: > 0 } path)
            {
                return path;
            }
        }
        return null;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        // With no pet selected there is nothing to import into (Swift `handleDrop`).
        var accepts = _model is not null && e.DataTransfer.Contains(DataFormat.File);
        e.DragEffects = accepts ? DragDropEffects.Copy : DragDropEffects.None;
        SetTargeted(accepts);
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        SetTargeted(false);
        var path = _model is null ? null : DroppedPath(e.DataTransfer);
        e.DragEffects = path is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
        if (path is not null)
        {
            _actions.DropFile(path);
        }
    }

    private void SetTargeted(bool targeted)
    {
        _targeted = targeted;
        if (DropZone is { } zone)
        {
            zone.IsTargeted = targeted && ShowsDropZone;
        }
        _highlight.IsVisible = targeted && !ShowsDropZone;
    }

    private void ApplyLook()
    {
        var palette = ImportStyle.For(ActualThemeVariant);
        var wash = (Rectangle)_highlight.Children[0];
        wash.Fill = new ImmutableSolidColorBrush(ImportStyle.WithOpacity(palette.Accent, ImportStyle.DropTargetWash));
        wash.Stroke = new ImmutableSolidColorBrush(palette.Accent);
        wash.StrokeThickness = ImportStyle.DropTargetLineWidth;
        wash.StrokeDashArray = ImportStyle.Dash(ImportStyle.DropTargetLineWidth);
        var capsule = (Border)_highlight.Children[1];
        capsule.Background = new ImmutableSolidColorBrush(palette.Panel);
        capsule.BorderBrush = new ImmutableSolidColorBrush(ImportStyle.WithOpacity(palette.Accent, 0.5));
    }

    /// <summary>The display under the pointer (else the primary one): its work area and scale.</summary>
    private (Miploo.Core.PixelRect? WorkArea, double Scaling) Display()
    {
        var screens = (Screens?.All ?? [])
            .Select(screen => new PopupScreen(screen.Bounds, screen.WorkingArea, screen.Scaling, screen.IsPrimary))
            .ToList();
        if (TrayPopupPlacement.ScreenFor(_pointer?.Position, screens) is not { } chosen)
        {
            return (null, 1);
        }
        var area = chosen.WorkArea.Width > 0 && chosen.WorkArea.Height > 0 ? chosen.WorkArea : chosen.Bounds;
        return (new Miploo.Core.PixelRect(area.X, area.Y, area.Width, area.Height), chosen.Scaling);
    }

    /// <summary>Sizes the window for its display and centres it there.</summary>
    private void Fit(double titleBarHeight)
    {
        var (workArea, scaling) = Display();
        var size = ImportWindowFit.ContentSize(workArea, scaling, titleBarHeight);
        Width = size.Width;
        Height = size.Height;
        if (workArea is { } area)
        {
            var frame = ImportWindowFit.FramePixels(size, titleBarHeight, scaling);
            var (x, y) = ImportWindowFit.Centered(area, frame.Width, frame.Height);
            Position = new PixelPoint(x, y);
        }
    }

    /// <summary>Once shown the real title bar is known: fits again with it when it differs from the estimate.</summary>
    private void FitToFrame()
    {
        if (FrameSize is { } frame && frame.Height - ClientSize.Height is var titleBar && titleBar > 0
            && Math.Abs(titleBar - ImportWindowFit.EstimatedTitleBarHeight) >= 1)
        {
            Fit(titleBar);
        }
    }
}

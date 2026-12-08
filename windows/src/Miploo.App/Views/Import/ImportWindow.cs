using Avalonia;
using Avalonia.Controls;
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

    public async Task<string?> Pick(TopLevel owner, string language)
    {
        ArgumentNullException.ThrowIfNull(owner);
        // No text of the app's names the type: the patterns themselves are the filter's name.
        var images = new FilePickerFileType(string.Join("; ", Patterns)) { Patterns = [.. Patterns] };
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = L10n.String(L10n.Key.ImportPanelMessage, language),
            AllowMultiple = false,
            FileTypeFilter = [images],
        }).ConfigureAwait(true);
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }
}

/// <summary>The import window (Swift <c>ImportWindowController.makeWindow</c> and <c>ImportWindowContent</c>): a normal
/// titled window, not resizable, fitted to the work area of the display under the pointer and centred in it; the
/// whole window takes a dropped file, and while a file is dragged over it the drop zone lights up (or, when the drop
/// zone is not on screen, the whole window does).</summary>
/// <remarks>Part 5 Task 3, first slice: the body is step 1's empty drop zone; the pet strip, action picker and steps
/// come with the models. Light and dark follow the system. Call everything on the UI thread.</remarks>
internal sealed class ImportWindow : Window, IImportWindowView
{
    private readonly IImageFilePicker _picker;
    private readonly Func<string> _language;
    private readonly Action<string> _warn;
    private readonly IPointer? _pointer;
    private readonly Panel _highlight;
    private readonly TextBlock _highlightLabel;
    private string? _shownLanguage;
    private bool _picking;
    private bool _targeted;

    /// <param name="picker">The file dialog.</param>
    /// <param name="language">The language texts are drawn in (<see cref="L10n.CurrentLanguage"/> in the app).</param>
    /// <param name="warn">Gets a line for a failure (the file dialog refused to open).</param>
    /// <param name="pointer">Chooses the display the window opens on; the primary display without it.</param>
    public ImportWindow(IImageFilePicker picker, Func<string> language, Action<string> warn, IPointer? pointer = null)
    {
        ArgumentNullException.ThrowIfNull(picker);
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(warn);
        _picker = picker;
        _language = language;
        _warn = warn;
        _pointer = pointer;
        CanResize = false;
        CanMaximize = false;
        ShowInTaskbar = true;
        ShowActivated = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SizeToContent = SizeToContent.Manual;

        DropZone = new DropZoneView(() => _ = ChooseFile());
        var body = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = new Border { Padding = new Thickness(24, 18, 24, 18), Child = DropZone },
        };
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
        Content = new Panel { Children = { body, _highlight } };

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => SetTargeted(false));
        AddHandler(DragDrop.DropEvent, OnDrop);
        ActualThemeVariantChanged += (_, _) => ApplyLook();
        Opened += (_, _) => FitToFrame();
        Closed += (_, _) => ClosedView?.Invoke();

        ShowTexts();
        ApplyLook();
        Fit(ImportWindowFit.EstimatedTitleBarHeight);
    }

    public event Action<string>? FileChosen;

    event Action? IImportWindowView.Closed
    {
        add => ClosedView += value;
        remove => ClosedView -= value;
    }

    private event Action? ClosedView;

    /// <summary>Step 1's drop zone.</summary>
    internal DropZoneView DropZone { get; }

    /// <summary>The window-wide drop highlight is on screen.</summary>
    internal bool ShowsWindowHighlight => _highlight.IsVisible;

    /// <summary>A file is being dragged over the window.</summary>
    internal bool IsDropTargeted => _targeted;

    /// <summary>Step 1's large drop zone is on screen (always, until the models say otherwise); while it is, it
    /// lights up itself instead of the whole window.</summary>
    internal bool ShowsDropZone => DropZone.IsVisible;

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

    public void ShowTexts()
    {
        var language = _language();
        if (language == _shownLanguage)
        {
            return;
        }
        _shownLanguage = language;
        Title = L10n.String(L10n.Key.ImportWindowTitle, language);
        DropZone.ShowTexts(language);
        _highlightLabel.Text = L10n.String(L10n.Key.ImportDropTitle, language);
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
                FileChosen?.Invoke(path);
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
        var accepts = e.DataTransfer.Contains(DataFormat.File);
        e.DragEffects = accepts ? DragDropEffects.Copy : DragDropEffects.None;
        SetTargeted(accepts);
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        SetTargeted(false);
        var path = DroppedPath(e.DataTransfer);
        e.DragEffects = path is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
        if (path is not null)
        {
            FileChosen?.Invoke(path);
        }
    }

    private void SetTargeted(bool targeted)
    {
        _targeted = targeted;
        DropZone.IsTargeted = targeted && ShowsDropZone;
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

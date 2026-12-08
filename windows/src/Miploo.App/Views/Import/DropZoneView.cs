using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>Step 1's large drop zone in its empty state (Swift <c>SheetSection.dropZone</c> and <c>emptyContent</c>):
/// the sheet glyph, "Drop a sprite sheet here", what to drop, and Choose File, on a faint wash inside a dashed
/// outline that turns to the accent while a file is dragged over the window.</summary>
internal sealed class DropZoneView : Panel
{
    private readonly Rectangle _outline;
    private readonly TextBlock _title;
    private readonly TextBlock _subtitle;
    private readonly Control _glyph;
    private readonly ProgressBar _spinner;
    private readonly TextBlock _warning;
    private State _state = State.Empty;
    private bool _targeted;

    public DropZoneView(Action chooseFile)
    {
        ArgumentNullException.ThrowIfNull(chooseFile);
        MinHeight = ImportStyle.DropZoneMinimumHeight;
        _outline = new Rectangle
        {
            RadiusX = ImportStyle.DropZoneCornerRadius,
            RadiusY = ImportStyle.DropZoneCornerRadius,
            IsHitTestVisible = false,
        };
        _title = new TextBlock
        {
            FontSize = 15,
            FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        _subtitle = new TextBlock
        {
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        ChooseButton = new Button { HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(16, 6) };
        ChooseButton.Click += (_, _) => chooseFile();
        _glyph = new SheetGlyph { HorizontalAlignment = HorizontalAlignment.Center };
        _spinner = new ProgressBar { IsIndeterminate = true, Width = 120, HorizontalAlignment = HorizontalAlignment.Center, IsVisible = false };
        _warning = Glyph.Of(Glyph.Warning, 26, default);
        _warning.HorizontalAlignment = HorizontalAlignment.Center;
        _warning.IsVisible = false;
        var content = new StackPanel
        {
            Spacing = 14,
            Margin = new Thickness(ImportStyle.DropZonePadding),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                _glyph,
                _spinner,
                _warning,
                new StackPanel { Spacing = 4, Children = { _title, _subtitle } },
                ChooseButton,
            },
        };
        Children.Add(_outline);
        Children.Add(content);
        ActualThemeVariantChanged += (_, _) => ApplyLook();
        ApplyLook();
    }

    internal Button ChooseButton { get; }

    internal TextBlock Title => _title;

    internal TextBlock Subtitle => _subtitle;

    /// <summary>A file is being dragged over the window.</summary>
    public bool IsTargeted
    {
        get => _targeted;
        set
        {
            if (_targeted != value)
            {
                _targeted = value;
                ApplyLook();
            }
        }
    }

    /// <summary>The outline's stroke, its thickness and fill as drawn now (tests).</summary>
    internal Rectangle Outline => _outline;

    /// <summary>What the drop zone shows (Swift <c>SheetSection.dropZone</c>).</summary>
    internal enum State
    {
        Empty,
        Processing,
        Failed,
    }

    internal State Shown => _state;

    internal ProgressBar Spinner => _spinner;

    /// <summary>Empty (title, what to drop, Choose File), working (a spinner and "Processing…") or failed (the warning,
    /// "Could not import", the reason, Choose File).</summary>
    public void Show(State state, string language, string? error = null)
    {
        _state = state;
        var empty = state == State.Empty;
        _glyph.IsVisible = empty;
        _spinner.IsVisible = state == State.Processing;
        _warning.IsVisible = state == State.Failed;
        ChooseButton.IsVisible = state != State.Processing;
        _title.IsVisible = state != State.Processing;
        switch (state)
        {
            case State.Processing:
                _subtitle.Text = L10n.String(L10n.Key.ImportProcessing, language);
                break;
            case State.Failed:
                _title.Text = L10n.String(L10n.Key.ImportFailedTitle, language);
                _subtitle.Text = error ?? "";
                break;
            default:
                _title.Text = L10n.String(L10n.Key.ImportDropTitle, language);
                _subtitle.Text = L10n.String(L10n.Key.ImportDropSubtitle, language);
                break;
        }
        _title.FontSize = state == State.Failed ? 14 : 15;
        _subtitle.MaxWidth = 460;
        ChooseButton.Content = L10n.String(L10n.Key.ImportChooseFile, language);
        Avalonia.Automation.AutomationProperties.SetName(this, L10n.String(L10n.Key.ImportDropAccessibility, language));
        ApplyLook();
    }

    public void ShowTexts(string language) => Show(_state, language, _state == State.Failed ? _subtitle.Text : null);

    private void ApplyLook()
    {
        var palette = ImportStyle.For(ActualThemeVariant);
        var line = _targeted ? ImportStyle.DropTargetLineWidth : ImportStyle.DropZoneLineWidth;
        _outline.Fill = new ImmutableSolidColorBrush(_targeted
            ? ImportStyle.WithOpacity(palette.Accent, ImportStyle.DropTargetWash)
            : ImportStyle.WithOpacity(palette.Secondary, 0.04));
        _outline.Stroke = new ImmutableSolidColorBrush(_targeted
            ? palette.Accent
            : ImportStyle.WithOpacity(palette.Secondary, 0.35));
        _outline.StrokeThickness = line;
        _outline.StrokeDashArray = ImportStyle.Dash(line);
        _subtitle.Foreground = new ImmutableSolidColorBrush(palette.Secondary);
        _warning.Foreground = new ImmutableSolidColorBrush(palette.Orange);
    }

    /// <summary>The empty state's picture (Swift <c>SheetGlyph</c>): four frame cells with a paw on a magenta
    /// swatch, tilted 3° to the left, the shape of the sheet the user is about to drop.</summary>
    private sealed class SheetGlyph : Control
    {
        private const double CellWidth = 22;
        private const double CellHeight = 28;
        private const double Gap = 5;
        private const double Inset = 8;
        private const double Paw = 12;

        public SheetGlyph()
        {
            IsHitTestVisible = false;
            Width = Inset * 2 + CellWidth * 4 + Gap * 3;
            Height = Inset * 2 + CellHeight;
            RenderTransform = new RotateTransform(-3);
            ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            var palette = ImportStyle.For(ActualThemeVariant);
            var swatch = new Rect(0, 0, Width, Height);
            context.DrawRectangle(new ImmutableSolidColorBrush(Color.FromArgb(0x1F, 0, 0, 0)), null,
                swatch.Translate(new Vector(0, 3)), 6, 6);
            context.DrawRectangle(new ImmutableSolidColorBrush(Color.FromArgb(191, 0xFF, 0x00, 0xFF)), null, swatch, 6, 6);
            var cellBrush = new ImmutableSolidColorBrush(Color.FromArgb(230, 0xFF, 0xFF, 0xFF));
            var pawBrush = new ImmutableSolidColorBrush(ImportStyle.WithOpacity(palette.Accent, 0.85));
            var side = Paw / 6;
            for (var index = 0; index < 4; index++)
            {
                var cell = new Rect(Inset + index * (CellWidth + Gap), Inset, CellWidth, CellHeight);
                context.DrawRectangle(cellBrush, null, cell, 3, 3);
                var left = cell.X + (CellWidth - Paw) / 2;
                var top = cell.Y + (CellHeight - Paw) / 2 + (index % 2 == 0 ? 2 : 0);
                foreach (var (x, y) in ImportStyle.PawCells)
                {
                    context.FillRectangle(pawBrush, new Rect(left + x * side, top + y * side, side, side));
                }
            }
        }
    }
}

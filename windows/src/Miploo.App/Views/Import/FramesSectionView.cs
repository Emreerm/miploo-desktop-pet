using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>Step 2 (Swift <c>FramesSection</c>): the count notice with a frame-count stepper when the count differs from
/// the action's, then every frame as a toggle.</summary>
internal sealed class FramesSectionView : StackPanel
{
    private readonly ImportModel _model;
    private object? _shown;

    public FramesSectionView(ImportModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 10;
    }

    /// <summary>The frame-count stepper (tests); on screen while the count differs.</summary>
    internal NumericUpDown? Stepper { get; private set; }

    internal FrameStripView? Strip { get; private set; }

    internal MismatchNotice? Notice { get; private set; }

    private static NumericUpDown MakeStepper(ImportModel model)
    {
        var stepper = new NumericUpDown
        {
            Minimum = ImportModel.FrameCountMinimum,
            Maximum = ImportModel.FrameCountMaximum,
            Increment = 1,
            FormatString = "0",
            Value = model.StepperCount,
            MinWidth = 96,
            VerticalAlignment = VerticalAlignment.Center,
        };
        stepper.ValueChanged += (_, e) =>
        {
            if (e.NewValue is { } value && (int)value != model.StepperCount)
            {
                model.StepperCount = (int)value;
            }
        };
        return stepper;
    }

    public void Update(string language, ImportPalette palette)
    {
        var model = _model;
        // Built again only when what it shows changes, so the stepper keeps its focus while it is used.
        var shown = (language, palette, model.HasMismatch, model.Frames, model.DetectedCount, model.SelectedAction,
            Excluded: string.Join(',', model.Excluded.Order()));
        if (Equals(shown, _shown))
        {
            if (Stepper is { } open)
            {
                open.IsEnabled = !model.IsProcessing;
            }
            return;
        }
        _shown = shown;
        Children.Clear();
        Notice = null;
        if (model.HasMismatch)
        {
            // One stepper for the section's life: re-splitting rebuilds the notice, and the stepper keeps its focus.
            var stepper = Stepper ??= MakeStepper(model);
            ImportBodyView.Detach(stepper);
            if ((int?)stepper.Value != model.StepperCount)
            {
                stepper.Value = model.StepperCount;
            }
            stepper.IsEnabled = !model.IsProcessing;
            AutomationProperties.SetName(stepper, L10n.String(L10n.Key.ImportFrameCount, language));
            var accessory = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { Ui.Text(L10n.String(L10n.Key.ImportFrameCount, language), 12, palette.Secondary), stepper },
            };
            Notice = new MismatchNotice(model.DetectedCount, model.SelectedAction.ExpectedFrameCount,
                L10n.String(L10n.Key.ImportMismatchHint, language), language, palette, accessory);
            Children.Add(Notice);
        }
        Strip = new FrameStripView(model.Frames, model.Excluded, model.Toggle, language, palette);
        Children.Add(Strip);
    }
}

/// <summary>The orange "found N, expected M" notice, with an optional control on the right (Swift
/// <c>MismatchNotice</c>).</summary>
internal sealed class MismatchNotice : Border
{
    public MismatchNotice(int found, int expected, string hint, string language, ImportPalette palette, Control? accessory)
    {
        Background = Ui.Brush(ImportStyle.WithOpacity(palette.Orange, 0.10));
        BorderBrush = Ui.Brush(ImportStyle.WithOpacity(palette.Orange, 0.35));
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(12, 9);
        Title = Ui.Text(L10n.Format(L10n.Key.ImportMismatch, language, found, expected), 12, weight: FontWeight.SemiBold, wrap: true);
        Hint = Ui.Text(hint, 11, palette.Secondary, wrap: true);
        var row = new DockPanel { LastChildFill = true };
        var icon = Glyph.Of(Glyph.Split, 15, palette.Orange);
        icon.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        if (accessory is not null)
        {
            accessory.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(accessory, Dock.Right);
            row.Children.Add(accessory);
        }
        row.Children.Add(new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { Title, Hint } });
        Child = row;
    }

    internal TextBlock Title { get; }

    internal TextBlock Hint { get; }
}

/// <summary>Every frame as a toggle in a scrolling panel, with the hint and the kept count under it (Swift
/// <c>FrameStrip</c>). Shared by the single-action step and the grid step.</summary>
internal sealed class FrameStripView : StackPanel
{
    public FrameStripView(IReadOnlyList<RgbaImage> frames, IReadOnlySet<int> excluded, Action<int> toggle, string language,
                          ImportPalette palette)
    {
        Spacing = 10;
        var tiles = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(10) };
        for (var index = 0; index < frames.Count; index++)
        {
            var at = index;
            tiles.Children.Add(new FrameTile(at, frames[at], excluded.Contains(at), () => toggle(at), language, palette));
        }
        var scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = tiles,
        };
        Children.Add(Ui.Panel(scroller, palette));
        Kept = Ui.Text(L10n.Format(L10n.Key.ImportKeptCount, language, frames.Count - excluded.Count, frames.Count), 11,
            palette.Secondary);
        Hint = Ui.Text(L10n.String(L10n.Key.ImportFramesHint, language), 11, palette.Secondary);
        Hint.TextTrimming = TextTrimming.CharacterEllipsis;
        var line = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(Kept, Dock.Right);
        Kept.Margin = new Thickness(8, 0, 0, 0);
        line.Children.Add(Kept);
        line.Children.Add(Hint);
        Children.Add(line);
        Tiles = tiles;
    }

    internal StackPanel Tiles { get; }

    internal TextBlock Kept { get; }

    internal TextBlock Hint { get; }
}

/// <summary>One frame: click to leave it out. Left-out frames dim and get a diagonal strike (Swift <c>FrameTile</c>).</summary>
internal sealed class FrameTile : Button
{
    public FrameTile(int index, RgbaImage image, bool isExcluded, Action toggle, string language, ImportPalette palette)
    {
        Index = index;
        IsExcluded = isExcluded;
        Padding = default;
        Background = Brushes.Transparent;
        BorderThickness = default;
        Classes.Add("plain");
        Click += (_, _) => toggle();
        var side = ImportStyle.FrameTile;
        var square = new Panel
        {
            Width = side,
            Height = side,
            Children =
            {
                new Checkerboard { Cell = 6 },
                new Border { Padding = new Thickness(4), Child = PixelImage.Of(image, isExcluded ? 0.28 : 1) },
            },
        };
        if (isExcluded)
        {
            square.Children.Add(new Line
            {
                StartPoint = new Point(10, side - 10),
                EndPoint = new Point(side - 10, 10),
                Stroke = Ui.Brush(palette.Accent),
                StrokeThickness = 2,
                StrokeLineCap = PenLineCap.Round,
                IsHitTestVisible = false,
            });
        }
        var framed = new Border
        {
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            BorderBrush = Ui.Brush(isExcluded ? palette.Hairline : ImportStyle.WithOpacity(palette.Accent, 0.55)),
            BorderThickness = new Thickness(isExcluded ? 1 : 1.5),
            Child = square,
        };
        Number = Ui.Text((index + 1).ToString(CultureInfo.InvariantCulture), 11, palette.Secondary);
        Number.HorizontalAlignment = HorizontalAlignment.Center;
        Number.Opacity = isExcluded ? 0.5 : 1;
        Number.TextDecorations = isExcluded ? TextDecorations.Strikethrough : null;
        Content = new StackPanel { Spacing = 5, Children = { framed, Number } };
        AutomationProperties.SetName(this, L10n.Format(L10n.Key.ImportFrameLabel, language, index + 1));
        AutomationProperties.SetItemStatus(this, L10n.String(isExcluded ? L10n.Key.ImportFrameExcluded : L10n.Key.ImportFrameKept, language));
    }

    public int Index { get; }

    public bool IsExcluded { get; }

    internal TextBlock Number { get; }
}

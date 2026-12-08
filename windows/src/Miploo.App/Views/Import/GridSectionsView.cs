using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>Grid step 2 (Swift <c>GridFramesSection</c>): the selected row's frames as toggles, with the equal-split
/// notice when the row was cut into equal cells, or why the row cannot be used.</summary>
internal sealed class GridFramesSectionView : StackPanel
{
    public GridFramesSectionView(ImportModel model, GridImportState grid, string language, ImportPalette palette)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(grid);
        Spacing = 10;
        var action = model.SelectedAction;
        if (grid.Sheet(action) is { } sheet)
        {
            if (sheet.UsedEqualSplit)
            {
                Notice = new MismatchNotice(sheet.DetectedCount, PetAction.GridFrameCount,
                    L10n.String(L10n.Key.ImportGridEqualSplitHint, language), language, palette, accessory: null);
                Children.Add(Notice);
            }
            Strip = new FrameStripView(grid.Frames(action), grid.Excluded(action), model.Toggle, language, palette);
            Children.Add(Strip);
        }
        else if (grid.SkipReason(action) is { Kind: GridSkipReasonKind.UnreadableRow } reason)
        {
            Failed = new RowFailedPanel(L10n.String(GridImportState.MessageKey(reason), language), grid.FailedRowImage(action),
                language, palette);
            Children.Add(Failed);
        }
    }

    internal MismatchNotice? Notice { get; }

    internal FrameStripView? Strip { get; }

    internal RowFailedPanel? Failed { get; }

    /// <summary>"Walk · Row 1 of 8", on the right of the grid frames step's title (Swift <c>GridRowCaption</c>); null
    /// when the action has no row.</summary>
    public static Control? Caption(PetAction action, GridImportState grid, string language, ImportPalette palette)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (grid.Position(action) is not { } position)
        {
            return null;
        }
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                Ui.Text(L10n.String(ImportText.TitleKey(action), language), 11, palette.Accent, FontWeight.Medium),
                Ui.Text(L10n.Format(L10n.Key.ImportGridRowPosition, language, position, grid.Rows.Count), 11,
                    palette.Secondary, FontWeight.Medium),
            },
        };
    }
}

/// <summary>A row that could not be cut into frames: its crop of the sheet, the reason, and that Save skips it (Swift
/// <c>RowFailedPanel</c>).</summary>
internal sealed class RowFailedPanel : Border
{
    public RowFailedPanel(string reason, RgbaImage? image, string language, ImportPalette palette)
    {
        Background = Ui.Brush(ImportStyle.WithOpacity(palette.Orange, 0.10));
        BorderBrush = Ui.Brush(ImportStyle.WithOpacity(palette.Orange, 0.35));
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(12);
        Title = Ui.Text(L10n.Format(L10n.Key.ImportGridRowFailed, language, reason), 12, weight: FontWeight.SemiBold, wrap: true);
        var hint = Ui.Text(L10n.String(L10n.Key.ImportGridRowSkippedHint, language), 11, palette.Secondary, wrap: true);
        var icon = Glyph.Of(Glyph.Warning, 15, palette.Orange);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 0, 12, 0);
        var top = new DockPanel { Children = { icon, new StackPanel { Spacing = 2, Children = { Title, hint } } } };
        DockPanel.SetDock(icon, Dock.Left);
        var column = new StackPanel { Spacing = 12, Children = { top } };
        if (image is not null)
        {
            Crop = PixelImage.Of(image);
            column.Children.Add(new Border
            {
                Height = 62,
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true,
                BorderBrush = Ui.Brush(palette.Hairline),
                BorderThickness = new Thickness(1),
                Child = new Panel
                {
                    Children = { new Checkerboard { Cell = 6 }, new Border { Padding = new Thickness(6), Child = Crop } },
                },
            });
        }
        Child = column;
        AutomationProperties.SetName(this, $"{Title.Text} {hint.Text}");
    }

    internal TextBlock Title { get; }

    internal PixelImage? Crop { get; }
}

/// <summary>Grid step 3 (Swift <c>GridReviewSection</c>): every action of the sheet as a small live tile in four columns,
/// so the whole pet can be checked before one Save. A tile selects its row; rows Save will skip say so.</summary>
internal sealed class GridReviewSectionView : StackPanel
{
    public GridReviewSectionView(ImportModel model, GridImportState grid, PreviewClock clock, Action<PetAction> select,
                                 string language, ImportPalette palette)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(grid);
        Spacing = 10;
        var tiles = new UniformGrid { Columns = 4, ColumnSpacing = 8, RowSpacing = 8 };
        foreach (var row in grid.Rows)
        {
            var action = row.Action;
            tiles.Children.Add(new ReviewTile(action, grid, model.SelectedAction == action, clock, () => select(action),
                language, palette));
        }
        Tiles = tiles;
        Children.Add(tiles);
        Children.Add(Ui.Text(L10n.String(L10n.Key.ImportGridReviewHint, language), 11, palette.Secondary, wrap: true));
    }

    internal UniformGrid Tiles { get; }
}

/// <summary>One row of a grid sheet: its kept frames looping, its name, and how many frames it keeps or that it will not
/// be saved.</summary>
internal sealed class ReviewTile : Button
{
    public const double SpriteSide = 48;

    public ReviewTile(PetAction action, GridImportState grid, bool isSelected, PreviewClock clock, Action select,
                      string language, ImportPalette palette)
    {
        Action = action;
        IsSelectedRow = isSelected;
        Padding = default;
        Background = Brushes.Transparent;
        BorderThickness = default;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Classes.Add("plain");
        Click += (_, _) => select();
        var reason = grid.SkipReason(action);
        Sprite = new LoopingSprite(clock, grid.KeptFrames(action), action.DefaultFps) { Margin = new Thickness(3) };
        var square = new Panel { Width = SpriteSide, Height = SpriteSide, Children = { new Checkerboard { Cell = 5 }, Sprite } };
        if (reason is { Kind: GridSkipReasonKind.UnreadableRow })
        {
            var warning = Glyph.Of(Glyph.Warning, 13, palette.Orange);
            warning.HorizontalAlignment = HorizontalAlignment.Center;
            square.Children.Add(warning);
        }
        var title = Ui.Text(L10n.String(ImportText.TitleKey(action), language), 12, weight: FontWeight.Medium);
        Status = reason is null
            ? Ui.Text(L10n.Format(L10n.Key.ImportGridKept, language, grid.KeptCount(action)), 11, palette.Secondary)
            : Ui.Text(L10n.String(L10n.Key.ImportGridWontSave, language), 11, palette.Orange);
        Status.TextTrimming = TextTrimming.CharacterEllipsis;
        var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { title, Status } };
        var row = new DockPanel { LastChildFill = true };
        var sprite = new Border { CornerRadius = new CornerRadius(5), ClipToBounds = true, Child = square, Margin = new Thickness(0, 0, 8, 0) };
        DockPanel.SetDock(sprite, Dock.Left);
        row.Children.Add(sprite);
        row.Children.Add(texts);
        Content = new Border
        {
            Padding = new Thickness(6),
            CornerRadius = new CornerRadius(8),
            Background = Ui.Brush(palette.Panel),
            BorderBrush = Ui.Brush(isSelected ? palette.Accent : palette.Hairline),
            BorderThickness = new Thickness(isSelected ? 1.5 : 1),
            Child = row,
        };
        Ui.Tip(this, reason is null ? null : L10n.String(GridImportState.MessageKey(reason), language));
        AutomationProperties.SetName(this, $"{title.Text}, {Status.Text}");
    }

    public PetAction Action { get; }

    public bool IsSelectedRow { get; }

    internal TextBlock Status { get; }

    internal LoopingSprite Sprite { get; }
}

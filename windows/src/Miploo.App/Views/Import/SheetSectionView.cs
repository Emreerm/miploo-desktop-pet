using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>Step 1 (Swift <c>SheetSection</c>). Empty, working and failed states share one large drop zone; a loaded
/// sheet collapses to a row: the sheet (up to 160 wide, 44 high), its name, what was found, and Choose Another. While
/// the row is shown, a drag over the window lights the whole window instead.</summary>
internal sealed class SheetSectionView : Panel
{
    private readonly Action _chooseFile;
    private Control? _row;

    public SheetSectionView(Action chooseFile)
    {
        _chooseFile = chooseFile;
        DropZone = new DropZoneView(chooseFile);
        Children.Add(DropZone);
    }

    public DropZoneView DropZone { get; }

    /// <summary>The loaded row (tests): null while the drop zone is shown.</summary>
    internal Control? LoadedRow => _row;

    internal TextBlock? LoadedName { get; private set; }

    internal TextBlock? LoadedFound { get; private set; }

    internal Button? ChooseAnother { get; private set; }

    public void Update(ImportModel model, string language, ImportPalette palette)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (_row is not null)
        {
            Children.Remove(_row);
            _row = null;
            LoadedName = null;
            LoadedFound = null;
            ChooseAnother = null;
        }
        if (model.SourceImage is { } image && !model.IsProcessing)
        {
            DropZone.IsVisible = false;
            _row = LoadedRowFor(model, image, language, palette);
            Children.Add(_row);
            return;
        }
        DropZone.IsVisible = true;
        if (model.IsProcessing)
        {
            DropZone.Show(DropZoneView.State.Processing, language);
        }
        else if (model.ErrorMessage is { } message)
        {
            DropZone.Show(DropZoneView.State.Failed, language, message.String(language));
        }
        else
        {
            DropZone.Show(DropZoneView.State.Empty, language);
        }
    }

    private Border LoadedRowFor(ImportModel model, RgbaImage image, string language, ImportPalette palette)
    {
        var aspect = image.Width / (double)Math.Max(image.Height, 1);
        var sheet = new Border
        {
            Width = Math.Min(160, 44 * aspect),
            Height = 44,
            CornerRadius = new CornerRadius(4),
            ClipToBounds = true,
            Child = PixelImage.Of(image),
        };
        LoadedName = Ui.Text(model.SourceName?.String(language) ?? "", 12, weight: FontWeight.Medium);
        LoadedName.TextTrimming = TextTrimming.PrefixCharacterEllipsis;
        LoadedFound = Ui.Text(model.Grid is { } grid
            ? L10n.Format(L10n.Key.ImportGridFoundRows, language, grid.Rows.Count)
            : L10n.Format(L10n.Key.ImportFoundFrames, language, model.DetectedCount), 11, palette.Secondary);
        ChooseAnother = new Button { Content = L10n.String(L10n.Key.ImportChooseAnother, language), VerticalAlignment = VerticalAlignment.Center };
        ChooseAnother.Click += (_, _) => _chooseFile();
        var row = new DockPanel { LastChildFill = true };
        sheet.Margin = new Thickness(0, 0, 14, 0);
        ChooseAnother.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(sheet, Dock.Left);
        DockPanel.SetDock(ChooseAnother, Dock.Right);
        row.Children.Add(sheet);
        row.Children.Add(ChooseAnother);
        row.Children.Add(new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { LoadedName, LoadedFound } });
        return Ui.Panel(row, palette, new Thickness(10));
    }
}

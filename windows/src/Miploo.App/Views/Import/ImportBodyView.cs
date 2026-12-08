using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>Everything below the pet strip, for the selected pet (Swift <c>ImportView</c>): the one-image band while a
/// single-action sheet is on screen, the action picker, the three numbered steps (scrolling when the window is
/// shorter than its ideal height), and the footer. A grid sheet swaps steps 2 and 3 for the selected row's frames and
/// a review of every row.</summary>
/// <remarks>The steps are laid out again only when their shape changes (frames or not, a grid or not, the language);
/// otherwise every section updates in place, so a control being used (the scale slider, the frame stepper) is never
/// taken out of the window under the pointer.</remarks>
internal sealed class ImportBodyView : DockPanel
{
    private readonly IImportWindowActions _actions;
    private readonly ImportModel _model;
    private readonly StackPanel _top = new();
    private readonly ActionPickerView _picker;
    private readonly StackPanel _steps = new() { Margin = new Thickness(24, 18, 24, 18) };
    private readonly ScrollViewer _scroller;
    private object? _shape;

    public ImportBodyView(IImportWindowActions actions, ImportModel model)
    {
        _actions = actions;
        _model = model;
        LastChildFill = true;
        _picker = new ActionPickerView(actions);
        Sheet = new SheetSectionView(actions.ChooseFile);
        _scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _steps,
        };
        SetDock(_top, Dock.Top);
        Children.Add(_top);
        Children.Add(_scroller);
    }

    public ImportModel Model => _model;

    public SheetSectionView Sheet { get; }

    internal ActionPickerView Picker => _picker;

    internal OneImageBannerView? Banner { get; private set; }

    /// <summary>The steps as laid out now (tests).</summary>
    internal IEnumerable<StepSection> Steps => _steps.Children.OfType<StepSection>();

    /// <summary>A single-action sheet is on screen, so the one-image path is offered above it.</summary>
    internal static bool OffersOneImage(ImportModel model) => model.Grid is null && model.SourceImage is not null && !model.IsProcessing;

    /// <summary>Frames to show in steps 2 and 3.</summary>
    internal static bool HasFrames(ImportModel model) => model.Frames.Count > 0 && !model.IsProcessing;

    public void Update(string language, ImportPalette palette)
    {
        var model = _model;
        var offers = OffersOneImage(model);
        var grid = model.IsProcessing ? null : model.Grid;
        var shape = (language, palette, offers, HasFrames(model), grid is not null, grid is null ? (PetAction?)null : model.SelectedAction);
        if (!shape.Equals(_shape))
        {
            _shape = shape;
            Layout(language, palette, offers, grid);
        }
        _picker.Update(model, language, palette);
        Sheet.Update(model, language, palette);
    }

    private void Layout(string language, ImportPalette palette, bool offers, GridImportState? grid)
    {
        _top.Children.Clear();
        Banner = null;
        if (offers)
        {
            Banner = new OneImageBannerView(_actions.ChooseFile, language, palette);
            _top.Children.Add(Banner);
            _top.Children.Add(Ui.Divider(palette));
        }
        // Tighter under the one-image band, so the steps keep their room.
        _picker.Margin = new Thickness(24, offers ? 10 : 14);
        _top.Children.Add(_picker);
        _top.Children.Add(Ui.Divider(palette));

        Detach(Sheet);
        _steps.Children.Clear();
        _steps.Children.Add(new StepSection(1, L10n.String(L10n.Key.ImportStepSheet, language), palette, Sheet));
        var hasFrames = HasFrames(_model);
        if (grid is null)
        {
            _steps.Children.Add(new StepSection(2, L10n.String(L10n.Key.ImportStepFrames, language), palette, null, hasFrames));
            _steps.Children.Add(new StepSection(3, L10n.String(L10n.Key.ImportStepSize, language), palette, null, hasFrames, isLast: true));
        }
        else
        {
            _steps.Children.Add(new StepSection(2, L10n.String(L10n.Key.ImportStepFrames, language), palette, null));
            _steps.Children.Add(new StepSection(3, L10n.String(L10n.Key.ImportStepReview, language), palette, null, isLast: true));
        }
    }

    /// <summary>Takes a section that lives across layouts out of its previous step.</summary>
    internal static void Detach(Control control)
    {
        if (control.Parent is Panel panel)
        {
            panel.Children.Remove(control);
        }
    }
}

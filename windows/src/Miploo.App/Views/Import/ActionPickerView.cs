using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>Every action as a chip, in the sheet's row order (Swift <c>ActionPicker</c>). For a single-row sheet a dot
/// marks the actions already saved; for a grid sheet the chips pick the row shown, and an orange dot and outline mark
/// the rows Save will skip. The chips wrap to a second line rather than truncate when a language needs more room.</summary>
internal sealed class ActionPickerView : WrapPanel
{
    private readonly IImportWindowActions _actions;

    public ActionPickerView(IImportWindowActions actions)
    {
        _actions = actions;
        Orientation = Orientation.Horizontal;
        ItemSpacing = 5;
        LineSpacing = 6;
    }

    /// <summary>What a chip's dot says.</summary>
    internal enum Marker
    {
        None,
        Imported,
        Skipped,
    }

    /// <summary>The chips (tests), in <c>PetAction.GridOrder</c>.</summary>
    internal IEnumerable<Button> Chips => Children.OfType<Button>();

    internal static Marker MarkerFor(ImportModel model, PetAction action)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.Grid is { } grid)
        {
            return grid.SkipReason(action) is null ? Marker.None : Marker.Skipped;
        }
        return model.ImportedActions.Contains(action) ? Marker.Imported : Marker.None;
    }

    public void Update(ImportModel model, string language, ImportPalette palette)
    {
        Children.Clear();
        var label = Ui.Text(L10n.String(L10n.Key.ImportActionLabel, language), 12, palette.Secondary, FontWeight.Medium);
        label.Margin = new Thickness(0, 0, 4, 0);
        label.Height = 24;
        label.Padding = new Thickness(0, 4, 0, 0);
        Children.Add(label);
        foreach (var action in PetAction.GridOrder)
        {
            Children.Add(Chip(model, action, language, palette));
        }
    }

    private Button Chip(ImportModel model, PetAction action, string language, ImportPalette palette)
    {
        var selected = model.SelectedAction == action;
        var marker = MarkerFor(model, action);
        var title = L10n.String(ImportText.TitleKey(action), language);
        var text = Ui.Text(title, 12, selected ? Colors.White : null, selected ? FontWeight.SemiBold : FontWeight.Normal);
        var dot = new Border
        {
            Width = 5,
            Height = 5,
            CornerRadius = new CornerRadius(2.5),
            Background = Ui.Brush(selected ? Colors.White : marker == Marker.Skipped ? palette.Orange : palette.Accent),
            Opacity = marker == Marker.None ? 0 : 1,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var body = new Border
        {
            CornerRadius = new CornerRadius(100),
            Padding = new Thickness(10, 5, 7, 5),
            Background = Ui.Brush(selected ? palette.Accent : ImportStyle.WithOpacity(palette.Secondary, 0.10)),
            BorderBrush = Ui.Brush(ImportStyle.WithOpacity(palette.Orange, marker == Marker.Skipped && !selected ? 0.6 : 0)),
            BorderThickness = new Thickness(1),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { text, dot } },
        };
        var button = Ui.Plain(body, () => _actions.SelectAction(action));
        button.Tag = action;
        var value = marker switch
        {
            Marker.Imported => L10n.String(L10n.Key.ImportActionImported, language),
            Marker.Skipped => L10n.String(L10n.Key.ImportGridWontSave, language),
            _ => null,
        };
        Ui.Name(button, value is null ? title : $"{title}, {value}");
        return button;
    }
}

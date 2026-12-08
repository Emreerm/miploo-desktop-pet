using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>The import window's footer (Swift <c>ImportView.footer</c>): on the left the window's notices (the library
/// cannot be read; a change made under the window) and the model's status lines; on the right which pet Save writes
/// to, when there are several, and Save itself, the window's default button. Save is off while nothing can be saved or
/// the library cannot be read.</summary>
internal sealed class FooterView : Border
{
    private readonly IImportWindowActions _actions;
    private readonly StackPanel _lines = new() { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _target = new() { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };

    public FooterView(IImportWindowActions actions)
    {
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        Padding = new Thickness(24, 14);
        BorderThickness = new Thickness(0, 1, 0, 0);
        SaveButton = new Button
        {
            IsDefault = true,
            Padding = new Thickness(18, 7),
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Ui.Brush(Colors.White),
        };
        SaveButton.Click += (_, _) => _actions.Save();
        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(SaveButton, Dock.Right);
        DockPanel.SetDock(_target, Dock.Right);
        _target.Margin = new Thickness(12, 0);
        _target.MaxWidth = 360;
        row.Children.Add(SaveButton);
        row.Children.Add(_target);
        row.Children.Add(_lines);
        Child = row;
    }

    public Button SaveButton { get; }

    /// <summary>Every line shown on the left, in order, with its symbol (tests).</summary>
    internal IReadOnlyList<(string Text, ImportStatusSymbol Symbol)> Lines { get; private set; } = [];

    /// <summary>The pet Save writes to, while there are several (tests).</summary>
    internal string? TargetName { get; private set; }

    /// <summary>The window's own lines, before the model's: why the library is paused, then the notice.</summary>
    internal static IReadOnlyList<(string Text, ImportStatusSymbol Symbol)> WindowLines(PetLibraryModel pets, string language)
    {
        ArgumentNullException.ThrowIfNull(pets);
        var lines = new List<(string, ImportStatusSymbol)>();
        if (ImportWindow.LibraryNotice(pets, language) is { } paused)
        {
            lines.Add((paused, ImportStatusSymbol.Warning));
        }
        if (pets.Notice is { } notice)
        {
            lines.Add((notice.String(language), ImportStatusSymbol.Info));
        }
        return lines;
    }

    public void Update(PetLibraryModel pets, ImportModel model, string language, ImportPalette palette)
    {
        ArgumentNullException.ThrowIfNull(pets);
        ArgumentNullException.ThrowIfNull(model);
        Background = Ui.Brush(palette.Bar);
        BorderBrush = Ui.Brush(palette.Hairline);

        var lines = WindowLines(pets, language).ToList();
        var windowCount = lines.Count;
        lines.AddRange(model.StatusLines(_actions.HiddenPetName, language).Select(line => (line.Text, line.Symbol)));
        Lines = lines;
        _lines.Children.Clear();
        for (var index = 0; index < lines.Count; index++)
        {
            var (text, symbol) = lines[index];
            // The window's notices are orange whatever their symbol (Swift `windowNotices`).
            var icon = Glyph.Of(symbol, palette);
            if (index < windowCount)
            {
                icon.Foreground = Ui.Brush(palette.Orange);
            }
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, 2, 6, 0);
            var label = Ui.Text(text, 12, palette.Secondary, wrap: true);
            var line = new DockPanel { Children = { icon, label } };
            DockPanel.SetDock(icon, Dock.Left);
            _lines.Children.Add(line);
        }

        TargetName = pets.Pets.Count > 1 ? pets.SelectedPet?.Name : null;
        _target.Children.Clear();
        _target.IsVisible = TargetName is not null;
        if (TargetName is { } name)
        {
            var title = Ui.Text(L10n.String(L10n.Key.ImportSaveTarget, language), 12, palette.Secondary);
            var named = Ui.Text(name, 12, weight: FontWeight.SemiBold);
            named.TextTrimming = TextTrimming.CharacterEllipsis;
            _target.Children.Add(new PawGlyph(11, palette.Accent));
            _target.Children.Add(title);
            _target.Children.Add(named);
        }

        SaveButton.Content = L10n.String(L10n.Key.ImportSave, language);
        SaveButton.IsEnabled = model.CanSave && pets.IsLibraryReadable;
        SaveButton.Background = Ui.Brush(SaveButton.IsEnabled ? palette.Accent : ImportStyle.WithOpacity(palette.Accent, 0.45));
        AutomationProperties.SetHelpText(SaveButton,
            TargetName is null ? null : $"{L10n.String(L10n.Key.ImportSaveTarget, language)} {TargetName}");
    }
}

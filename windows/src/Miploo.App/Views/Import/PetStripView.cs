using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>The pets along the top of the import window (Swift <c>PetStrip</c>): one chip per pet (first walk frame and
/// name), the selected one tinted and outlined in the accent. New Pet, Rename and Delete stay fixed at the trailing end;
/// Rename and Delete act on the selected pet. The chips scroll sideways (fading out at the edges) when they do not
/// fit, so names never shrink. While a name is open its chip is a text field, and the trailing end shows why the name
/// cannot be used and a cancel button.</summary>
internal sealed class PetStripView : DockPanel
{
    private const double FieldWidth = 168;
    private const double Fade = 20;

    private readonly IImportWindowActions _actions;
    private readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(24, 0, 20, 0) };
    private readonly ScrollViewer _scroller;
    private readonly StackPanel _trailing = new() { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(0, 0, 24, 0) };
    private readonly Panel _addHost = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Control _divider;
    private TextBox? _field;
    private ChipsShown? _shown;
    private string? _fieldPetId;
    private string? _revealed;

    public PetStripView(IImportWindowActions actions)
    {
        _actions = actions;
        Height = ImportStyle.PetStripHeight;
        LastChildFill = true;
        _scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _chips,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _chips.VerticalAlignment = VerticalAlignment.Center;
        _scroller.SizeChanged += (_, _) => UpdateFade();
        _scroller.ScrollChanged += (_, _) => UpdateFade();
        _divider = new Border { Width = 1, Height = 20, Margin = new Thickness(8, 0), VerticalAlignment = VerticalAlignment.Center };
        _trailing.VerticalAlignment = VerticalAlignment.Center;
        SetDock(_trailing, Dock.Right);
        SetDock(_divider, Dock.Right);
        SetDock(_addHost, Dock.Right);
        Children.Add(_trailing);
        Children.Add(_divider);
        Children.Add(_addHost);
        Children.Add(_scroller);
    }

    /// <summary>The open name field (tests).</summary>
    internal TextBox? NameField => _field;

    /// <summary>The chips (tests): one button per pet, in the library's order.</summary>
    internal IEnumerable<Button> Chips => _chips.Children.OfType<Button>();

    internal Button? AddButton => _addHost.Children.OfType<Button>().FirstOrDefault();

    internal IEnumerable<Button> TrailingButtons => _trailing.Children.OfType<Button>();

    internal TextBlock? ProblemText { get; private set; }

    public void Update(PetLibraryModel pets, string language, ImportPalette palette)
    {
        ArgumentNullException.ThrowIfNull(pets);
        IsEnabled = pets.IsLibraryReadable;
        Opacity = pets.IsLibraryReadable ? 1 : 0.55;
        ((Border)_divider).Background = Ui.Brush(palette.Hairline);
        Ui.Name(_scroller, L10n.String(L10n.Key.MenuPets, language));

        // The chips are built again only when what they show changes: typing in the name field changes the draft
        // alone, and rebuilding would take the field out of the window (and its focus with it).
        var shown = new ChipsShown(language, palette, pets.SelectedId, pets.RenamingId,
            [.. pets.Pets.Select(pet => (pet.Id, pet.Name, pet.Hidden, (object?)pets.Thumbnails.GetValueOrDefault(pet.Id)))]);
        if (!shown.Equals(_shown))
        {
            _shown = shown;
            if (pets.RenamingId != _fieldPetId)
            {
                _field = null;
                _fieldPetId = null;
            }
            _chips.Children.Clear();
            foreach (var pet in pets.Pets)
            {
                _chips.Children.Add(pets.RenamingId == pet.Id ? RenameChip(pets, pet, palette, language) : Chip(pets, pet, palette, language));
            }
        }
        if (_field is { } open && pets.Rename?.Draft is { } draft && open.Text != draft)
        {
            open.Text = draft;
            open.CaretIndex = draft.Length;
        }

        _addHost.Children.Clear();
        _addHost.Children.Add(AddButtonFor(pets, palette, language));
        UpdateTrailing(pets, palette, language);
        Reveal(pets.RenamingId ?? pets.SelectedId);
    }

    private Button Chip(PetLibraryModel pets, PetRecord pet, ImportPalette palette, string language)
    {
        var selected = pet.Id == pets.SelectedId;
        var thumbnail = pets.Thumbnails.GetValueOrDefault(pet.Id);
        var name = Ui.Text(pet.Name, 12, weight: selected ? FontWeight.SemiBold : FontWeight.Normal);
        name.Opacity = selected ? 1 : 0.85;
        var button = Ui.Plain(ChipBody(pet, selected, thumbnail, name, palette), () => _actions.Select(pet.Id));
        button.Tag = pet.Id;
        Ui.Tip(button, pet.Hidden ? L10n.String(L10n.Key.PetHiddenHelp, language)
            : thumbnail is null ? L10n.String(L10n.Key.PetNoWalkHelp, language) : pet.Name);
        Ui.Name(button, pet.Hidden ? $"{pet.Name}, {L10n.String(L10n.Key.PetHidden, language)}" : pet.Name);
        return button;
    }

    private Border RenameChip(PetLibraryModel pets, PetRecord pet, ImportPalette palette, string language)
    {
        if (_field is null || _fieldPetId != pet.Id)
        {
            _fieldPetId = pet.Id;
            var field = new TextBox
            {
                Width = FieldWidth,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                MinHeight = 24,
                Padding = new Thickness(4, 2),
            };
            var id = pet.Id;
            field.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    // TextChanged arrives later than the key; the rule judges what the field holds now.
                    _actions.UpdateDraft(field.Text ?? "");
                    _actions.EndRename(RenameSession.Request.Submit);
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    _actions.EndRename(RenameSession.Request.Cancel);
                }
            };
            field.TextChanged += (_, _) =>
            {
                if (_fieldPetId == id && field.Text is { } text)
                {
                    _actions.UpdateDraft(text);
                }
            };
            // The field that lost focus ends its own rename, never whichever is open now.
            field.LostFocus += (_, _) =>
            {
                if (_fieldPetId == id && ReferenceEquals(_field, field))
                {
                    _actions.UpdateDraft(field.Text ?? "");
                    _actions.EndRename(RenameSession.Request.FocusLoss);
                }
            };
            _field = field;
            Dispatcher.UIThread.Post(() => field.Focus(), DispatcherPriority.Input);
        }
        var draft = pets.Rename?.Draft ?? "";
        if (_field.Text != draft)
        {
            _field.Text = draft;
            _field.CaretIndex = draft.Length;
        }
        _field.PlaceholderText = L10n.String(L10n.Key.PetNameField, language);
        Ui.Name(_field, L10n.String(L10n.Key.PetNameField, language));
        (_field.Parent as Panel)?.Children.Remove(_field);
        var body = ChipBody(pet, true, pets.Thumbnails.GetValueOrDefault(pet.Id), _field, palette);
        return body;
    }

    private static Border ChipBody(PetRecord pet, bool selected, RgbaImage? thumbnail, Control name, ImportPalette palette)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Thumbnail(thumbnail, pet.Hidden, palette));
        row.Children.Add(name);
        if (pet.Hidden)
        {
            row.Children.Add(Glyph.Of(Glyph.Hidden, 10, palette.Secondary));
        }
        return new Border
        {
            Height = ImportStyle.PetChipHeight,
            Padding = new Thickness(4, 0, 10, 0),
            CornerRadius = new CornerRadius(8),
            Background = Ui.Brush(selected ? ImportStyle.WithOpacity(palette.Accent, 0.14) : ImportStyle.WithOpacity(palette.Secondary, 0.08)),
            BorderBrush = Ui.Brush(selected ? palette.Accent : Colors.Transparent),
            BorderThickness = new Thickness(1.5),
            Child = row,
        };
    }

    /// <summary>A pet's first walk frame on the checkerboard, or a paw placeholder before walk is saved.</summary>
    private static Control Thumbnail(RgbaImage? image, bool dimmed, ImportPalette palette)
    {
        var side = ImportStyle.PetThumbnailSize;
        if (image is not null)
        {
            var sprite = Ui.Sprite(image, side, 4, 2, dimmed ? 0.4 : 1);
            sprite.CornerRadius = new CornerRadius(5);
            return sprite;
        }
        return new Panel
        {
            Width = side,
            Height = side,
            Children =
            {
                new Avalonia.Controls.Shapes.Rectangle
                {
                    RadiusX = 5,
                    RadiusY = 5,
                    Stroke = Ui.Brush(ImportStyle.WithOpacity(palette.Secondary, 0.45)),
                    StrokeThickness = 1,
                    StrokeDashArray = [3, 2],
                },
                new PawGlyph(11, palette.Secondary) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            },
        };
    }

    private Button AddButtonFor(PetLibraryModel pets, ImportPalette palette, string language)
    {
        var color = pets.CanAdd ? palette.Accent : palette.Secondary;
        var label = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Glyph.Of(Glyph.Add, 11, color), Ui.Text(L10n.String(L10n.Key.PetNew, language), 12, color, FontWeight.Medium) },
        };
        var body = new Panel
        {
            Height = ImportStyle.PetChipHeight,
            Children =
            {
                new Avalonia.Controls.Shapes.Rectangle
                {
                    RadiusX = 8,
                    RadiusY = 8,
                    Stroke = Ui.Brush(ImportStyle.WithOpacity(color, pets.CanAdd ? 0.55 : 0.45)),
                    StrokeThickness = 1,
                    StrokeDashArray = ImportStyle.Dash(1),
                },
                new Border { Padding = new Thickness(10, 0), Child = label },
            },
        };
        var button = Ui.Plain(body, _actions.Add);
        button.IsEnabled = pets.CanAdd;
        var limit = L10n.Format(L10n.Key.PetNewLimit, language, PetLibrary.MaximumPets);
        Ui.Tip(button, pets.CanAdd ? L10n.String(L10n.Key.PetNew, language) : limit);
        ToolTip.SetShowOnDisabled(button, true);
        Ui.Name(button, L10n.String(L10n.Key.PetNew, language));
        return button;
    }

    /// <summary>While a name is open: its problem, if any, and a cancel button. Otherwise Rename and Delete.</summary>
    private void UpdateTrailing(PetLibraryModel pets, ImportPalette palette, string language)
    {
        _trailing.Children.Clear();
        ProblemText = null;
        if (pets.RenamingId is not null)
        {
            _trailing.Spacing = 6;
            if (pets.RenameProblem is { } problem)
            {
                ProblemText = Ui.Text(problem.Message(language), 11, palette.Orange, wrap: true);
                ProblemText.MaxWidth = 200;
                ProblemText.TextAlignment = TextAlignment.Right;
                _trailing.Children.Add(Glyph.Of(Glyph.Attention, 11, palette.Orange));
                _trailing.Children.Add(ProblemText);
            }
            _trailing.Children.Add(IconButton(Glyph.Cancel, L10n.Key.PetRenameCancel, language,
                () => _actions.EndRename(RenameSession.Request.Cancel)));
            return;
        }
        _trailing.Spacing = 2;
        var selected = pets.SelectedId;
        var rename = IconButton(Glyph.Edit, L10n.Key.PetRename, language, _actions.BeginRename);
        var delete = IconButton(Glyph.Delete, L10n.Key.PetDelete, language, () =>
        {
            if (selected is not null)
            {
                _actions.Delete(selected);
            }
        });
        rename.IsEnabled = selected is not null;
        delete.IsEnabled = selected is not null;
        _trailing.Children.Add(rename);
        _trailing.Children.Add(delete);
    }

    private static Button IconButton(string glyph, L10n.Key key, string language, Action click)
    {
        var icon = Glyph.Of(glyph, 13, default);
        icon.ClearValue(TextBlock.ForegroundProperty);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var button = new Button
        {
            Content = icon,
            Width = 26,
            Height = 26,
            Padding = default,
            Background = Brushes.Transparent,
            BorderThickness = default,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        button.Click += (_, _) => click();
        Ui.Tip(button, L10n.String(key, language));
        Ui.Name(button, L10n.String(key, language));
        return button;
    }

    /// <summary>Scrolls the selected chip (or the open name) into view once laid out.</summary>
    private void Reveal(string? id)
    {
        if (id is null || id == _revealed)
        {
            return;
        }
        _revealed = id;
        Dispatcher.UIThread.Post(() =>
        {
            var chip = _chips.Children.FirstOrDefault(child => (child as Button)?.Tag as string == id
                || ReferenceEquals((child as Border)?.Child is StackPanel row ? row.Children.ElementAtOrDefault(1) : null, _field));
            chip?.BringIntoView();
        }, DispatcherPriority.Background);
    }

    /// <summary>What the chips were last built from.</summary>
    private sealed record ChipsShown(string Language, ImportPalette Palette, string? SelectedId, string? RenamingId,
                                     IReadOnlyList<(string Id, string Name, bool Hidden, object? Thumbnail)> Pets)
    {
        public bool Equals(ChipsShown? other) =>
            other is not null && Language == other.Language && ReferenceEquals(Palette, other.Palette)
            && SelectedId == other.SelectedId && RenamingId == other.RenamingId
            && Pets.Count == other.Pets.Count
            && Pets.Zip(other.Pets).All(pair => pair.First.Id == pair.Second.Id && pair.First.Name == pair.Second.Name
                && pair.First.Hidden == pair.Second.Hidden && ReferenceEquals(pair.First.Thumbnail, pair.Second.Thumbnail));

        public override int GetHashCode() => HashCode.Combine(Language, SelectedId, RenamingId, Pets.Count);
    }

    /// <summary>Chips running past either edge fade out, a hint that the row scrolls; at rest the fades fall on the
    /// row's padding, so nothing visible is dimmed.</summary>
    private void UpdateFade()
    {
        var width = _scroller.Bounds.Width;
        if (width <= Fade * 2)
        {
            _scroller.OpacityMask = null;
            return;
        }
        var edge = Fade / width;
        _scroller.OpacityMask = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Colors.Transparent, 0),
                new GradientStop(Colors.Black, edge),
                new GradientStop(Colors.Black, 1 - edge),
                new GradientStop(Colors.Transparent, 1),
            },
        };
    }
}

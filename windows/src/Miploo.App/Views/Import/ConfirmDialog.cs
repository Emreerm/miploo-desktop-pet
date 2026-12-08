using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>The import window's two questions (Swift <c>ImportConfirmations</c>), shown as a small modal window over
/// it. Cancel is the default button (Enter) and answers Escape in every language; the button that goes ahead
/// (Discard, Move to Recycle Bin) has no key and is drawn as destructive. Closing the dialog is Cancel.</summary>
internal sealed class ConfirmDialog : Window
{
    private bool _answered;

    public ConfirmDialog(ImportQuestion question, string language, ImportPalette palette, Action<bool> answer)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(answer);
        var (title, detail, proceed) = Texts(question, language);
        Title = title;
        CanResize = false;
        CanMaximize = false;
        CanMinimize = false;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        MaxWidth = 460;

        CancelButton = new Button
        {
            Content = L10n.String(L10n.Key.DiscardCancel, language),
            IsDefault = true,
            IsCancel = true,
            MinWidth = 96,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        ProceedButton = new Button
        {
            Content = L10n.String(proceed, language),
            MinWidth = 96,
            Foreground = Ui.Brush(Colors.White),
            Background = Ui.Brush(Color.FromRgb(0xC4, 0x2B, 0x1C)),
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        CancelButton.Click += (_, _) => Answer(false, answer);
        ProceedButton.Click += (_, _) => Answer(true, answer);
        // Escape presses the Cancel button (IsCancel), in every language.
        Closed += (_, _) => Answer(false, answer);

        MessageText = Ui.Text(title, 14, weight: FontWeight.SemiBold, wrap: true);
        DetailText = Ui.Text(detail, 12, palette.Secondary, wrap: true);
        var icon = Glyph.Of(Glyph.Warning, 28, palette.Orange);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 0, 14, 0);
        var texts = new StackPanel { Spacing = 6, Children = { MessageText, DetailText } };
        var top = new DockPanel { Children = { icon, texts } };
        DockPanel.SetDock(icon, Dock.Left);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0),
            Children = { ProceedButton, CancelButton },
        };
        Content = new StackPanel { Margin = new Thickness(20), Children = { top, buttons } };
        Opened += (_, _) => CancelButton.Focus();
    }

    public Button CancelButton { get; }

    public Button ProceedButton { get; }

    internal TextBlock MessageText { get; }

    internal TextBlock DetailText { get; }

    /// <summary>The title, detail and go-ahead button of a question.</summary>
    internal static (string Title, string Detail, L10n.Key Proceed) Texts(ImportQuestion question, string language) =>
        question switch
        {
            ImportQuestion.Delete delete => (L10n.Format(L10n.Key.PetDeleteTitle, language, delete.PetName),
                L10n.String(L10n.Key.PetDeleteDetail, language), L10n.Key.PetDeleteConfirm),
            ImportQuestion.Discard discard => (L10n.String(L10n.Key.DiscardTitle, language),
                L10n.Format(DetailKey(discard.Loss), language, discard.PetName), L10n.Key.DiscardConfirm),
            _ => throw new ArgumentOutOfRangeException(nameof(question)),
        };

    private static L10n.Key DetailKey(UnsavedChanges.LossKind loss) => loss switch
    {
        UnsavedChanges.LossKind.Image => L10n.Key.DiscardImageDetail,
        UnsavedChanges.LossKind.Scale => L10n.Key.DiscardScaleDetail,
        _ => L10n.Key.DiscardMarksDetail,
    };

    /// <summary>Answers once, then closes.</summary>
    private void Answer(bool proceed, Action<bool> answer)
    {
        if (_answered)
        {
            return;
        }
        _answered = true;
        answer(proceed);
        Close();
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>A band above the action picker, shown while a single-action sheet is on screen (Swift
/// <c>OneImageBanner</c>): every action can come from one image instead. The button opens the same file dialog; an
/// eight-row image goes to the grid review.</summary>
internal sealed class OneImageBannerView : Border
{
    public OneImageBannerView(Action chooseFile, string language, ImportPalette palette)
    {
        ArgumentNullException.ThrowIfNull(chooseFile);
        Background = Ui.Brush(ImportStyle.WithOpacity(palette.Accent, 0.06));
        Padding = new Thickness(24, 7);
        Button = new Button { Content = L10n.String(L10n.Key.ImportOneImageButton, language), VerticalAlignment = VerticalAlignment.Center };
        Button.Click += (_, _) => chooseFile();
        var detail = Ui.Text(L10n.String(L10n.Key.ImportOneImageDetail, language), 11, palette.Secondary);
        detail.TextTrimming = TextTrimming.CharacterEllipsis;
        var texts = new StackPanel
        {
            Spacing = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Text(L10n.String(L10n.Key.ImportOneImageTitle, language), 12, weight: FontWeight.SemiBold), detail },
        };
        var row = new DockPanel { LastChildFill = true };
        var glyph = new GridGlyph { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(glyph, Dock.Left);
        DockPanel.SetDock(Button, Dock.Right);
        Button.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(glyph);
        row.Children.Add(Button);
        row.Children.Add(texts);
        Child = row;
    }

    internal Button Button { get; }

    /// <summary>The one-image sheet in miniature (Swift <c>GridGlyph</c>): three rows of four cells on a magenta swatch,
    /// tilted 3°.</summary>
    private sealed class GridGlyph : Control
    {
        public GridGlyph()
        {
            Width = 4 * 5 + 3 * 2 + 8;
            Height = 3 * 5 + 2 * 2 + 8;
            IsHitTestVisible = false;
            RenderTransform = new RotateTransform(-3);
        }

        public override void Render(DrawingContext context)
        {
            context.DrawRectangle(Ui.Brush(Color.FromArgb(191, 0xFF, 0x00, 0xFF)), null, new Rect(0, 0, Width, Height), 4, 4);
            var cell = Ui.Brush(Color.FromArgb(230, 0xFF, 0xFF, 0xFF));
            for (var row = 0; row < 3; row++)
            {
                for (var column = 0; column < 4; column++)
                {
                    context.DrawRectangle(cell, null, new Rect(4 + column * 7, 4 + row * 7, 5, 5), 1, 1);
                }
            }
        }
    }
}

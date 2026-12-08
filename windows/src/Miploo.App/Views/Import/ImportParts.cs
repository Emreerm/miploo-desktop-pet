using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>Bitmaps for the images the import window shows, made once per image (the models hand out the same
/// <see cref="RgbaImage"/> objects until their content changes) and released with the image.</summary>
internal static class ImportBitmaps
{
    private static readonly ConditionalWeakTable<RgbaImage, Bitmap> Made = new();

    /// <summary>Converting pixels is a copy, not decoding: done on the UI thread when an image is first drawn.</summary>
    public static Bitmap For(RgbaImage image) => Made.GetValue(image, FrameBitmaps.ToBitmap);
}

/// <summary>A sprite drawn with nearest-neighbour scaling, so pixels stay square (Swift <c>PixelImage</c>), fitted
/// into its bounds keeping its aspect.</summary>
internal sealed class PixelImage : Image
{
    public PixelImage(RgbaImage image, double opacity = 1)
    {
        Sprite = image;
        Source = ImportBitmaps.For(image);
        Stretch = Stretch.Uniform;
        Opacity = opacity;
        IsHitTestVisible = false;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    /// <summary>The image drawn (tests).</summary>
    public RgbaImage Sprite { get; }

    public static PixelImage Of(RgbaImage image, double opacity = 1) => new(image, opacity);
}

/// <summary>Symbols drawn as glyphs of the Windows icon font (Segoe Fluent Icons on Windows 11, Segoe MDL2 Assets on
/// Windows 10), the Windows counterparts of the Mac's SF Symbols.</summary>
internal static class Glyph
{
    public const string Add = "";
    public const string Edit = "";
    public const string Delete = "";
    public const string Cancel = "";
    public const string Warning = "";
    public const string Info = "";
    public const string Success = "";
    public const string Attention = "";
    public const string Hidden = "";
    public const string Undo = "";
    public const string Resize = "";
    public const string Split = "";
    public const string Drop = "";

    private static readonly FontFamily Font = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static TextBlock Of(string glyph, double size, Color color) => new()
    {
        Text = glyph,
        FontFamily = Font,
        FontSize = size,
        Foreground = new ImmutableSolidColorBrush(color),
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>The glyph of a footer line's symbol and its colour.</summary>
    public static TextBlock Of(Shell.Import.ImportStatusSymbol symbol, ImportPalette palette) => symbol switch
    {
        Shell.Import.ImportStatusSymbol.Warning => Of(Warning, 12, palette.Orange),
        Shell.Import.ImportStatusSymbol.Success => Of(Success, 12, palette.Green),
        Shell.Import.ImportStatusSymbol.Hidden => Of(Hidden, 12, palette.Secondary),
        Shell.Import.ImportStatusSymbol.Attention => Of(Attention, 12, palette.Secondary),
        _ => Of(Info, 12, palette.Secondary),
    };
}

/// <summary>The 6 × 6 pixel paw (Swift <c>PawPixels</c>) in one colour.</summary>
internal sealed class PawGlyph : Control
{
    private readonly IBrush _brush;

    public PawGlyph(double side, Color color)
    {
        Width = side;
        Height = side;
        _brush = new ImmutableSolidColorBrush(color);
        IsHitTestVisible = false;
    }

    public override void Render(DrawingContext context)
    {
        var cell = Math.Min(Bounds.Width, Bounds.Height) / 6;
        foreach (var (x, y) in ImportStyle.PawCells)
        {
            context.FillRectangle(_brush, new Rect(x * cell, y * cell, cell, cell));
        }
    }
}

/// <summary>Small builders shared by the import window's views.</summary>
internal static class Ui
{
    public static IBrush Brush(Color color) => new ImmutableSolidColorBrush(color);

    public static TextBlock Text(string text, double size, Color? color = null, FontWeight weight = FontWeight.Normal,
                                 bool wrap = false)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (color is { } c)
        {
            block.Foreground = Brush(c);
        }
        return block;
    }

    /// <summary>A rounded, hairline-bordered surface (Swift <c>.panel()</c>).</summary>
    public static Border Panel(Control child, ImportPalette palette, Thickness? padding = null) => new()
    {
        Background = Brush(palette.Panel),
        BorderBrush = Brush(palette.Hairline),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(ImportStyle.CornerRadius),
        Padding = padding ?? default,
        Child = child,
    };

    /// <summary>The orange notice surface (mismatch, failed row).</summary>
    public static Border Notice(Control child, ImportPalette palette, Thickness padding) => new()
    {
        Background = Brush(ImportStyle.WithOpacity(palette.Orange, 0.10)),
        BorderBrush = Brush(ImportStyle.WithOpacity(palette.Orange, 0.35)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = padding,
        Child = child,
    };

    /// <summary>A sprite on the transparency checkerboard in a rounded square.</summary>
    public static Border Sprite(RgbaImage? image, double side, double cell, double padding, double opacity = 1) => new()
    {
        Width = side,
        Height = side,
        CornerRadius = new CornerRadius(6),
        ClipToBounds = true,
        Child = new Panel
        {
            Children =
            {
                new Checkerboard { Cell = cell },
                image is null ? new Panel() : new Border { Padding = new Thickness(padding), Child = PixelImage.Of(image, opacity) },
            },
        },
    };

    public static Rectangle Divider(ImportPalette palette, bool vertical = false) => new()
    {
        Fill = Brush(palette.Hairline),
        Height = vertical ? double.NaN : 1,
        Width = vertical ? 1 : double.NaN,
        IsHitTestVisible = false,
    };

    /// <summary>A plain button: no chrome of its own, the content draws everything.</summary>
    public static Button Plain(Control content, Action click)
    {
        var button = new Button
        {
            Content = content,
            Padding = default,
            Background = Brushes.Transparent,
            BorderThickness = default,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
        };
        button.Classes.Add("plain");
        button.Click += (_, _) => click();
        return button;
    }

    public static void Tip(Control control, string? text) => ToolTip.SetTip(control, string.IsNullOrEmpty(text) ? null : text);

    public static void Name(Control control, string? name) =>
        Avalonia.Automation.AutomationProperties.SetName(control, name ?? "");
}

/// <summary>One numbered step on the left rail (Swift <c>StepSection</c>): a badge, the title (and something on its
/// right), and the content when active; inactive steps show only their dimmed header, so the empty window already
/// reads as the route. A hairline joins the badge to the next step.</summary>
internal sealed class StepSection : Grid
{
    public StepSection(int number, string title, ImportPalette palette, Control? content, bool isActive = true,
                       bool isLast = false, Control? trailing = null)
    {
        ColumnDefinitions = new ColumnDefinitions($"{ImportStyle.RailWidth},12,*");
        Margin = new Thickness(0, 0, 0, isLast ? 0 : 18);
        Number = number;
        Title = title;
        IsActive = isActive;
        if (!isLast)
        {
            var rail = Ui.Divider(palette, vertical: true);
            rail.Margin = new Thickness(0, 26, 0, -14);
            rail.HorizontalAlignment = HorizontalAlignment.Center;
            Children.Add(rail);
        }
        var badge = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(11),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Background = Ui.Brush(isActive ? palette.Accent : ImportStyle.WithOpacity(palette.Secondary, 0.18)),
            Child = new TextBlock
            {
                Text = number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                FontSize = ImportStyle.BadgeSize,
                FontWeight = FontWeight.Bold,
                Foreground = Ui.Brush(isActive ? Colors.White : palette.Secondary),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        Children.Add(badge);
        var header = new DockPanel { MinHeight = 22, LastChildFill = true };
        if (trailing is not null)
        {
            DockPanel.SetDock(trailing, Dock.Right);
            trailing.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(trailing);
        }
        var titleBlock = Ui.Text(title, ImportStyle.StepTitleSize, weight: FontWeight.SemiBold);
        titleBlock.Opacity = isActive ? 1 : 0.4;
        header.Children.Add(titleBlock);
        var column = new StackPanel { Spacing = 10, Children = { header } };
        if (isActive && content is not null)
        {
            column.Children.Add(content);
        }
        SetColumn(column, 2);
        Children.Add(column);
    }

    public int Number { get; }

    public string Title { get; }

    public bool IsActive { get; }
}

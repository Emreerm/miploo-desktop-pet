using Avalonia;
using Avalonia.Collections;
using Avalonia.Media;
using Avalonia.Styling;
using Miploo.App.Shell.Import;

namespace Miploo.App.Views.Import;

/// <summary>The import window's colours in one theme (light or dark).</summary>
/// <param name="Accent">The one signal colour: a softened chroma-key magenta, the colour the user's sheet is drawn on.</param>
/// <param name="CheckerLight">The transparency checkerboard's lighter cells (and its ground).</param>
/// <param name="CheckerDark">The checkerboard's darker cells.</param>
/// <param name="Panel">A raised surface (Mac <c>controlBackgroundColor</c>).</param>
/// <param name="Hairline">Borders and dividers (Mac <c>separatorColor</c>).</param>
/// <param name="Secondary">Secondary text and quiet outlines (Mac <c>Color.secondary</c>).</param>
/// <param name="Orange">Warnings (Mac <c>Color.orange</c>).</param>
/// <param name="Green">Saved (Mac <c>Color.green</c>).</param>
/// <param name="Bar">The footer's background (Mac <c>.bar</c>).</param>
internal sealed record ImportPalette(Color Accent, Color CheckerLight, Color CheckerDark, Color Panel, Color Hairline,
                                     Color Secondary, Color Orange, Color Green, Color Bar);

/// <summary>Visual tokens for the import window (Swift <c>ImportStyle</c>, Import/ImportStyle.swift): the Mac's
/// colours in light and dark, and its sizes in DIPs (a Mac point is a DIP).</summary>
/// <remarks>The accent and checkerboard are the Mac's sRGB values. The Mac's panel, hairline and secondary text are
/// system colours; here they are the Windows 11 Fluent equivalents (card, divider and secondary text colours), so the
/// window sits with the system's own windows in either theme.</remarks>
internal static class ImportStyle
{
    public static ImportPalette Light { get; } = new(
        Accent: Rgb(0.80, 0.10, 0.47),
        CheckerLight: Gray(1.0),
        CheckerDark: Gray(0.93),
        Panel: Color.FromRgb(0xFF, 0xFF, 0xFF),
        Hairline: Color.FromArgb(0x1A, 0x00, 0x00, 0x00),
        Secondary: Color.FromArgb(0x9E, 0x00, 0x00, 0x00),
        Orange: Color.FromRgb(0xFF, 0x95, 0x00),
        Green: Color.FromRgb(0x34, 0xC7, 0x59),
        Bar: Color.FromRgb(0xF3, 0xF3, 0xF3));

    public static ImportPalette Dark { get; } = new(
        Accent: Rgb(1.00, 0.42, 0.71),
        CheckerLight: Gray(0.17),
        CheckerDark: Gray(0.21),
        Panel: Color.FromRgb(0x2B, 0x2B, 0x2B),
        Hairline: Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF),
        Secondary: Color.FromArgb(0xC5, 0xFF, 0xFF, 0xFF),
        Orange: Color.FromRgb(0xFF, 0x9F, 0x0A),
        Green: Color.FromRgb(0x30, 0xD1, 0x58),
        Bar: Color.FromRgb(0x20, 0x20, 0x20));

    /// <summary>The Mac's window size; the height is the ideal one (<see cref="ImportWindowFit"/> fits it).</summary>
    public static Size WindowSize { get; } = new(ImportWindowFit.IdealWidth, ImportWindowFit.IdealHeight);

    public const double PetStripHeight = ImportWindowFit.PetStripHeight;
    public const double PetChipHeight = 34;
    public const double PetThumbnailSize = 26;
    public const double MinimumWindowHeight = ImportWindowFit.MinimumHeight;
    public const double CornerRadius = 10;

    /// <summary>The drop look, shared by step 1's drop zone and the window-wide highlight.</summary>
    public const double DropTargetWash = 0.08;
    public const double DropTargetLineWidth = 2;
    public const double DropZoneLineWidth = 1.25;
    public const double DropZoneCornerRadius = 14;
    public const double DropZoneMinimumHeight = 420;
    public const double DropZonePadding = 28;
    public const double RailWidth = 28;

    /// <summary>Dash and gap lengths of the drop outline, in DIPs.</summary>
    public static IReadOnlyList<double> DropDash { get; } = [6, 5];

    /// <summary>Frame tiles in step 2 (Swift <c>FrameTile.side</c>).</summary>
    public const double FrameTile = 62;

    /// <summary>The animated preview in step 3.</summary>
    public static Size PreviewSize { get; } = new(300, 184);

    /// <summary>The ghost walk frame behind another action's preview.</summary>
    public const double GhostOpacity = 0.3;

    public const double StepTitleSize = 13;
    public const double BadgeSize = 12;
    public const double NumericSize = 12;

    /// <summary>The 6 × 6 pixel paw (Swift <c>PawPixels</c>): the cells drawn, as (column, row).</summary>
    public static IReadOnlyList<(int X, int Y)> PawCells { get; } =
    [
        (0, 1), (2, 0), (3, 0), (5, 1),
        (1, 3), (2, 3), (3, 3), (4, 3),
        (1, 4), (2, 4), (3, 4), (4, 4),
        (2, 5), (3, 5),
    ];

    /// <summary>The palette for a theme variant; anything that is not dark (or built on dark) is light.</summary>
    public static ImportPalette For(ThemeVariant? variant) => IsDark(variant) ? Dark : Light;

    public static bool IsDark(ThemeVariant? variant) =>
        variant is not null && (variant == ThemeVariant.Dark || variant.InheritVariant == ThemeVariant.Dark);

    /// <summary>Avalonia dash arrays count in line widths: <see cref="DropDash"/> for a line this wide.</summary>
    public static AvaloniaList<double> Dash(double lineWidth) =>
        [.. DropDash.Select(length => length / (lineWidth > 0 ? lineWidth : 1))];

    /// <summary><paramref name="color"/> at <paramref name="opacity"/> of its own alpha.</summary>
    public static Color WithOpacity(Color color, double opacity) =>
        Color.FromArgb((byte)Math.Round(color.A * Math.Clamp(opacity, 0, 1)), color.R, color.G, color.B);

    private static Color Rgb(double red, double green, double blue) =>
        Color.FromRgb(Channel(red), Channel(green), Channel(blue));

    private static Color Gray(double white) => Color.FromRgb(Channel(white), Channel(white), Channel(white));

    private static byte Channel(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
}

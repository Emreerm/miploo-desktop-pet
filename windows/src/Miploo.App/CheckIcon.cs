using Avalonia.Controls;
using Miploo.Core;

namespace Miploo.App;

/// <summary>The tray icon's "copied" state: a check mark drawn in code in the paw's colours and size (the Mac shows
/// the <c>checkmark</c> symbol, StatusMenu.swift:301), a light stroke with a dark outline so it reads on light and
/// dark taskbars.</summary>
public static class CheckIcon
{
    public const int Size = PawIcon.Size;
    private const int Samples = 4;
    private const double HalfWidth = 3.0;
    private const double OutlineWidth = 1.5;

    private static readonly (byte R, byte G, byte B) Fill = (0xF6, 0xE7, 0xD8);
    private static readonly (byte R, byte G, byte B) Outline = (0x3A, 0x2C, 0x26);

    /// <summary>The stroke's corners, in icon pixels: down to the bottom, then up to the top right.</summary>
    private static readonly (double X, double Y)[] Stroke = [(6.5, 16.5), (13.0, 23.5), (25.5, 8.5)];

    public static WindowIcon Create()
    {
        using var stream = new MemoryStream(CreateImage().PngData());
        return new WindowIcon(stream);
    }

    /// <summary>Every pixel is supersampled 4 x 4: samples within the stroke's half width are fill, samples within the
    /// outline band around it are outline; together they set the alpha.</summary>
    public static RgbaImage CreateImage()
    {
        var pixels = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                int fill = 0, outline = 0;
                for (var sy = 0; sy < Samples; sy++)
                {
                    for (var sx = 0; sx < Samples; sx++)
                    {
                        var distance = DistanceToStroke(x + ((sx + 0.5) / Samples), y + ((sy + 0.5) / Samples));
                        if (distance <= HalfWidth)
                        {
                            fill++;
                        }
                        else if (distance <= HalfWidth + OutlineWidth)
                        {
                            outline++;
                        }
                    }
                }
                const double total = Samples * Samples;
                var alpha = (fill + outline) / total;
                if (alpha <= 0)
                {
                    continue;
                }
                var share = fill / total;
                var i = ((y * Size) + x) * 4;
                pixels[i] = Mix(Fill.R, Outline.R, share, alpha);
                pixels[i + 1] = Mix(Fill.G, Outline.G, share, alpha);
                pixels[i + 2] = Mix(Fill.B, Outline.B, share, alpha);
                pixels[i + 3] = (byte)Math.Round(255 * alpha);
            }
        }
        return new RgbaImage(Size, Size, pixels);
    }

    private static double DistanceToStroke(double x, double y)
    {
        var best = double.MaxValue;
        for (var index = 1; index < Stroke.Length; index++)
        {
            best = Math.Min(best, DistanceToSegment(x, y, Stroke[index - 1], Stroke[index]));
        }
        return best;
    }

    private static double DistanceToSegment(double x, double y, (double X, double Y) a, (double X, double Y) b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var t = Math.Clamp((((x - a.X) * dx) + ((y - a.Y) * dy)) / ((dx * dx) + (dy * dy)), 0, 1);
        var px = a.X + (t * dx) - x;
        var py = a.Y + (t * dy) - y;
        return Math.Sqrt((px * px) + (py * py));
    }

    private static byte Mix(byte fill, byte outline, double fillShare, double alpha) =>
        (byte)Math.Round(((fill * fillShare) + (outline * (alpha - fillShare))) / alpha);
}

using Avalonia.Controls;
using Miploo.Core;

namespace Miploo.App;

/// <summary>The tray icon: a paw drawn in code (no artwork file), a light pad with a dark outline so it reads on
/// light and dark taskbars.</summary>
public static class PawIcon
{
    public const int Size = 32;
    private const int Samples = 4;
    private const double OutlineWidth = 1.5;

    private static readonly (byte R, byte G, byte B) Fill = (0xF6, 0xE7, 0xD8);
    private static readonly (byte R, byte G, byte B) Outline = (0x3A, 0x2C, 0x26);

    /// <summary>Centre x, centre y, radius x, radius y, in icon pixels.</summary>
    private static readonly (double X, double Y, double Rx, double Ry)[] Pads =
    [
        (16.0, 21.5, 7.5, 6.5), // main pad
        (6.5, 13.0, 3.0, 3.6),
        (12.2, 7.5, 3.1, 3.8),
        (19.8, 7.5, 3.1, 3.8),
        (25.5, 13.0, 3.0, 3.6),
    ];

    public static WindowIcon Create()
    {
        using var stream = new MemoryStream(CreatePng());
        return new WindowIcon(stream);
    }

    public static byte[] CreatePng() => CreateImage().PngData();

    /// <summary>Every pixel is supersampled 4 x 4: the share of samples inside a pad sets the fill, the share
    /// inside the outline band around the pads the outline; together they set the alpha.</summary>
    public static RgbaImage CreateImage()
    {
        var pixels = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var (fill, outline) = Coverage(x, y);
                var alpha = fill + outline;
                if (alpha <= 0)
                {
                    continue;
                }
                var i = ((y * Size) + x) * 4;
                pixels[i] = Mix(Fill.R, Outline.R, fill, alpha);
                pixels[i + 1] = Mix(Fill.G, Outline.G, fill, alpha);
                pixels[i + 2] = Mix(Fill.B, Outline.B, fill, alpha);
                pixels[i + 3] = (byte)Math.Round(255 * alpha);
            }
        }
        return new RgbaImage(Size, Size, pixels);
    }

    private static (double Fill, double Outline) Coverage(int x, int y)
    {
        int fill = 0, outline = 0;
        for (var sy = 0; sy < Samples; sy++)
        {
            for (var sx = 0; sx < Samples; sx++)
            {
                var px = x + ((sx + 0.5) / Samples);
                var py = y + ((sy + 0.5) / Samples);
                if (Pads.Any(p => Inside(p, px, py, 0)))
                {
                    fill++;
                }
                else if (Pads.Any(p => Inside(p, px, py, OutlineWidth)))
                {
                    outline++;
                }
            }
        }
        const double total = Samples * Samples;
        return (fill / total, outline / total);
    }

    private static bool Inside((double X, double Y, double Rx, double Ry) pad, double x, double y, double grow)
    {
        var dx = (x - pad.X) / (pad.Rx + grow);
        var dy = (y - pad.Y) / (pad.Ry + grow);
        return (dx * dx) + (dy * dy) <= 1;
    }

    private static byte Mix(byte fill, byte outline, double fillShare, double alpha) =>
        (byte)Math.Round(((fill * fillShare) + (outline * (alpha - fillShare))) / alpha);
}

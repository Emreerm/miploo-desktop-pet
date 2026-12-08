namespace Miploo.Core;

/// <summary>Lays frames out left to right on a dark background, for a human or Claude to inspect.</summary>
public static class ContactSheet
{
    private static readonly (byte R, byte G, byte B) Background = (30, 32, 40);
    private const int Gutter = 8;
    private const double ExcludedOpacity = 0.25;

    /// <summary>Frames sit top-aligned with 8px gutters around and between them.
    /// Frames whose index is in <paramref name="excluded"/> are drawn at 25% opacity.
    /// Returns a new image; the frames are only read.</summary>
    public static RgbaImage Render(IReadOnlyList<RgbaImage> frames, IReadOnlySet<int>? excluded = null)
    {
        ArgumentNullException.ThrowIfNull(frames);
        var width = Gutter;
        var maxHeight = 0;
        foreach (var frame in frames)
        {
            width = checked(width + frame.Width + Gutter);
            maxHeight = Math.Max(maxHeight, frame.Height);
        }
        var height = checked(maxHeight + 2 * Gutter);
        var sheet = new RgbaImage(width, height, fill: (Background.R, Background.G, Background.B, 255));
        var x = Gutter;
        for (var index = 0; index < frames.Count; index++)
        {
            var opacity = excluded is not null && excluded.Contains(index) ? ExcludedOpacity : 1.0;
            Composite(frames[index], sheet, x, Gutter, opacity);
            x += frames[index].Width + Gutter;
        }
        return sheet;
    }

    /// <summary>Straight-alpha "over" compositing onto an opaque destination.</summary>
    private static void Composite(RgbaImage frame, RgbaImage sheet, int x, int y, double opacity)
    {
        for (var row = 0; row < frame.Height; row++)
        {
            for (var col = 0; col < frame.Width; col++)
            {
                var src = frame.Pixel(col, row);
                var alpha = (double)src.A / 255 * opacity;
                if (!(alpha > 0))
                {
                    continue;
                }
                var dst = sheet.Pixel(x + col, y + row);
                sheet.SetPixel(x + col, y + row, (
                    Blend(src.R, dst.R, alpha),
                    Blend(src.G, dst.G, alpha),
                    Blend(src.B, dst.B, alpha),
                    255));
            }
        }
    }

    /// <summary>Swift <c>.rounded()</c> is to-nearest, ties away from zero.</summary>
    private static byte Blend(byte src, byte dst, double alpha) =>
        checked((byte)Math.Round(src * alpha + dst * (1 - alpha), MidpointRounding.AwayFromZero));
}

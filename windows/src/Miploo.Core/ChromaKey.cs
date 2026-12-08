namespace Miploo.Core;

/// <summary>Tuning for magenta background removal.</summary>
public sealed record KeyingOptions
{
    /// <summary>A pixel is background when <c>min(r, b) - g</c> reaches this value.</summary>
    public int MagentaThreshold { get; init; } = 70;

    /// <summary>Kept pixels within this many pixels (square neighbourhood) of background get despilled.</summary>
    public int EdgeBand { get; init; } = 3;
}

/// <summary>Removes a flat magenta background and cleans the magenta spill along the cut edge.</summary>
public static class ChromaKey
{
    private const byte OpaqueThreshold = 128;
    private const int WarmthBias = 8;

    /// <summary>Returns a new image; <paramref name="image"/> is not modified (Swift's <c>var out = image</c>
    /// is a value copy, so this clones before writing).</summary>
    public static RgbaImage RemoveBackground(RgbaImage image, KeyingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        options ??= new KeyingOptions();
        var background = BackgroundMask(image, options.MagentaThreshold);
        var band = Dilate(background, image.Width, image.Height, Math.Max(0, options.EdgeBand));
        var output = image.Clone();
        var pixels = output.Pixels;
        for (var i = 0; i < background.Length; i++)
        {
            var p = i * 4;
            if (background[i])
            {
                pixels[p] = 0;
                pixels[p + 1] = 0;
                pixels[p + 2] = 0;
                pixels[p + 3] = 0;
            }
            else if (band[i])
            {
                Despill(pixels, p);
            }
        }
        return output;
    }

    private static bool[] BackgroundMask(RgbaImage image, int threshold)
    {
        var count = image.Width * image.Height;
        var px = image.Pixels;
        var mask = new bool[count];
        for (var i = 0; i < count; i++)
        {
            var p = i * 4;
            int r = px[p], g = px[p + 1], b = px[p + 2];
            // Widened to long like Swift's 64-bit Int, so an extreme threshold cannot overflow.
            mask[i] = (long)Math.Min(r, b) - g >= threshold || px[p + 3] < OpaqueThreshold;
        }
        return mask;
    }

    /// <summary>Pulls a magenta-tinted edge pixel back toward the warm fur hue. Integer math on widened values,
    /// never byte wraparound: every result is within 0...255 as in Swift (which would trap otherwise).</summary>
    private static void Despill(byte[] pixels, int p)
    {
        int r = pixels[p], g = pixels[p + 1], b = pixels[p + 2];
        if (!(Math.Min(r, b) - g > 0))
        {
            return;
        }
        pixels[p] = checked((byte)Math.Min(r, g + Math.Max(0, r - b) + WarmthBias));
        pixels[p + 2] = checked((byte)Math.Min(b, g));
    }

    /// <summary>Square (Chebyshev) dilation as two separable sliding-window passes, O(width * height).
    /// With a radius of 0 the mask itself is returned (it is only read afterwards).</summary>
    private static bool[] Dilate(bool[] mask, int width, int height, int radius)
    {
        if (radius <= 0)
        {
            return mask;
        }
        var horizontal = new bool[mask.Length];
        for (var y = 0; y < height; y++)
        {
            SlidingMax(mask, horizontal, y * width, stride: 1, length: width, radius);
        }
        var result = new bool[mask.Length];
        for (var x = 0; x < width; x++)
        {
            SlidingMax(horizontal, result, x, stride: width, length: height, radius);
        }
        return result;
    }

    /// <summary>Marks each element of one line true when any element within <paramref name="radius"/> along that
    /// line is true.</summary>
    private static void SlidingMax(bool[] source, bool[] target, int start, int stride, int length, int radius)
    {
        var inWindow = 0;
        for (var k = 0; k < Math.Min(radius, length); k++)
        {
            if (source[start + k * stride])
            {
                inWindow++;
            }
        }
        for (var k = 0; k < length; k++)
        {
            // long: radius comes from the caller's options and k + radius must not wrap.
            var entering = (long)k + radius;
            if (entering < length && source[start + (int)entering * stride])
            {
                inWindow++;
            }
            var leaving = (long)k - radius - 1;
            if (leaving >= 0 && source[start + (int)leaving * stride])
            {
                inWindow--;
            }
            target[start + k * stride] = inWindow > 0;
        }
    }
}

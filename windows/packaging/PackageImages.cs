using Miploo.Core;

namespace Miploo.Packaging;

/// <summary>One image file of the MSIX package: its name under <c>Assets\</c>, its pixel size, and the side of the
/// square icon drawn centred on it (the rest is transparent).</summary>
public sealed record PackageImage(string FileName, int Width, int Height, int IconSide);

/// <summary>The package's tile and logo images, drawn from the Mac app's icon (<c>assets/app-logo.png</c>, 1024 x 1024).
/// Compiled into the app tests, which compare the committed files with this output and, run by
/// <c>Make-Images.sh</c>, write them. Integer arithmetic only, so every machine draws the same pixels.</summary>
public static class PackageImages
{
    /// <summary>Taskbar, Start and search sizes (the "app list" icon) per Microsoft's icon construction guidance.</summary>
    private static readonly int[] TargetSizes = [16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256];

    private static readonly int[] Scales = [100, 200, 400];

    public static IReadOnlyList<PackageImage> All { get; } = Build();

    /// <summary>The icon fills small logos edge to edge (it brings its own margin and plate); on the medium and wide
    /// tiles it takes two thirds of the height, like Windows' own tiles.</summary>
    private static List<PackageImage> Build()
    {
        var images = new List<PackageImage>();
        foreach (var scale in Scales)
        {
            images.Add(Square("Square44x44Logo", 44, scale, percent: 100));
        }
        foreach (var size in TargetSizes)
        {
            foreach (var form in new[] { "", "_altform-unplated", "_altform-lightunplated" })
            {
                images.Add(new PackageImage($"Square44x44Logo.targetsize-{size}{form}.png", size, size, size));
            }
        }
        foreach (var scale in Scales)
        {
            images.Add(Square("Square150x150Logo", 150, scale, percent: 66));
        }
        foreach (var scale in new[] { 100, 200 })
        {
            var (width, height) = (310 * scale / 100, 150 * scale / 100);
            images.Add(new PackageImage($"Wide310x150Logo.scale-{scale}.png", width, height, height * 66 / 100));
        }
        foreach (var scale in Scales)
        {
            images.Add(Square("StoreLogo", 50, scale, percent: 100));
        }
        return images;
    }

    private static PackageImage Square(string name, int baseSide, int scale, int percent)
    {
        var side = baseSide * scale / 100;
        return new PackageImage($"{name}.scale-{scale}.png", side, side, side * percent / 100);
    }

    public static RgbaImage Render(RgbaImage source, PackageImage image)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(image);
        var icon = Downscale(source, image.IconSide, image.IconSide);
        var canvas = new RgbaImage(image.Width, image.Height, (0, 0, 0, 0));
        var left = (image.Width - image.IconSide) / 2;
        var top = (image.Height - image.IconSide) / 2;
        for (var y = 0; y < icon.Height; y++)
        {
            Array.Copy(icon.Pixels, y * icon.Width * 4, canvas.Pixels, (((top + y) * image.Width) + left) * 4, icon.Width * 4);
        }
        return canvas;
    }

    /// <summary>Writes every image into <paramref name="folder"/> (created if missing).</summary>
    public static void WriteAll(RgbaImage source, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var image in All)
        {
            Render(source, image).WritePng(Path.Combine(folder, image.FileName));
        }
    }

    /// <summary>Area-weighted downscale: each output pixel is the average of the source area it covers, partly
    /// covered source pixels weighed by the covered share, colours averaged premultiplied so transparent pixels do
    /// not darken the edge. Positions are counted in units of 1/(output size), so every weight is a whole number.</summary>
    public static RgbaImage Downscale(RgbaImage source, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (width <= 0 || height <= 0 || width > source.Width || height > source.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Downscale only shrinks to a non-empty size");
        }
        var columns = Spans(source.Width, width);
        var rows = Spans(source.Height, height);
        var pixels = new byte[width * height * 4];
        for (var oy = 0; oy < height; oy++)
        {
            for (var ox = 0; ox < width; ox++)
            {
                long red = 0, green = 0, blue = 0, alpha = 0;
                foreach (var (sy, wy) in rows[oy])
                {
                    foreach (var (sx, wx) in columns[ox])
                    {
                        var i = ((sy * source.Width) + sx) * 4;
                        long a = source.Pixels[i + 3] * (long)wx * wy;
                        red += source.Pixels[i] * a;
                        green += source.Pixels[i + 1] * a;
                        blue += source.Pixels[i + 2] * a;
                        alpha += a;
                    }
                }
                var o = ((oy * width) + ox) * 4;
                // Total weight of one output pixel: (source width) x (source height) in these units.
                pixels[o + 3] = (byte)RoundedDivide(alpha, (long)source.Width * source.Height);
                if (alpha > 0)
                {
                    pixels[o] = (byte)RoundedDivide(red, alpha);
                    pixels[o + 1] = (byte)RoundedDivide(green, alpha);
                    pixels[o + 2] = (byte)RoundedDivide(blue, alpha);
                }
            }
        }
        return new RgbaImage(width, height, pixels);
    }

    /// <summary>For each output index, the source indices it overlaps and the overlap length. Output pixel i spans
    /// [i * sourceSize, (i + 1) * sourceSize) and source pixel j spans [j * outputSize, (j + 1) * outputSize).</summary>
    private static List<(int Index, long Weight)>[] Spans(int sourceSize, int outputSize)
    {
        var spans = new List<(int, long)>[outputSize];
        for (var i = 0; i < outputSize; i++)
        {
            long start = (long)i * sourceSize;
            long end = start + sourceSize;
            spans[i] = [];
            for (var j = (int)(start / outputSize); j < sourceSize && (long)j * outputSize < end; j++)
            {
                var overlap = Math.Min(end, (long)(j + 1) * outputSize) - Math.Max(start, (long)j * outputSize);
                if (overlap > 0)
                {
                    spans[i].Add((j, overlap));
                }
            }
        }
        return spans;
    }

    private static long RoundedDivide(long numerator, long denominator) =>
        ((2 * numerator) + denominator) / (2 * denominator);
}

namespace Miploo.Core.Tests;

/// <summary>Shared helpers for the image pipeline tests (Swift <c>Bundle.module.url(forResource:)</c> and the
/// per-class <c>fill</c> helpers).</summary>
internal static class TestImages
{
    public static readonly (byte R, byte G, byte B, byte A) Magenta = (255, 0, 255, 255);
    public static readonly (byte R, byte G, byte B, byte A) Fur = (230, 190, 150, 255);

    /// <summary>Loads <c>Fixtures/&lt;name&gt;.png</c>, linked from <c>Tests/ScreenPetCoreTests/Fixtures</c>.</summary>
    public static RgbaImage Fixture(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".png");
        Assert.True(File.Exists(path), $"missing fixture {path}");
        return RgbaImage.Load(path);
    }

    /// <summary>Fills the half-open ranges <c>xs = x0..&lt;x1</c>, <c>ys = y0..&lt;y1</c>.</summary>
    public static void Fill(RgbaImage image, (int Start, int End) xs, (int Start, int End) ys,
                            (byte R, byte G, byte B, byte A) color)
    {
        for (var y = ys.Start; y < ys.End; y++)
        {
            for (var x = xs.Start; x < xs.End; x++)
            {
                image.SetPixel(x, y, color);
            }
        }
    }

    /// <summary>FNV-1a 64 over the RGBA bytes, as printed by the Swift parity tool.</summary>
    public static string Fnv1a(RgbaImage image)
    {
        var hash = 0xcbf29ce484222325UL;
        foreach (var b in image.Pixels)
        {
            hash ^= b;
            hash *= 0x100000001b3UL;
        }
        return hash.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
    }
}

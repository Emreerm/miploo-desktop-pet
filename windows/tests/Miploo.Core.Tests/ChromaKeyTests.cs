using static Miploo.Core.Tests.TestImages;

namespace Miploo.Core.Tests;

public class ChromaKeyTests
{
    private static readonly (byte R, byte G, byte B, byte A) Pink = (240, 170, 200, 255);
    private static readonly (byte R, byte G, byte B, byte A) Clear = (0, 0, 0, 0);

    private static void AssertPixel(RgbaImage image, int x, int y, (byte R, byte G, byte B, byte A) expected)
    {
        var p = image.Pixel(x, y);
        Assert.True(p == expected, $"pixel ({x}, {y}) is {p}, expected {expected}");
    }

    [Fact]
    public void PureMagentaBecomesTransparent()
    {
        var output = ChromaKey.RemoveBackground(new RgbaImage(1, 1, fill: Magenta));
        AssertPixel(output, 0, 0, Clear);
    }

    [Fact]
    public void NearMagentaBecomesTransparent()
    {
        var output = ChromaKey.RemoveBackground(new RgbaImage(1, 1, fill: (250, 10, 245, 255)));
        AssertPixel(output, 0, 0, Clear);
    }

    [Fact]
    public void FurIsUnchanged()
    {
        var output = ChromaKey.RemoveBackground(new RgbaImage(3, 3, fill: Fur));
        AssertPixel(output, 1, 1, Fur);
    }

    [Fact]
    public void AlreadyTransparentStaysTransparent()
    {
        var output = ChromaKey.RemoveBackground(new RgbaImage(1, 1, fill: (10, 20, 30, 0)));
        AssertPixel(output, 0, 0, Clear);
    }

    [Fact]
    public void EdgePinkIsPulledToFurTone()
    {
        var img = new RgbaImage(5, 1, fill: Fur);
        img.SetPixel(0, 0, Magenta);
        img.SetPixel(1, 0, Magenta);
        img.SetPixel(2, 0, Pink);
        var output = ChromaKey.RemoveBackground(img);
        AssertPixel(output, 2, 0, (218, 170, 170, 255));
    }

    [Fact]
    public void InteriorPinkIsUntouched()
    {
        var img = new RgbaImage(13, 13, fill: Magenta);
        Fill(img, (2, 11), (2, 11), Fur);
        img.SetPixel(6, 6, Pink);
        var output = ChromaKey.RemoveBackground(img);
        AssertPixel(output, 6, 6, Pink);
    }

    [Fact]
    public void PinkThreePixelsFromBackgroundIsDespilled()
    {
        var img = new RgbaImage(8, 1, fill: Fur);
        img.SetPixel(0, 0, Magenta);
        img.SetPixel(3, 0, Pink);
        var output = ChromaKey.RemoveBackground(img);
        AssertPixel(output, 3, 0, (218, 170, 170, 255));
    }

    [Fact]
    public void PinkFourPixelsFromBackgroundIsUnchanged()
    {
        var img = new RgbaImage(9, 1, fill: Fur);
        img.SetPixel(0, 0, Magenta);
        img.SetPixel(4, 0, Pink);
        var output = ChromaKey.RemoveBackground(img);
        AssertPixel(output, 4, 0, Pink);
    }

    // C#-only: RgbaImage is a reference type, so the port must copy where Swift's `var out = image` copied.

    [Fact]
    public void RemoveBackgroundLeavesTheInputUnchanged()
    {
        var img = new RgbaImage(5, 1, fill: Fur);
        img.SetPixel(0, 0, Magenta);
        img.SetPixel(1, 0, Magenta);
        img.SetPixel(2, 0, Pink);
        var before = img.Clone();
        var pixels = img.Pixels;
        var output = ChromaKey.RemoveBackground(img);
        Assert.Equal(before, img);
        Assert.Same(pixels, img.Pixels);
        Assert.NotSame(img.Pixels, output.Pixels);
        Assert.NotEqual(before, output);
    }

    [Fact]
    public void RemoveBackgroundWithoutEdgeBandStillCopies()
    {
        var img = new RgbaImage(3, 1, fill: Magenta);
        img.SetPixel(1, 0, Fur);
        var before = img.Clone();
        var output = ChromaKey.RemoveBackground(img, new KeyingOptions { EdgeBand = 0 });
        Assert.Equal(before, img);
        Assert.True(output.Pixel(0, 0) == Clear);
        Assert.True(output.Pixel(1, 0) == Fur);
    }
}

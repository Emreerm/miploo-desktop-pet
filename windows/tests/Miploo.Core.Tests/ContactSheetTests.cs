namespace Miploo.Core.Tests;

public class ContactSheetTests
{
    private static RgbaImage Solid((byte R, byte G, byte B, byte A) color) => new(10, 10, fill: color);

    [Fact]
    public void ContactSheetWidth()
    {
        var sheet = ContactSheet.Render([Solid((255, 0, 0, 255)), Solid((0, 255, 0, 255)), Solid((0, 0, 255, 255))]);
        Assert.Equal(3 * 10 + 4 * 8, sheet.Width);
        Assert.Equal(10 + 2 * 8, sheet.Height);
    }

    [Fact]
    public void FramesSitLeftToRightOnDarkBackground()
    {
        var sheet = ContactSheet.Render([Solid((255, 0, 0, 255)), Solid((0, 255, 0, 255))]);
        Assert.True(sheet.Pixel(0, 0) == (30, 32, 40, 255));
        Assert.True(sheet.Pixel(18, 18) == (30, 32, 40, 255), "gutter between frames");
        Assert.True(sheet.Pixel(8, 8) == (255, 0, 0, 255), "first frame");
        Assert.True(sheet.Pixel(26, 8) == (0, 255, 0, 255), "second frame");
    }

    [Fact]
    public void TransparentPixelsShowBackground()
    {
        var sheet = ContactSheet.Render([Solid((255, 255, 255, 0))]);
        Assert.True(sheet.Pixel(12, 12) == (30, 32, 40, 255));
    }

    [Fact]
    public void ExcludedFramesDrawnAtQuarterOpacity()
    {
        var sheet = ContactSheet.Render([Solid((255, 255, 255, 255)), Solid((255, 255, 255, 255))], excluded: new HashSet<int> { 1 });
        Assert.True(sheet.Pixel(8, 8) == (255, 255, 255, 255));
        // 25% white over (30, 32, 40): 30 + (255 - 30) * 0.25 = 86.25, 32 -> 87.75, 40 -> 93.75
        var dimmed = sheet.Pixel(26, 8);
        Assert.Equal([86, 88, 94, 255], new[] { dimmed.R, dimmed.G, dimmed.B, dimmed.A });
    }

    // C#-only checks.

    [Fact]
    public void RenderLeavesTheFramesUnchanged()
    {
        RgbaImage[] frames = [Solid((255, 0, 0, 128)), Solid((0, 255, 0, 255))];
        var before = frames.Select(f => f.Clone()).ToArray();
        var excluded = new HashSet<int> { 0 };
        _ = ContactSheet.Render(frames, excluded);
        Assert.Equal(before, frames);
        Assert.Equal([0], excluded);
    }

    [Fact]
    public void EmptyFrameListGivesTheGutterOnly()
    {
        var sheet = ContactSheet.Render([]);
        Assert.Equal(8, sheet.Width);
        Assert.Equal(16, sheet.Height);
    }
}

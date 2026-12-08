using static Miploo.Core.Tests.TestImages;

namespace Miploo.Core.Tests;

public class FrameSlicerTests
{
    /// <summary>100x20 sheet: three fur blocks and a 3-pixel-wide speck, keyed to transparency.</summary>
    private static RgbaImage KeyedSyntheticSheet()
    {
        var img = new RgbaImage(100, 20, fill: Magenta);
        Fill(img, (5, 30), (6, 20), Fur);
        Fill(img, (40, 65), (10, 20), Fur);
        Fill(img, (70, 95), (6, 20), Fur);
        Fill(img, (34, 37), (15, 20), Fur);
        return ChromaKey.RemoveBackground(img);
    }

    [Fact]
    public void DetectsThreeFramesAndDropsSpeck()
    {
        var rects = FrameSlicer.DetectFrames(KeyedSyntheticSheet());
        Assert.Equal([5, 40, 70], rects.Select(r => r.X));
        Assert.Equal([25, 25, 25], rects.Select(r => r.Width));
        Assert.Equal([0, 0, 0], rects.Select(r => r.Y));
        Assert.Equal([20, 20, 20], rects.Select(r => r.Height));
    }

    [Fact]
    public void AlignedFramesShareSizeAndBaseline()
    {
        var keyed = KeyedSyntheticSheet();
        var frames = FrameSlicer.Align(keyed, FrameSlicer.DetectFrames(keyed));
        Assert.Equal(3, frames.Count);
        foreach (var frame in frames)
        {
            Assert.Equal(33, frame.Width);
            Assert.Equal(22, frame.Height);
            var bounds = frame.OpaqueBounds() ?? throw new InvalidOperationException("no opaque bounds");
            Assert.Equal(17, bounds.Y + bounds.Height - 1);
            Assert.Equal(4, bounds.X);
            Assert.Equal(25, bounds.Width);
            Assert.Equal(bounds.X, frame.Width - (bounds.X + bounds.Width));
        }
        Assert.Equal(14, frames[0].OpaqueBounds()?.Height);
        Assert.Equal(10, frames[1].OpaqueBounds()?.Height);
    }

    [Fact]
    public void EqualCellsSplitsMergedBlock()
    {
        var img = new RgbaImage(100, 20, fill: Magenta);
        Fill(img, (20, 80), (4, 20), Fur);
        var keyed = ChromaKey.RemoveBackground(img);
        Assert.Single(FrameSlicer.DetectFrames(keyed));

        var cells = FrameSlicer.EqualCells(keyed, count: 2);
        Assert.Equal(
            [
                new PixelRect(X: 0, Y: 0, Width: 50, Height: 20),
                new PixelRect(X: 50, Y: 0, Width: 50, Height: 20),
            ],
            cells);
        var frames = FrameSlicer.Align(keyed, cells);
        Assert.Equal(2, frames.Count);
    }

    [Fact]
    public void AlignSkipsEmptyCells()
    {
        var keyed = KeyedSyntheticSheet();
        PixelRect[] rects =
        [
            new(X: 5, Y: 0, Width: 25, Height: 20),
            new(X: 30, Y: 0, Width: 4, Height: 20),
            new(X: 70, Y: 0, Width: 25, Height: 20),
        ];
        Assert.Equal(2, FrameSlicer.Align(keyed, rects).Count);
    }

    // C#-only checks.

    [Fact]
    public void AlignLeavesTheInputAndRectsUnchanged()
    {
        var keyed = KeyedSyntheticSheet();
        var before = keyed.Clone();
        var rects = FrameSlicer.DetectFrames(keyed).ToArray();
        var rectsBefore = rects.ToArray();
        var frames = FrameSlicer.Align(keyed, rects);
        Assert.Equal(before, keyed);
        Assert.Equal(rectsBefore, rects);
        Assert.All(frames, frame => Assert.NotSame(keyed.Pixels, frame.Pixels));
    }

    /// <summary>Review M7: <c>i * width</c> is 64-bit in Swift; a large hint on a wide sheet must not overflow.</summary>
    [Fact]
    public void EqualCellsDoesNotOverflowOnLargeCounts()
    {
        var keyed = new RgbaImage(70_000, 1, fill: (0, 0, 0, 0));
        var cells = FrameSlicer.EqualCells(keyed, count: 40_000);
        Assert.Equal(40_000, cells.Count);
        Assert.Equal(70_000, cells.Sum(c => c.Width));
        Assert.Equal(69_998, cells[^1].X);
    }

    [Fact]
    public void EqualCellsDropsEmptyCellsAndNonPositiveCounts()
    {
        var keyed = new RgbaImage(3, 1, fill: (0, 0, 0, 0));
        Assert.Equal(
            [new PixelRect(0, 0, 1, 1), new PixelRect(1, 0, 1, 1), new PixelRect(2, 0, 1, 1)],
            FrameSlicer.EqualCells(keyed, count: 5));
        Assert.Empty(FrameSlicer.EqualCells(keyed, count: 0));
        Assert.Empty(FrameSlicer.EqualCells(keyed, count: -1));
    }
}

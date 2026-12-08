using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Tests;

public sealed class PetMetricsTests
{
    /// <summary>A 40 x 30 canvas; frame 0 has an opaque block at (2, 4) sized 3 x 6 (top-left origin), frame 1 is
    /// empty.</summary>
    private static LoadedAction Action(double scale = 1.0) =>
        new([TestFrames.Canvas(40, 30, new PixelRect(2, 4, 3, 6)), TestFrames.Canvas(40, 30, block: null)],
            new ActionTiming(2, 9), loops: true, scale);

    private static LoadedPet Pet(double walkContentHeight) =>
        new("pet-1", new Dictionary<PetAction, LoadedAction> { [PetAction.Walk] = Action() }, walkContentHeight);

    [Theory]
    [InlineData(PetSize.Small, 32, 2.0)]
    [InlineData(PetSize.Medium, 48, 2.0)]
    [InlineData(PetSize.Large, 40, 3.2)]
    public void PointsPerPixelMapsTheWalkContentHeightToTheSizeSetting(PetSize size, double walkHeight, double expected)
    {
        Assert.Equal(expected, PetMetrics.PointsPerPixel(size, Pet(walkHeight)), 12);
    }

    [Fact]
    public void TheWalkHeightOnScreenIsTheSizeSettingInPoints()
    {
        Assert.Equal(64, PetSize.Small.WalkHeightPoints);
        Assert.Equal(96, PetSize.Medium.WalkHeightPoints);
        Assert.Equal(128, PetSize.Large.WalkHeightPoints);
    }

    [Fact]
    public void FrameSizeIsTheCanvasTimesPointsPerPixelTimesTheActionScale()
    {
        Assert.Equal(new SizeD(40, 30), PetMetrics.FrameSize(Action(scale: 0.5), pointsPerPixel: 2));
        Assert.Equal(new SizeD(120, 90), PetMetrics.FrameSize(Action(scale: 1.5), pointsPerPixel: 2));
    }

    [Fact]
    public void AMissingActionHasNoSize()
    {
        Assert.Equal(new SizeD(0, 0), PetMetrics.FrameSize(Pet(30), PetAction.Sleep, pointsPerPixel: 2));
        Assert.Equal(new SizeD(80, 60), PetMetrics.FrameSize(Pet(30), PetAction.Walk, pointsPerPixel: 2));
    }

    [Fact]
    public void TheBottomInsetInPointsScalesLikeTheFrame()
    {
        // Lowest opaque row is row 9 of 30, so 20 transparent rows below it.
        var action = Action(scale: 0.5);

        Assert.Equal(20, action.BottomInset);
        Assert.Equal(20 * 3 * 0.5, PetMetrics.BottomInsetPoints(action, pointsPerPixel: 3));
    }

    [Fact]
    public void TheHitRectIsTheOpaqueAreaInCorePointsWithYUp()
    {
        // Drawn 2 points per pixel (60 / 30). Opaque rows 4..9 from the top are rows 20..25 from the bottom.
        var frame = new RectD(100, 200, 80, 60);

        var hit = PetMetrics.HitRect(Action(), index: 0, Facing.Right, frame);

        Assert.Equal(new RectD(104, 240, 6, 12), hit);
    }

    [Fact]
    public void FacingLeftUsesTheMirroredFrame()
    {
        // Mirrored, columns 2..4 of 40 become 35..37.
        var hit = PetMetrics.HitRect(Action(), index: 0, Facing.Left, new RectD(100, 200, 80, 60));

        Assert.Equal(new RectD(170, 240, 6, 12), hit);
    }

    [Fact]
    public void TheHitRectFollowsTheFrameItWasDrawnInto()
    {
        // The window was snapped to 81 x 61: the scale is taken from the frame's height as on the Mac.
        var hit = PetMetrics.HitRect(Action(), index: 0, Facing.Right, new RectD(0, 0, 81, 61));

        var pixel = 61 / 30.0;
        Assert.Equal(new RectD(2 * pixel, 20 * pixel, 3 * pixel, 6 * pixel), hit);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(-1)]
    public void AnEmptyOrMissingFrameHasNoHitRect(int index)
    {
        Assert.Equal(RectD.Zero, PetMetrics.HitRect(Action(), index, Facing.Right, new RectD(0, 0, 80, 60)));
    }

    [Fact]
    public void ContainsIsHalfOpenLikeCGRect()
    {
        var rect = new RectD(10, 20, 5, 5);

        Assert.True(PetMetrics.Contains(rect, new PointD(10, 20)));
        Assert.True(PetMetrics.Contains(rect, new PointD(14.99, 24.99)));
        Assert.False(PetMetrics.Contains(rect, new PointD(15, 22)));
        Assert.False(PetMetrics.Contains(rect, new PointD(12, 25)));
        Assert.False(PetMetrics.Contains(RectD.Zero, new PointD(0, 0)));
    }

    [Fact]
    public void ACursorOnAnOpaquePixelOfAPlacedPetHitsIt()
    {
        // End to end through ScreenSpace at 150 %: the pixel under the drawn block hits, one beside the block does not.
        var space = new ScreenSpace(new Avalonia.PixelRect(0, 0, 1920, 1040), 1.5);
        var action = Action();
        var placement = space.ToWindow(space.VisibleFrame.MidX, 0, PetMetrics.FrameSize(action, 2),
            PetMetrics.BottomInsetPoints(action, 2));
        var hit = PetMetrics.HitRect(action, 0, Facing.Right, placement.Frame);
        // Block columns 2..4, rows 4..9 at 3 physical pixels per sprite pixel.
        var inside = new Avalonia.PixelPoint(placement.Position.X + 2 * 3 + 1, placement.Position.Y + 4 * 3 + 1);
        var outside = new Avalonia.PixelPoint(placement.Position.X + 5 * 3 + 1, placement.Position.Y + 4 * 3 + 1);

        Assert.True(PetMetrics.Contains(hit, space.CursorPoint(inside)));
        Assert.False(PetMetrics.Contains(hit, space.CursorPoint(outside)));
    }
}

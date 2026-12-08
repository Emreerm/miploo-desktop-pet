using Miploo.App.Shell;
using Miploo.Core;
using ScreenRect = Avalonia.PixelRect;

namespace Miploo.App.Tests;

public sealed class BubblePlacementTests
{
    /// <summary>The bundled art's metrics (fixtures/bubbles/cases.json): 26 rows, tail 7 wide, caps 7.</summary>
    private const int Height = 26;
    private const int TailWidth = 7;
    private const int CapInset = 7;
    private const int Width = 60;

    /// <summary>A work area that does not start at 0,0 (taskbar on the left and at the top).</summary>
    private static readonly ScreenRect Offset = new(-1824, 48, 1824, 1032);

    public static TheoryData<double> Scales => [1.0, 1.25, 1.5, 1.75, 2.0];

    /// <summary>A pet's opaque area given in physical pixels (left, top row, width, height), in core points.</summary>
    private static RectD Pose(ScreenSpace space, int left, int top, int width, int height) =>
        new(left / space.Scale, -(top + height) / space.Scale, width / space.Scale, height / space.Scale);

    [Theory]
    [InlineData(1.0, 2)]
    [InlineData(1.25, 3)]
    [InlineData(1.5, 3)]
    [InlineData(1.75, 4)]
    [InlineData(2.0, 4)]
    [InlineData(2.5, 5)]
    [InlineData(3.0, 6)]
    [InlineData(0.5, 1)]
    [InlineData(0.1, 1)]
    [InlineData(3.24, 6)]
    [InlineData(3.25, 6)]
    [InlineData(3.5, 6)]
    [InlineData(5.0, 6)]
    [InlineData(100.0, 6)]
    [InlineData(double.NaN, 1)]
    [InlineData(double.PositiveInfinity, 1)]
    public void PixelsPerBubblePixelIsTwoPointsRoundedToWholePixels(double scale, int expected)
    {
        Assert.Equal(expected, BubblePlacement.PixelsPerBubblePixel(scale));
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void InTheMiddleTheBubbleSitsTwoPointsAboveTheHeadWithTheTipOverIt(double scale)
    {
        var space = new ScreenSpace(Offset, scale);
        var pose = Pose(space, -900, 800, 120, 100);

        var right = BubblePlacement.Place(space, pose, Facing.Right, Width, Height, TailWidth, CapInset);
        var left = BubblePlacement.Place(space, pose, Facing.Left, Width, Height, TailWidth, CapInset);

        var perPixel = BubblePlacement.PixelsPerBubblePixel(scale);
        Assert.Equal(new Avalonia.PixelSize(Width * perPixel, Height * perPixel), right.PixelSize);
        // Bottom edge (tail tip row) two points above the pet's top, rounded to a whole pixel.
        var gap = 800 - (right.Position.Y + right.PixelSize.Height);
        Assert.InRange(gap, Math.Floor(2 * scale), Math.Ceiling(2 * scale));
        // Tip over the middle of the head half: right half facing right, left half facing left.
        Assert.InRange(Tip(right, perPixel), -900 + 90 - 1.5 * perPixel, -900 + 90 + 1.5 * perPixel);
        Assert.InRange(Tip(left, perPixel), -900 + 30 - 1.5 * perPixel, -900 + 30 + 1.5 * perPixel);
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void AtTheLeftEdgeTheBubbleStaysOnTheWorkAreaAndTheTailGoesLeft(double scale)
    {
        var space = new ScreenSpace(Offset, scale);
        var pose = Pose(space, Offset.X, 800, 40, 100);

        var placement = BubblePlacement.Place(space, pose, Facing.Left, Width, Height, TailWidth, CapInset);

        Assert.Equal(Offset.X, placement.Position.X);
        Assert.Equal(CapInset, placement.TailX);
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void AtTheRightEdgeTheBubbleStaysOnTheWorkAreaAndTheTailGoesRight(double scale)
    {
        var space = new ScreenSpace(Offset, scale);
        var pose = Pose(space, Offset.Right - 40, 800, 40, 100);

        var placement = BubblePlacement.Place(space, pose, Facing.Right, Width, Height, TailWidth, CapInset);

        Assert.Equal(Offset.Right, placement.Position.X + placement.PixelSize.Width);
        Assert.Equal(Width - CapInset - TailWidth, placement.TailX);
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void APetLiftedToTheTopPushesTheBubbleDownOntoTheWorkArea(double scale)
    {
        var space = new ScreenSpace(Offset, scale);
        var pose = Pose(space, -900, Offset.Y - 30, 120, 100);

        var placement = BubblePlacement.Place(space, pose, Facing.Right, Width, Height, TailWidth, CapInset);

        Assert.Equal(Offset.Y, placement.Position.Y);
    }

    [Fact]
    public void ABubbleWiderThanTheWorkAreaAlignsToItsLeftEdge()
    {
        var area = new ScreenRect(500, 0, 100, 400);
        var space = new ScreenSpace(area, 1);
        var pose = Pose(space, 520, 300, 40, 50);

        var placement = BubblePlacement.Place(space, pose, Facing.Right, Width, Height, TailWidth, CapInset);

        Assert.Equal(area.X, placement.Position.X);
    }

    [Fact]
    public void ScreenSpaceConvertsToAndFromPixelSpace()
    {
        var space = new ScreenSpace(Offset, 1.25);

        Assert.Equal(new RectD(Offset.X, -Offset.Bottom, Offset.Width, Offset.Height), space.WorkAreaPixelSpace);
        Assert.Equal(space.WorkAreaPixelSpace, space.ToPixelSpace(space.VisibleFrame));
        Assert.Equal(new Avalonia.PixelPoint(-10, 70), ScreenSpace.PixelSpaceTopLeft(new PointD(-10, -100), 30));
    }

    private static double Tip(BubblePlacement.Result placement, int perPixel) =>
        placement.Position.X + (placement.TailX + TailWidth / 2) * perPixel;
}

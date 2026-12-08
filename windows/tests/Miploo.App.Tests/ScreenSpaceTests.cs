using Avalonia;
using Miploo.App.Shell;
using Miploo.Core;
using ScreenRect = Avalonia.PixelRect;

namespace Miploo.App.Tests;

public sealed class ScreenSpaceTests
{
    public static TheoryData<double> Scales => [1.0, 1.25, 1.5, 2.0];

    /// <summary>A work area that does not start at 0,0: a taskbar on the left (x 96) and one at the top (y 48), on a
    /// monitor that is not the leftmost.</summary>
    private static readonly ScreenRect Offset = new(-1824, 48, 1824, 1032);

    /// <summary>The usual layout: monitor at 0,0, taskbar at the bottom.</summary>
    private static readonly ScreenRect Usual = new(0, 0, 2560, 1392);

    public static TheoryData<double, ScreenRect> ScalesAndAreas()
    {
        var data = new TheoryData<double, ScreenRect>();
        foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
        {
            data.Add(scale, Offset);
            data.Add(scale, Usual);
        }
        return data;
    }

    private static int Bottom(WindowPlacement placement) => placement.Position.Y + placement.PixelSize.Height;

    private static int Right(WindowPlacement placement) => placement.Position.X + placement.PixelSize.Width;

    // The core's point space

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void PixelsRoundTripThroughCorePoints(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);
        var pixels = new[]
        {
            new PixelPoint(area.X, area.Y), new PixelPoint(area.Right - 1, area.Bottom - 1),
            new PixelPoint(0, 0), new PixelPoint(-1, -1), new PixelPoint(-3841, 2159), new PixelPoint(7, 1081),
        };

        foreach (var pixel in pixels)
        {
            Assert.Equal(pixel, space.ToPixels(space.FromPixels(pixel)));
        }
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void YGrowsUpwardsAndXToTheRight(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);

        var point = space.FromPixels(new PixelPoint(10, 10));
        var right = space.FromPixels(new PixelPoint(11, 10));
        var below = space.FromPixels(new PixelPoint(10, 11));

        Assert.Equal(1 / scale, right.X - point.X, 9);
        Assert.Equal(-1 / scale, below.Y - point.Y, 9);
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void TheVisibleFrameIsTheWorkAreaInPointsWithTheFloorAtItsBottomEdge(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);

        Assert.Equal(area.X / scale, space.VisibleFrame.MinX, 9);
        Assert.Equal(area.Right / scale, space.VisibleFrame.MaxX, 9);
        Assert.Equal(-area.Bottom / scale, space.VisibleFrame.MinY, 9);
        Assert.Equal(-area.Y / scale, space.VisibleFrame.MaxY, 9);
        Assert.Equal(space.VisibleFrame.MinY, space.FloorY);
        Assert.Equal(area.Bottom, space.ToPixels(new PointD(0, space.FloorY)).Y);
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void TheWalkRangeKeepsTheWholePetInsideTheWorkArea(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);
        const double width = 77.5;

        Assert.Equal(space.VisibleFrame.MinX + width / 2, space.MinX(width), 9);
        Assert.Equal(space.VisibleFrame.MaxX - width / 2, space.MaxX(width), 9);
        Assert.True(space.FitsWidth(width));
        Assert.False(space.FitsWidth(space.VisibleFrame.Width));
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void TheCursorPointIsTheMiddleOfItsPixel(double scale)
    {
        var space = new ScreenSpace(Offset, scale);

        var point = space.CursorPoint(new PixelPoint(-5, 20));

        Assert.Equal(-4.5 / scale, point.X, 9);
        Assert.Equal(-20.5 / scale, point.Y, 9);
    }

    // Placing a pet window

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void OnTheFloorTheFeetLandExactlyOnTheWorkAreaBottom(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);
        foreach (var inset in new[] { 0.0, 2.0, 3.2, 7.75, 13.0 / 3 })
        {
            var placement = space.ToWindow(space.VisibleFrame.MidX, 0, new SizeD(80, 64.4), inset);

            Assert.Equal(placement.FeetInsetPixels, (int)Math.Round(inset * scale, MidpointRounding.AwayFromZero));
            Assert.Equal(area.Bottom, Bottom(placement) - placement.FeetInsetPixels);
        }
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void AboveTheFloorTheFeetAreTheHeightAbove(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);
        foreach (var height in new[] { 1.0, 33.3, 250.5 })
        {
            var placement = space.ToWindow(space.VisibleFrame.MidX, height, new SizeD(80, 64), 4);

            var expected = area.Bottom - (int)Math.Round(height * scale, MidpointRounding.AwayFromZero);
            Assert.Equal(expected, Bottom(placement) - placement.FeetInsetPixels);
        }
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void NegativeOrUnusableHeightsStandOnTheFloor(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);
        foreach (var height in new[] { -40.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            var placement = space.ToWindow(space.VisibleFrame.MidX, height, new SizeD(80, 64), 4);

            Assert.Equal(area.Bottom, Bottom(placement) - placement.FeetInsetPixels);
        }
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void TheWindowIsCentredOnTheCoreXAndSnappedToWholePixels(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);
        var centre = space.VisibleFrame.MidX + 13.37;
        var size = new SizeD(51.3, 47.9);

        var placement = space.ToWindow(centre, 0, size, 0);

        Assert.Equal((int)Math.Round((centre - size.Width / 2) * scale, MidpointRounding.AwayFromZero), placement.Position.X);
        Assert.Equal((int)Math.Round(size.Width * scale, MidpointRounding.AwayFromZero), placement.PixelSize.Width);
        Assert.Equal((int)Math.Round(size.Height * scale, MidpointRounding.AwayFromZero), placement.PixelSize.Height);
        // The DIP size is exactly the whole-pixel size, so Avalonia does not round it to another pixel count.
        Assert.Equal(placement.PixelSize.Width, placement.Size.Width * scale, 9);
        Assert.Equal(placement.PixelSize.Height, placement.Size.Height * scale, 9);
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void APetAtTheEdgeStaysInsideTheWorkArea(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);
        var size = new SizeD(88, 60); // Whole pixels at every scale, so the right edge is exact.

        var left = space.ToWindow(space.VisibleFrame.MinX - 500, 0, size, 0);
        var right = space.ToWindow(space.VisibleFrame.MaxX + 500, 0, size, 0);

        Assert.Equal(area.X, left.Position.X);
        Assert.Equal(area.Right, Right(right));
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void APetWiderThanTheWorkAreaIsCentredOnIt(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);
        var size = new SizeD(space.VisibleFrame.Width + 100, 60);

        var placement = space.ToWindow(space.VisibleFrame.MinX + 3, 0, size, 0);

        var centrePixels = placement.Position.X + placement.PixelSize.Width / 2.0;
        Assert.InRange(centrePixels, area.X + area.Width / 2.0 - 1, area.X + area.Width / 2.0 + 1);
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void SizesAreNeverBelowOnePhysicalPixel(double scale)
    {
        var space = new ScreenSpace(Offset, scale);
        foreach (var size in new[] { new SizeD(0, 0), new SizeD(0.1, 0.2), new SizeD(-5, -5), new SizeD(double.NaN, double.NaN) })
        {
            var placement = space.ToWindow(space.VisibleFrame.MidX, 0, size, 0);

            Assert.Equal(new PixelSize(1, 1), placement.PixelSize);
            Assert.Equal(1 / scale, placement.Size.Width, 9);
        }
    }

    [Fact]
    public void HalfPixelsRoundAwayFromZeroAsOnTheMac()
    {
        var space = new ScreenSpace(Usual, 1);

        var placement = space.ToWindow(100, 0, new SizeD(10.5, 20.5), 2.5);

        Assert.Equal(11, placement.PixelSize.Width);
        Assert.Equal(21, placement.PixelSize.Height);
        Assert.Equal(3, placement.FeetInsetPixels);
        // Left edge 100 - 5.25 = 94.75 rounds to 95.
        Assert.Equal(95, placement.Position.X);
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void PlacingTheFeetAtAPointIsWhatToWindowDoesAfterClamping(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);
        var size = new SizeD(64, 48);

        var direct = space.PlaceFeet(new PointD(space.VisibleFrame.MidX, space.FloorY + 25), size, 3);
        var walking = space.ToWindow(space.VisibleFrame.MidX, 25, size, 3);

        Assert.Equal(walking, direct);
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void ThePlacedFrameInCorePointsIsTheSnappedWindow(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);

        var placement = space.ToWindow(space.VisibleFrame.MidX, 12, new SizeD(70.3, 50.1), 3);

        var frame = placement.Frame;
        Assert.Equal(space.FromPixels(placement.Position).X, frame.MinX, 9);
        Assert.Equal(space.FromPixels(placement.Position).Y, frame.MaxY, 9);
        Assert.Equal(-Bottom(placement) / scale, frame.MinY, 9);
        Assert.Equal(placement.Size.Width, frame.Width, 9);
        Assert.Equal(placement.Size.Height, frame.Height, 9);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AnUnusableScaleIsRefused(double scale)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScreenSpace(Usual, scale));
    }

    [Fact]
    public void AnEmptyWorkAreaIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScreenSpace(new ScreenRect(0, 0, 0, 100), 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScreenSpace(new ScreenRect(0, 0, 100, -1), 1));
    }
}

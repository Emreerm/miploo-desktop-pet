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

    /// <summary>The lowest window row (0 = top) that shows an opaque source row when a canvas of
    /// <paramref name="canvasRows"/> rows, the lowest <paramref name="insetRows"/> transparent and every row above
    /// them opaque, is stretched nearest-neighbour (pixel-centre sampling) over <paramref name="windowRows"/> rows.
    /// Simulated row by row, independently of <see cref="ScreenSpace.InsetPixels"/>.</summary>
    private static int LowestOpaqueWindowRow(int canvasRows, int insetRows, int windowRows)
    {
        for (var row = windowRows - 1; row >= 0; row--)
        {
            var source = (2L * row + 1) * canvasRows / (2L * windowRows);
            if (source <= canvasRows - 1 - insetRows)
            {
                return row;
            }
        }
        return -1;
    }

    /// <summary>Review I1: the inset is what the stretch draws, not a rounded point value. Every canvas height 16..256,
    /// every inset up to half of it, the three sizes, scales 1..2 and both work areas: on the floor the lowest opaque
    /// drawn row is the work area's last row.</summary>
    [Fact]
    public void OnTheFloorTheLowestDrawnOpaqueRowIsTheWorkAreasLastRow()
    {
        var failures = new List<string>();
        foreach (var area in new[] { Offset, Usual })
        {
            foreach (var scale in new[] { 1.0, 1.25, 1.5, 1.75, 2.0 })
            {
                var space = new ScreenSpace(area, scale);
                foreach (var petSize in new[] { PetSize.Small, PetSize.Medium, PetSize.Large })
                {
                    for (var canvas = 16; canvas <= 256; canvas++)
                    {
                        for (var inset = 0; inset <= canvas / 2; inset++)
                        {
                            // The walk content fills the canvas above the inset, so the size setting maps it to points.
                            var pointsPerPixel = petSize.WalkHeightPoints / (canvas - inset);
                            var size = new SizeD(canvas * pointsPerPixel, canvas * pointsPerPixel);
                            var placement = space.ToWindow(space.VisibleFrame.MidX, 0, size, inset, canvas);

                            var lowest = LowestOpaqueWindowRow(canvas, inset, placement.PixelSize.Height);
                            if (placement.Position.Y + lowest != area.Bottom - 1)
                            {
                                failures.Add($"{area} @{scale} {petSize} H={canvas} B={inset}: row {placement.Position.Y + lowest}");
                            }
                        }
                    }
                }
            }
        }

        Assert.Empty(failures.Take(20));
    }

    [Fact]
    public void TheReviewExampleDrawsTheFeetOnTheLastWorkAreaRow()
    {
        // Canvas 64 rows, inset 3, walk content 96 px, Small, 125 %: 53 window rows; 3 · 53 / 64 = 2.48, so the
        // stretch leaves 2 rows under the feet, not Round(3 · 0.8333) = 3.
        var space = new ScreenSpace(Usual, 1.25);
        var pointsPerPixel = 64.0 / 96;

        var placement = space.ToWindow(space.VisibleFrame.MidX, 0, new SizeD(64 * pointsPerPixel, 64 * pointsPerPixel), 3, 64);

        Assert.Equal(53, placement.PixelSize.Height);
        Assert.Equal(2, placement.FeetInsetPixels);
        Assert.Equal(Usual.Bottom, Bottom(placement) - placement.FeetInsetPixels);
    }

    [Theory]
    [InlineData(3, 64, 53, 2)]
    [InlineData(0, 64, 53, 0)]
    [InlineData(1, 2, 3, 2)] // 1 · 3 / 2 = 1.5 is an exact tie: window row 1 samples source row 1 (transparent).
    [InlineData(5, 4, 8, 8)] // An inset beyond the canvas counts as the whole canvas.
    [InlineData(-1, 10, 10, 0)]
    [InlineData(2, 0, 10, 0)]
    [InlineData(2, 10, 0, 0)]
    public void InsetPixelsFollowTheNearestNeighbourStretch(int insetRows, int canvasRows, int windowRows, int expected)
    {
        Assert.Equal(expected, ScreenSpace.InsetPixels(insetRows, canvasRows, windowRows));
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void AboveTheFloorTheFeetAreTheHeightAbove(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);
        foreach (var height in new[] { 1.0, 33.3, 250.5 })
        {
            var placement = space.ToWindow(space.VisibleFrame.MidX, height, new SizeD(80, 64), 4, 32);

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
            var placement = space.ToWindow(space.VisibleFrame.MidX, height, new SizeD(80, 64), 4, 32);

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

        var placement = space.ToWindow(centre, 0, size, 0, 32);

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

        var left = space.ToWindow(space.VisibleFrame.MinX - 500, 0, size, 0, 32);
        var right = space.ToWindow(space.VisibleFrame.MaxX + 500, 0, size, 0, 32);

        Assert.Equal(area.X, left.Position.X);
        Assert.Equal(area.Right, Right(right));
    }

    /// <summary>Review I2: the left edge and the width are rounded separately, so without the clamp a width ending in
    /// .5 px (2560 px at 125 %, 50 pt: 2498 + 63 = 2561) would stick a pixel past the right edge.</summary>
    [Fact]
    public void AtEitherEndOfTheWalkTheWindowNeverLeavesTheWorkArea()
    {
        var failures = new List<string>();
        foreach (var area in new[] { Offset, Usual, new ScreenRect(37, 11, 1283, 700) })
        {
            foreach (var scale in new[] { 1.0, 1.25, 1.5, 1.75, 2.0 })
            {
                var space = new ScreenSpace(area, scale);
                for (var width = 1.0; width <= 400; width += 0.5)
                {
                    var size = new SizeD(width, 50);
                    foreach (var centre in new[] { space.MinX(width), space.MaxX(width), space.MinX(width) - 500, space.MaxX(width) + 500 })
                    {
                        var placement = space.ToWindow(centre, 0, size, 0, 25);
                        if (placement.Position.X < area.X || Right(placement) > area.Right)
                        {
                            failures.Add($"{area} @{scale} w={width} x={centre}: {placement.Position.X}..{Right(placement)}");
                        }
                    }
                    Assert.Equal(area.X, space.ToWindow(space.MinX(width), 0, size, 0, 25).Position.X);
                    Assert.Equal(area.Right, Right(space.ToWindow(space.MaxX(width), 0, size, 0, 25)));
                }
            }
        }

        Assert.Empty(failures.Take(20));
    }

    [Fact]
    public void TheReviewExampleStaysInsideTheRightEdge()
    {
        var space = new ScreenSpace(Usual, 1.25);

        var placement = space.ToWindow(space.MaxX(50), 0, new SizeD(50, 50), 0, 25);

        Assert.Equal(63, placement.PixelSize.Width);
        Assert.Equal(Usual.Right, Right(placement));
    }

    [Fact]
    public void AHeldPetIsNotClampedToTheWorkArea()
    {
        var space = new ScreenSpace(Usual, 1);

        var placement = space.PlaceFeet(new PointD(space.VisibleFrame.MaxX + 100, space.FloorY + 10), new SizeD(40, 40), 0, 20);

        Assert.Equal(Usual.Right + 80, placement.Position.X);
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void APetWiderThanTheWorkAreaIsCentredOnIt(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);
        var size = new SizeD(space.VisibleFrame.Width + 100, 60);

        var placement = space.ToWindow(space.VisibleFrame.MinX + 3, 0, size, 0, 32);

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
            var placement = space.ToWindow(space.VisibleFrame.MidX, 0, size, 0, 32);

            Assert.Equal(new PixelSize(1, 1), placement.PixelSize);
            Assert.Equal(1 / scale, placement.Size.Width, 9);
        }
    }

    [Fact]
    public void HalfPixelsRoundAwayFromZeroAsOnTheMac()
    {
        var space = new ScreenSpace(Usual, 1);

        // 20.5 rows high on a 41-row canvas with 5 inset rows: 21 window rows, 5 · 21 / 41 = 2.56, so 3.
        var placement = space.ToWindow(100, 0, new SizeD(10.5, 20.5), 5, 41);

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

        var direct = space.PlaceFeet(new PointD(space.VisibleFrame.MidX, space.FloorY + 25), size, 3, 24);
        var walking = space.ToWindow(space.VisibleFrame.MidX, 25, size, 3, 24);

        Assert.Equal(walking, direct);
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void ThePlacedFrameInCorePointsIsTheSnappedWindow(double scale, ScreenRect area)
    {
        var space = new ScreenSpace(area, scale);

        var placement = space.ToWindow(space.VisibleFrame.MidX, 12, new SizeD(70.3, 50.1), 3, 25);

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

using Avalonia;
using Miploo.App.Shell;
using Miploo.Core;
using ScreenRect = Avalonia.PixelRect;

namespace Miploo.App.Tests;

/// <summary>The members <see cref="PetController"/> added to <see cref="ScreenSpace"/>.</summary>
public sealed class ScreenSpaceMoveTests
{
    public static TheoryData<double> Scales => [1.0, 1.25, 1.5, 2.0];

    private static readonly ScreenRect Offset = new(-1824, 48, 1824, 1032);

    [Theory]
    [MemberData(nameof(Scales))]
    public void MoveToKeepsThePixelSizeAndPutsTheBottomCentreOnThePoint(double scale)
    {
        var space = new ScreenSpace(Offset, scale);
        var window = space.ToWindow(-900, 0, new SizeD(77.3, 51.1), insetRows: 2, canvasRows: 16);
        var target = new PointD((-1500 + window.PixelSize.Width / 2.0) / scale, -700 / scale);

        var moved = space.MoveTo(window, target);

        Assert.Equal(window.PixelSize, moved.PixelSize);
        Assert.Equal(window.FeetInsetPixels, moved.FeetInsetPixels);
        Assert.Equal(new PixelPoint(-1500, 700 - window.PixelSize.Height), moved.Position);
        Assert.Equal(moved.PixelSize.Width / scale, moved.Size.Width, 9);
        Assert.Equal(-700 / scale, moved.Frame.MinY, 9);
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void TheFeetOfAWindowOnTheFloorAreOnTheFloor(double scale)
    {
        var space = new ScreenSpace(Offset, scale);
        var window = space.ToWindow(-900, 0, new SizeD(77.3, 51.1), insetRows: 2, canvasRows: 16);

        var feet = space.FeetOf(window);

        Assert.Equal(space.FloorY, feet.Y, 9);
        Assert.Equal(window.Frame.MidX, feet.X);
        // Placing a window at its own feet gives the same window: a held pet does not drift.
        Assert.Equal(window, space.PlaceFeet(feet, new SizeD(77.3, 51.1), 2, 16));
    }

    [Fact]
    public void AHitRectBecomesWindowRelativePixelsClippedToTheWindow()
    {
        var space = new ScreenSpace(new ScreenRect(0, 0, 1000, 800), 2);
        var window = space.PlaceFeet(new PointD(100, -400), new SizeD(40, 30), 0, 10);
        // Window: x 80..120 points (160..240 px), y -400..-370 points (top px 740, bottom px 800).

        var inside = space.ToWindowPixels(new RectD(85, -395, 10, 5), window);
        var overhanging = space.ToWindowPixels(new RectD(70, -380, 20, 50), window);

        Assert.Equal(new PixelPoint(160, 740), window.Position);
        Assert.Equal(new ScreenRect(10, 40, 20, 10), inside);
        Assert.Equal(new ScreenRect(0, 0, 20, 20), overhanging);
        Assert.Equal(default, space.ToWindowPixels(RectD.Zero, window));
        Assert.Equal(default, space.ToWindowPixels(new RectD(500, -395, 10, 5), window));
    }
}

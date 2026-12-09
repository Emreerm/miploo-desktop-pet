using Avalonia;
using Miploo.App.Shell.Tour;

namespace Miploo.App.Tests.Tour;

/// <summary>Where the card opens: a pure function of the work area, the taskbar's edge, the tray icon's rectangle (or
/// unknown) and the card's size. The Mac's rule (TourCard.swift rebuild: centred on the paw, 8 points from the visible
/// frame's sides, 2 points from the paw, tail at the paw) turned to whichever edge the taskbar is on; unknown is the
/// tray corner, the Mac's fallback place (fallbackAnchor: 120 points in from the end, a 24 × 22 point icon).</summary>
public sealed class TourCardPlacementTests
{
    private static readonly PixelRect Screen = new(0, 0, 1920, 1080);

    // The card's body in card pixels, as the Mac's English layout gives it.
    private const int Columns = 172;
    private const int Rows = 144;

    private static PixelRect Work(TaskbarEdge edge, int bar = 48) => edge switch
    {
        TaskbarEdge.Bottom => new PixelRect(0, 0, 1920, 1080 - bar),
        TaskbarEdge.Top => new PixelRect(0, bar, 1920, 1080 - bar),
        TaskbarEdge.Left => new PixelRect(bar, 0, 1920 - bar, 1080),
        _ => new PixelRect(0, 0, 1920 - bar, 1080),
    };

    private static TailSide Toward(TaskbarEdge edge) => edge switch
    {
        TaskbarEdge.Bottom => TailSide.Bottom,
        TaskbarEdge.Top => TailSide.Top,
        TaskbarEdge.Left => TailSide.Left,
        _ => TailSide.Right,
    };

    /// <summary>A tray icon in the taskbar, <paramref name="from"/> pixels from the tray's end.</summary>
    private static PixelRect Icon(TaskbarEdge edge, int from = 300) => edge switch
    {
        TaskbarEdge.Bottom => new PixelRect(1920 - from, 1040, 24, 32),
        TaskbarEdge.Top => new PixelRect(1920 - from, 8, 24, 32),
        TaskbarEdge.Left => new PixelRect(8, 1080 - from, 32, 24),
        _ => new PixelRect(1880, 1080 - from, 32, 24),
    };

    private static PixelRect CardRect(CardPlacement placement, int unit)
    {
        var vertical = placement.Tail.Side is TailSide.Top or TailSide.Bottom;
        var columns = Columns + (vertical ? 0 : TourCardPlacement.TailDepth);
        var rows = Rows + (vertical ? TourCardPlacement.TailDepth : 0);
        return new PixelRect(placement.Position, new PixelSize(columns * unit, rows * unit));
    }

    // The taskbar's edge

    [Theory]
    [InlineData(TaskbarEdge.Bottom)]
    [InlineData(TaskbarEdge.Top)]
    [InlineData(TaskbarEdge.Left)]
    [InlineData(TaskbarEdge.Right)]
    public void TheTaskbarIsAtTheEdgeTheWorkAreaLeavesFree(TaskbarEdge edge)
    {
        Assert.Equal(edge, TourCardPlacement.EdgeOf(Screen, Work(edge)));
    }

    [Fact]
    public void AnAutoHiddenTaskbarCountsAsAtTheBottom()
    {
        Assert.Equal(TaskbarEdge.Bottom, TourCardPlacement.EdgeOf(Screen, Screen));
        // Shrunk on two sides (another app bar): the wider strip is the taskbar.
        Assert.Equal(TaskbarEdge.Left, TourCardPlacement.EdgeOf(Screen, new PixelRect(60, 0, 1860, 1050)));
    }

    // Placement

    [Fact]
    public void UnderAnIconInABottomTaskbarTheCardSitsAboveItWithTheTailAtTheIcon()
    {
        var placement = TourCardPlacement.Place(Work(TaskbarEdge.Bottom), TaskbarEdge.Bottom,
            new PixelRect(1600, 1040, 24, 32), Columns, Rows, unit: 2);

        // Centred on the icon (1612 − 172), 2 points above the work area's bottom (min(1040 − 2, 1032) = 1032).
        Assert.Equal(new PixelPoint(1440, 1032 - 300), placement.Position);
        Assert.Equal(new CardTail(TailSide.Bottom, 86), placement.Tail);
    }

    [Fact]
    public void NearTheEndTheCardStopsEightPointsFromTheSideAndTheTailFollowsTheIcon()
    {
        var placement = TourCardPlacement.Place(Work(TaskbarEdge.Bottom), TaskbarEdge.Bottom,
            new PixelRect(1890, 1040, 24, 32), Columns, Rows, unit: 3);

        // 1920 − 516 − 8 × 1.5 = 1392; the tail at (1902 − 1392) / 3 = 170 (the art clamps it off the corner).
        Assert.Equal(1392, placement.Position.X);
        Assert.Equal(new CardTail(TailSide.Bottom, 170), placement.Tail);
    }

    [Fact]
    public void InARightTaskbarTheCardIsLeftOfTheIconWithTheTailAtItsMiddle()
    {
        var placement = TourCardPlacement.Place(Work(TaskbarEdge.Right), TaskbarEdge.Right,
            new PixelRect(1880, 500, 32, 24), Columns, Rows, unit: 2);

        // Right edge at min(1880 − 2, 1872) = 1872, card 356 wide; centred on 512 vertically (512 − 144 = 368).
        Assert.Equal(new PixelPoint(1872 - 356, 368), placement.Position);
        Assert.Equal(new CardTail(TailSide.Right, 72), placement.Tail);
    }

    [Fact]
    public void AnUnknownIconIsTheTrayCorner()
    {
        foreach (var edge in new[] { TaskbarEdge.Bottom, TaskbarEdge.Top, TaskbarEdge.Left, TaskbarEdge.Right })
        {
            var work = Work(edge);
            var corner = TourCardPlacement.TrayCorner(work, edge, unit: 3);
            Assert.Equal(TourCardPlacement.Place(work, edge, corner, Columns, Rows, 3),
                TourCardPlacement.Place(work, edge, null, Columns, Rows, 3));
        }
    }

    [Theory]
    [InlineData(TaskbarEdge.Bottom, 2, 1800, 1032, 24, 22)]
    [InlineData(TaskbarEdge.Top, 2, 1800, 26, 24, 22)]
    [InlineData(TaskbarEdge.Right, 3, 1872, 900, 33, 36)]
    [InlineData(TaskbarEdge.Left, 3, 15, 900, 33, 36)]
    public void TheTrayCornerIsTheMacsFallbackTurnedToTheEdge(TaskbarEdge edge, int unit, int x, int y, int width,
                                                               int height)
    {
        // 120 points in from the tray's end (the right end of a horizontal taskbar, the bottom of a vertical one),
        // a 24 × 22 point icon (22 × 24 turned) just outside the work area. A point is unit / 2 pixels.
        var corner = TourCardPlacement.TrayCorner(Work(edge), edge, unit);
        Assert.Equal(new PixelRect(x, y, width, height), corner);
    }

    public static TheoryData<TaskbarEdge, int, bool> Matrix()
    {
        var data = new TheoryData<TaskbarEdge, int, bool>();
        foreach (var edge in new[] { TaskbarEdge.Bottom, TaskbarEdge.Top, TaskbarEdge.Left, TaskbarEdge.Right })
        {
            // 100 %, 150 % and 250 %: a card pixel is round-half-up(2 × scale) device pixels.
            foreach (var unit in new[] { 2, 3, 5 })
            {
                data.Add(edge, unit, true);
                data.Add(edge, unit, false);
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void TheCardIsInsideTheWorkAreaWithItsTailTowardTheTaskbarAndAtTheIcon(TaskbarEdge edge, int unit,
                                                                                bool known)
    {
        // A large monitor for the largest scale, so the card fits.
        var screen = new PixelRect(0, 0, 3840, 2160);
        var bar = 24 * unit;
        var work = edge switch
        {
            TaskbarEdge.Bottom => new PixelRect(0, 0, 3840, 2160 - bar),
            TaskbarEdge.Top => new PixelRect(0, bar, 3840, 2160 - bar),
            TaskbarEdge.Left => new PixelRect(bar, 0, 3840 - bar, 2160),
            _ => new PixelRect(0, 0, 3840 - bar, 2160),
        };
        Assert.Equal(edge, TourCardPlacement.EdgeOf(screen, work));
        var icon = known
            ? edge is TaskbarEdge.Bottom or TaskbarEdge.Top
                ? new PixelRect(2000, edge == TaskbarEdge.Bottom ? 2160 - bar + 4 : 4, 12 * unit, 16 * unit)
                : new PixelRect(edge == TaskbarEdge.Right ? 3840 - bar + 4 : 4, 1500, 16 * unit, 12 * unit)
            : (PixelRect?)null;
        var aim = icon ?? TourCardPlacement.TrayCorner(work, edge, unit);

        var placement = TourCardPlacement.Place(work, edge, icon, Columns, Rows, unit);
        var card = CardRect(placement, unit);

        Assert.True(work.Contains(card), $"{card} is not inside {work}");
        Assert.Equal(Toward(edge), placement.Tail.Side);
        // The tail's column (or row) is the icon's middle, to within one card pixel, and the card is 2 points away.
        var gap = unit;
        switch (edge)
        {
            case TaskbarEdge.Bottom:
                Assert.InRange(card.X + placement.Tail.At * unit, aim.Center.X - unit, aim.Center.X);
                Assert.Equal(Math.Min(aim.Y - gap, work.Bottom), card.Bottom);
                break;
            case TaskbarEdge.Top:
                Assert.InRange(card.X + placement.Tail.At * unit, aim.Center.X - unit, aim.Center.X);
                Assert.Equal(Math.Max(aim.Bottom + gap, work.Y), card.Y);
                break;
            case TaskbarEdge.Right:
                Assert.InRange(card.Y + placement.Tail.At * unit, aim.Center.Y - unit, aim.Center.Y);
                Assert.Equal(Math.Min(aim.X - gap, work.Right), card.Right);
                break;
            default:
                Assert.InRange(card.Y + placement.Tail.At * unit, aim.Center.Y - unit, aim.Center.Y);
                Assert.Equal(Math.Max(aim.Right + gap, work.X), card.X);
                break;
        }
    }

    [Theory]
    [InlineData(TaskbarEdge.Bottom)]
    [InlineData(TaskbarEdge.Top)]
    [InlineData(TaskbarEdge.Left)]
    [InlineData(TaskbarEdge.Right)]
    public void AnIconFarOutsideTheWorkAreaStillLeavesTheCardInsideIt(TaskbarEdge edge)
    {
        // An icon on another monitor, or a stale rectangle: the card is clamped into the work area all the same.
        var placement = TourCardPlacement.Place(Work(edge), edge, new PixelRect(-5000, 9000, 20, 20), Columns, Rows, 2);

        Assert.True(Work(edge).Contains(CardRect(placement, 2)));
    }

    [Fact]
    public void AWorkAreaPastTheScreenLeavesNoStripAndCountsAsBottom()
    {
        // The work area reaches past the screen's bottom (a stale value): no strip is free, so the usual bottom.
        Assert.Equal(TaskbarEdge.Bottom, TourCardPlacement.EdgeOf(Screen, new PixelRect(0, 0, 1920, 1100)));
    }

    [Fact]
    public void TheTailsTipIsRoundedDownToACardPixel()
    {
        // The icon's middle at 1613.5; x = 1613.5 − 172 = 1441.5, rounded to 1442; (1613.5 − 1442) / 2 = 85.75 → 85.
        var placement = TourCardPlacement.Place(Work(TaskbarEdge.Bottom), TaskbarEdge.Bottom,
            new PixelRect(1601, 1040, 25, 32), Columns, Rows, unit: 2);

        Assert.Equal(1442, placement.Position.X);
        Assert.Equal(new CardTail(TailSide.Bottom, 85), placement.Tail);
    }

    [Theory]
    [InlineData(1.0, 2)]
    [InlineData(1.1, 2)]
    [InlineData(1.25, 3)]
    [InlineData(1.5, 3)]
    [InlineData(2.0, 4)]
    [InlineData(3.0, 6)]
    [InlineData(4.0, 6)]
    public void ACardPixelIsTheSpeechBubblesPixel(double scaling, int unit)
    {
        Assert.Equal(unit, TourCardPlacement.UnitFor(scaling));
    }
}

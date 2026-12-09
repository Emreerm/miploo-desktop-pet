using Avalonia;

namespace Miploo.App.Shell.Tour;

/// <summary>The screen edge the taskbar (and so the tray icon) is on.</summary>
public enum TaskbarEdge
{
    Bottom,
    Top,
    Left,
    Right,
}

/// <summary>The side of the card its tail sticks out of; the Mac's card has it at the top only.</summary>
public enum TailSide
{
    Top,
    Bottom,
    Left,
    Right,
}

/// <summary>A card's tail: its side, and its tip <paramref name="At"/> card pixels along that side from the card's left
/// (top and bottom) or top (left and right) edge. The art keeps the tip off the corners.</summary>
public readonly record struct CardTail(TailSide Side, int At);

/// <summary>Where the card window goes (its top-left corner, physical pixels) and where its tail points.</summary>
public readonly record struct CardPlacement(PixelPoint Position, CardTail Tail);

/// <summary>The screen the card opens on: its bounds and work area in physical pixels, and its scale.</summary>
public readonly record struct CardScreen(PixelRect Bounds, PixelRect WorkArea, double Scaling);

/// <summary>Where the tour card opens (Swift <c>TourCard.rebuild</c>, TourCard.swift:84-103, turned to the taskbar's
/// edge): a pure function of the work area, the taskbar's edge, the tray icon's rectangle (or unknown) and the card's
/// size.</summary>
/// <remarks>
/// <para>The Mac's rule, along the taskbar: the card is centred on the paw, but at least 8 points from the work area's
/// sides; across it: 2 points from the paw, never past the work area's edge; the tail's tip at the paw's middle,
/// rounded down to a card pixel. Windows turns the rule to the edge the taskbar is on, so the tail always points at the
/// taskbar (down for the usual bottom taskbar).</para>
/// <para>Unknown icon: the tray corner (<see cref="TrayCorner"/>), the Mac's fallback place (120 points in from the
/// end where the paw usually is, a 24 × 22 point icon). Windows only: an icon rectangle anywhere (another monitor, a
/// stale value) still leaves the card inside the work area, clamped on both axes.</para>
/// <para>A point is <c>unit / 2</c> physical pixels: a card pixel is two points on the Mac and <c>unit</c> device
/// pixels here (<see cref="UnitFor"/>).</para>
/// </remarks>
public static class TourCardPlacement
{
    /// <summary>Card pixels the tail adds outside the body (Swift <c>TourCardArt.tailHeight</c>).</summary>
    public const int TailDepth = 6;

    /// <summary>Points between the card and the work area's sides (Swift <c>visible.minX + 8</c>).</summary>
    private const double Margin = 8;

    /// <summary>Points between the card and the icon (Swift <c>target.minY - 2</c>).</summary>
    private const double Gap = 2;

    /// <summary>The Mac's fallback icon: 120 points in from the end, 24 × 22 points (Swift <c>fallbackAnchor</c>).
    /// </summary>
    private const double FallbackInset = 120;
    private const double FallbackLength = 24;
    private const double FallbackDepth = 22;

    /// <summary>Device pixels per card pixel at <paramref name="scaling"/>: as a medium pet's speech bubble pixel
    /// (<see cref="BubblePlacement.PixelsPerBubblePixel"/>), two points rounded half up, 1 to 6. The card is not a
    /// pet's bubble and does not follow the Pet Size (issue #61 sizes only the speech bubbles).</summary>
    public static int UnitFor(double scaling) => BubblePlacement.PixelsPerBubblePixel(scaling, PetSize.Medium);

    /// <summary>The edge the taskbar is on: the side the work area leaves the widest strip free on; the bottom when it
    /// leaves none (an auto-hidden taskbar), as is usual.</summary>
    public static TaskbarEdge EdgeOf(PixelRect screen, PixelRect workArea)
    {
        var strips = new (TaskbarEdge Edge, int Width)[]
        {
            (TaskbarEdge.Bottom, screen.Bottom - workArea.Bottom),
            (TaskbarEdge.Top, workArea.Y - screen.Y),
            (TaskbarEdge.Left, workArea.X - screen.X),
            (TaskbarEdge.Right, screen.Right - workArea.Right),
        };
        var widest = strips.MaxBy(strip => strip.Width);
        return widest.Width > 0 ? widest.Edge : TaskbarEdge.Bottom;
    }

    /// <summary>Where the tray icon usually is when its place is unknown: the Mac's fallback (120 points in from the
    /// end, a 24 × 22 point icon) at the tray's end of the taskbar (the right of a horizontal one, the bottom of a
    /// vertical one), just outside the work area.</summary>
    public static PixelRect TrayCorner(PixelRect workArea, TaskbarEdge edge, int unit)
    {
        var point = unit / 2.0;
        int Px(double points) => (int)Math.Round(points * point, MidpointRounding.AwayFromZero);
        var inset = Px(FallbackInset);
        var length = Px(FallbackLength);
        var depth = Px(FallbackDepth);
        return edge switch
        {
            TaskbarEdge.Bottom => new PixelRect(workArea.Right - inset, workArea.Bottom, length, depth),
            TaskbarEdge.Top => new PixelRect(workArea.Right - inset, workArea.Y - depth, length, depth),
            TaskbarEdge.Right => new PixelRect(workArea.Right, workArea.Bottom - inset, depth, length),
            _ => new PixelRect(workArea.X - depth, workArea.Bottom - inset, depth, length),
        };
    }

    /// <summary>The card's place for a body of <paramref name="bodyColumns"/> × <paramref name="bodyRows"/> card pixels
    /// at <paramref name="unit"/> device pixels each; the tail adds <see cref="TailDepth"/> toward the taskbar.</summary>
    public static CardPlacement Place(PixelRect workArea, TaskbarEdge edge, PixelRect? icon, int bodyColumns,
                                      int bodyRows, int unit)
    {
        unit = Math.Max(unit, 1);
        var anchor = icon ?? TrayCorner(workArea, edge, unit);
        var point = unit / 2.0;
        var margin = Margin * point;
        var gap = Gap * point;
        var vertical = edge is TaskbarEdge.Bottom or TaskbarEdge.Top;
        var width = (bodyColumns + (vertical ? 0 : TailDepth)) * unit;
        var height = (bodyRows + (vertical ? TailDepth : 0)) * unit;
        var middleX = anchor.X + anchor.Width / 2.0;
        var middleY = anchor.Y + anchor.Height / 2.0;
        if (vertical)
        {
            var x = Round(Math.Min(Math.Max(middleX - width / 2.0, workArea.X + margin), workArea.Right - width - margin));
            // The Mac's min(paw.minY − 2, visible.maxY) and its mirror are the clamp's ends.
            var y = Clamp(edge == TaskbarEdge.Bottom ? Round(anchor.Y - gap) - height : Round(anchor.Bottom + gap),
                workArea.Y, workArea.Bottom - height);
            var side = edge == TaskbarEdge.Bottom ? TailSide.Bottom : TailSide.Top;
            return new CardPlacement(new PixelPoint(x, y), new CardTail(side, Floor((middleX - x) / unit)));
        }
        else
        {
            var y = Round(Math.Min(Math.Max(middleY - height / 2.0, workArea.Y + margin), workArea.Bottom - height - margin));
            var x = Clamp(edge == TaskbarEdge.Right ? Round(anchor.X - gap) - width : Round(anchor.Right + gap),
                workArea.X, workArea.Right - width);
            var side = edge == TaskbarEdge.Right ? TailSide.Right : TailSide.Left;
            return new CardPlacement(new PixelPoint(x, y), new CardTail(side, Floor((middleY - y) / unit)));
        }
    }

    /// <summary>Into <paramref name="low"/> … <paramref name="high"/>; the low end when the range is empty (a card
    /// larger than the work area keeps its top or left edge on it).</summary>
    private static int Clamp(int value, int low, int high) => Math.Max(Math.Min(value, high), low);

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    private static int Floor(double value) => (int)Math.Floor(value);
}

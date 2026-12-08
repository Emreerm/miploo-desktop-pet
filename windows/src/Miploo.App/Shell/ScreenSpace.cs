using Miploo.Core;
using DipSize = Avalonia.Size;
using ScreenPixelPoint = Avalonia.PixelPoint;
using ScreenPixelRect = Avalonia.PixelRect;
using ScreenPixelSize = Avalonia.PixelSize;

namespace Miploo.App.Shell;

/// <summary>Where a pet window goes, in what Avalonia needs: <see cref="Position"/> for <c>Window.Position</c>
/// (physical pixels) and <see cref="Size"/> for <c>Width</c>/<c>Height</c> (DIPs, exactly
/// <see cref="PixelSize"/> divided by the scale).</summary>
/// <param name="Position">Top-left corner in physical screen pixels.</param>
/// <param name="PixelSize">Width and height in physical pixels, each at least 1.</param>
/// <param name="Size">The same size in DIPs.</param>
/// <param name="FeetInsetPixels">Physical pixels from the window's bottom edge up to the feet line (the drawn
/// pet's lowest opaque row).</param>
/// <param name="Frame">The snapped window in core points (x right, y up), for hit testing.</param>
public readonly record struct WindowPlacement(
    ScreenPixelPoint Position,
    ScreenPixelSize PixelSize,
    DipSize Size,
    int FeetInsetPixels,
    RectD Frame);

/// <summary>The only place that converts between the core's coordinates and Windows screen pixels.</summary>
/// <remarks>
/// <para><b>Core coordinates</b> (what <c>BehaviorEngine</c>, <c>DragRules</c> and the other core rules speak): points
/// (= Avalonia DIPs), x to the right, y UP. A point is a physical pixel coordinate divided by <see cref="Scale"/>,
/// with y negated: <c>x = px / scale</c>, <c>y = -py / scale</c>. The origin is the virtual screen's pixel origin
/// (the top-left of the primary monitor), not the work area, so a stored x stays valid when the taskbar moves or
/// changes size (the Mac's global point space behaves the same way). Pixel coordinates name pixel corners: pixel
/// (px, py) covers [px, px+1) x [py, py+1).</para>
/// <para><b>Engine values</b>: <c>snapshot.x</c> is the pet's horizontal CENTRE in core x; <c>snapshot.height</c> is
/// how far the feet are ABOVE the floor, in points. The floor is <see cref="FloorY"/>, the bottom edge of the work
/// area (above the taskbar wherever it is docked; the bottom of the monitor when it is on another edge or
/// auto-hidden).</para>
/// <para><b>One scale</b>: the primary monitor's. Pets walk only on the primary monitor. Points on other monitors
/// (a pet dragged across) are converted with this same scale, which is exact only where the monitors share it.</para>
/// <para><b>Snapping</b> (Swift <c>PetController.alignedFrame</c> rounds origin and size to <c>1/backingScale</c>,
/// at least 1 pt): here the window's left edge, width, height, the feet line and the bottom inset are each rounded
/// to whole physical pixels, half away from zero like Swift's <c>rounded()</c>; width and height are at least one
/// physical pixel. The left edge and the feet line are rounded as distances from the work area's left and bottom
/// edges (whole pixels), so the result does not depend on where the work area sits. The window is anchored at its feet line, not at its bottom edge: the bottom edge is the rounded
/// feet line plus the rounded inset, so a pet on the floor has its feet line exactly on the work area's bottom
/// edge at every scale. The Mac rounds the bottom edge <c>floor - inset + height</c> as one value; done that way at
/// 125 % or 150 % the feet could end up a pixel above or below the taskbar edge.</para>
/// </remarks>
public sealed class ScreenSpace
{
    /// <param name="workArea">The primary monitor's work area in physical pixels (Avalonia
    /// <c>Screen.WorkingArea</c>).</param>
    /// <param name="scale">Physical pixels per DIP on that monitor (Avalonia <c>Screen.Scaling</c>: 1, 1.25, 1.5,
    /// 2, ...).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scale"/> is not finite and positive, or the
    /// work area is empty.</exception>
    public ScreenSpace(ScreenPixelRect workArea, double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The display scale must be finite and positive.");
        }
        if (workArea.Width <= 0 || workArea.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(workArea), workArea, "The work area is empty.");
        }
        WorkArea = workArea;
        Scale = scale;
        VisibleFrame = new RectD(workArea.X / scale, -(workArea.Y + workArea.Height) / scale,
            workArea.Width / scale, workArea.Height / scale);
    }

    public ScreenPixelRect WorkArea { get; }

    public double Scale { get; }

    /// <summary>The work area in core points (the Mac's <c>visibleFrame</c>): <c>MinY</c> is the floor, <c>MaxY</c>
    /// the work area's top edge.</summary>
    public RectD VisibleFrame { get; }

    /// <summary>The floor's core y: the work area's bottom edge (Swift <c>visible.minY</c>).</summary>
    public double FloorY => VisibleFrame.MinY;

    /// <summary>Smallest centre x that keeps a pet <paramref name="width"/> points wide inside the work area
    /// (Swift <c>visible.minX + width / 2</c>).</summary>
    public double MinX(double width) => VisibleFrame.MinX + width / 2;

    /// <summary>Largest such centre x (Swift <c>visible.maxX - width / 2</c>).</summary>
    public double MaxX(double width) => VisibleFrame.MaxX - width / 2;

    /// <summary>Swift <c>width &lt; visible.width</c>: only then does the engine tick and the window follow the
    /// engine's x; a wider pet is centred on the work area.</summary>
    public bool FitsWidth(double width) => width < VisibleFrame.Width;

    /// <summary>A physical pixel's top-left corner in core points.</summary>
    public PointD FromPixels(ScreenPixelPoint pixel) => new(pixel.X / Scale, -pixel.Y / Scale);

    /// <summary>The middle of a physical pixel in core points: where the cursor on that pixel is, for hit tests
    /// (inside a rect exactly when the pixel is drawn inside it).</summary>
    public PointD CursorPoint(ScreenPixelPoint pixel) => new((pixel.X + 0.5) / Scale, -(pixel.Y + 0.5) / Scale);

    /// <summary>The physical pixel corner nearest to <paramref name="point"/>; inverse of
    /// <see cref="FromPixels"/>.</summary>
    public ScreenPixelPoint ToPixels(PointD point) => new(Round(point.X * Scale), Round(-point.Y * Scale));

    /// <summary>The walking layout of Swift <c>PetController.update</c>: a frame of <paramref name="size"/> centred on
    /// <paramref name="centreX"/> but kept inside the work area (centred on it when wider, see
    /// <see cref="FitsWidth"/>), its feet <paramref name="feetHeight"/> points above the floor (a negative or
    /// unusable height stands on the floor), drawn with <paramref name="bottomInset"/> transparent points below the
    /// feet.</summary>
    public WindowPlacement ToWindow(double centreX, double feetHeight, SizeD size, double bottomInset)
    {
        var width = Usable(size.Width);
        var originX = FitsWidth(width)
            ? Math.Clamp(Usable(centreX, VisibleFrame.MidX) - width / 2, VisibleFrame.MinX, VisibleFrame.MaxX - width)
            : VisibleFrame.MidX - width / 2;
        var height = double.IsFinite(feetHeight) ? Math.Max(feetHeight, 0) : 0;
        return PlaceFeet(new PointD(originX + width / 2, FloorY + height), size, bottomInset);
    }

    /// <summary>A frame of <paramref name="size"/> whose feet line's middle is at <paramref name="feet"/> (core
    /// points), with no clamping: for a pet held by the cursor (Swift <c>layoutDragged</c>). Snapped as described
    /// on the class.</summary>
    public WindowPlacement PlaceFeet(PointD feet, SizeD size, double bottomInset)
    {
        var widthPx = Math.Max(Round(Usable(size.Width) * Scale), 1);
        var heightPx = Math.Max(Round(Usable(size.Height) * Scale), 1);
        var insetPx = Round(Usable(bottomInset) * Scale);
        // Measured from the work area's left and bottom edges (whole pixels), so rounding does not depend on where
        // the work area sits on the virtual screen and a pet at an edge or on the floor lands on it exactly.
        var left = Usable(feet.X, VisibleFrame.MidX) - Usable(size.Width) / 2;
        var leftPx = WorkArea.X + Round((left - VisibleFrame.MinX) * Scale);
        var feetPx = WorkArea.Bottom - Round((Usable(feet.Y, FloorY) - FloorY) * Scale);
        var bottomPx = feetPx + insetPx;
        var topPx = bottomPx - heightPx;
        var frame = new RectD(leftPx / Scale, -bottomPx / Scale, widthPx / Scale, heightPx / Scale);
        return new WindowPlacement(new ScreenPixelPoint(leftPx, topPx), new ScreenPixelSize(widthPx, heightPx),
            new DipSize(widthPx / Scale, heightPx / Scale), insetPx, frame);
    }

    /// <summary>Half away from zero (Swift <c>rounded()</c>), kept well inside <see cref="int"/> so later sums cannot
    /// overflow; NaN becomes 0.</summary>
    private static int Round(double value)
    {
        const double limit = int.MaxValue / 4;
        if (double.IsNaN(value))
        {
            return 0;
        }
        return (int)Math.Round(Math.Clamp(value, -limit, limit), MidpointRounding.AwayFromZero);
    }

    /// <summary>A length that is finite and not negative; anything else is 0.</summary>
    private static double Usable(double length) => double.IsFinite(length) && length > 0 ? length : 0;

    private static double Usable(double coordinate, double fallback) => double.IsFinite(coordinate) ? coordinate : fallback;
}

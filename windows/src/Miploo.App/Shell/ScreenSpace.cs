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
/// <param name="FeetInsetPixels">Window rows below the lowest opaque drawn row, as the nearest-neighbour stretch
/// draws it (<see cref="ScreenSpace.InsetPixels"/>): the feet line is this far above the bottom edge.</param>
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
/// at least 1 pt): here the window's left edge, width, height and the feet line are each rounded to whole physical
/// pixels, half away from zero like Swift's <c>rounded()</c>; width and height are at least one physical pixel. The
/// left edge and the feet line are rounded as distances from the work area's left and bottom edges (whole pixels),
/// so the result does not depend on where the work area sits; a walking window is then clamped inside the work
/// area. The window is anchored at its feet line, not at its bottom edge: the bottom edge is the feet line plus the
/// inset in window rows that the nearest-neighbour stretch actually draws (<see cref="InsetPixels"/>, computed
/// from the rounded window height), so on the floor the lowest opaque drawn row is the work area's last row at
/// every scale and for every action. The Mac rounds the bottom edge <c>floor - inset + height</c> as one value from
/// point values; done that way at 125 % or 150 % the drawn feet could end up a pixel over the taskbar or above
/// it.</para>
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

    /// <summary>The work area in <b>pixel space</b>: physical pixels with y UP (a pixel row <c>py</c> is at
    /// <c>y = -py</c>). It is <see cref="VisibleFrame"/> times <see cref="Scale"/>, whole numbers. Pixel space is
    /// where a speech bubble is laid out with the core's y-up <see cref="BubbleLayout"/>, so its whole-unit rounding
    /// gives whole physical pixels at every display scale.</summary>
    public RectD WorkAreaPixelSpace => new(WorkArea.X, -WorkArea.Bottom, WorkArea.Width, WorkArea.Height);

    /// <summary><paramref name="rect"/> (core points) in pixel space (see <see cref="WorkAreaPixelSpace"/>).</summary>
    public RectD ToPixelSpace(RectD rect) => new(rect.X * Scale, rect.Y * Scale, rect.Width * Scale, rect.Height * Scale);

    /// <summary>The top-left physical pixel corner of a box whose bottom-left is <paramref name="bottomLeft"/> in pixel
    /// space and that is <paramref name="heightPixels"/> tall (the window position of a bubble placed in pixel
    /// space). Coordinates are rounded half away from zero; a placement from <see cref="BubbleLayout"/> is already
    /// whole.</summary>
    public static ScreenPixelPoint PixelSpaceTopLeft(PointD bottomLeft, int heightPixels) =>
        new(Round(bottomLeft.X), Round(-bottomLeft.Y) - heightPixels);

    /// <summary>The walking layout of Swift <c>PetController.update</c>: a frame of <paramref name="size"/> centred on
    /// <paramref name="centreX"/> but kept inside the work area (centred on it when wider, see
    /// <see cref="FitsWidth"/>), its feet <paramref name="feetHeight"/> points above the floor (a negative or
    /// unusable height stands on the floor). The drawn canvas is <paramref name="canvasRows"/> source pixels tall
    /// with <paramref name="insetRows"/> transparent rows under the lowest opaque row
    /// (<see cref="LoadedAction.PixelHeight"/> and <see cref="LoadedAction.BottomInset"/>); see
    /// <see cref="InsetPixels"/>. A window that fits is clamped to the work area after rounding, so it never
    /// reaches a pixel past either edge.</summary>
    public WindowPlacement ToWindow(double centreX, double feetHeight, SizeD size, int insetRows, int canvasRows)
    {
        var width = Usable(size.Width);
        var fits = FitsWidth(width);
        var originX = fits
            ? Math.Clamp(Usable(centreX, VisibleFrame.MidX) - width / 2, VisibleFrame.MinX, VisibleFrame.MaxX - width)
            : VisibleFrame.MidX - width / 2;
        var height = double.IsFinite(feetHeight) ? Math.Max(feetHeight, 0) : 0;
        return Place(new PointD(originX + width / 2, FloorY + height), size, insetRows, canvasRows, clampToWorkArea: fits);
    }

    /// <summary>A frame of <paramref name="size"/> whose feet line's middle is at <paramref name="feet"/> (core
    /// points), with no clamping: for a pet held by the cursor (Swift <c>layoutDragged</c>). Snapped as described
    /// on the class; <paramref name="insetRows"/> and <paramref name="canvasRows"/> as in
    /// <see cref="ToWindow"/>.</summary>
    public WindowPlacement PlaceFeet(PointD feet, SizeD size, int insetRows, int canvasRows) =>
        Place(feet, size, insetRows, canvasRows, clampToWorkArea: false);

    /// <summary>The same window (pixel size, inset) moved so that the middle of its bottom edge is at
    /// <paramref name="bottomCentre"/> (core points), snapped like <see cref="PlaceFeet"/> and not clamped: for a pet
    /// following the cursor (Swift <c>PetView.mouseDragged</c>, <c>setFrameOrigin(mouse - grabOffset - width/2)</c>).</summary>
    public WindowPlacement MoveTo(WindowPlacement window, PointD bottomCentre)
    {
        var widthPoints = window.PixelSize.Width / Scale;
        var left = Usable(bottomCentre.X, VisibleFrame.MidX) - widthPoints / 2;
        var leftPx = WorkArea.X + Round((left - VisibleFrame.MinX) * Scale);
        var bottomPx = WorkArea.Bottom - Round((Usable(bottomCentre.Y, FloorY) - FloorY) * Scale);
        var topPx = bottomPx - window.PixelSize.Height;
        var frame = new RectD(leftPx / Scale, -bottomPx / Scale, widthPoints, window.PixelSize.Height / Scale);
        return window with
        {
            Position = new ScreenPixelPoint(leftPx, topPx),
            Size = new DipSize(widthPoints, window.PixelSize.Height / Scale),
            Frame = frame,
        };
    }

    /// <summary>The core points of the window's feet line (its bottom edge raised by
    /// <see cref="WindowPlacement.FeetInsetPixels"/>), middle x: Swift <c>(frame.midX, frame.minY +
    /// shownFeetInset)</c>.</summary>
    public PointD FeetOf(WindowPlacement window) =>
        new(window.Frame.MidX, window.Frame.MinY + window.FeetInsetPixels / Scale);

    /// <summary><paramref name="rect"/> (core points, usually a hit rect inside <paramref name="window"/>'s frame) in
    /// physical pixels relative to the window's top-left corner, each edge rounded to the nearest pixel corner and
    /// clipped to the window. Empty (all zero) when nothing of it is inside.</summary>
    public ScreenPixelRect ToWindowPixels(RectD rect, WindowPlacement window)
    {
        if (!(rect.Width > 0) || !(rect.Height > 0))
        {
            return default;
        }
        var topLeft = ToPixels(new PointD(rect.MinX, rect.MaxY));
        var bottomRight = ToPixels(new PointD(rect.MaxX, rect.MinY));
        var left = Math.Clamp(topLeft.X - window.Position.X, 0, window.PixelSize.Width);
        var top = Math.Clamp(topLeft.Y - window.Position.Y, 0, window.PixelSize.Height);
        var right = Math.Clamp(bottomRight.X - window.Position.X, 0, window.PixelSize.Width);
        var bottom = Math.Clamp(bottomRight.Y - window.Position.Y, 0, window.PixelSize.Height);
        return right > left && bottom > top ? new ScreenPixelRect(left, top, right - left, bottom - top) : default;
    }

    /// <summary>The window region (physical pixels relative to the window's top-left corner) that covers every drawn
    /// pixel of <paramref name="drawn"/> (a source-pixel rect on a canvas of <paramref name="canvasColumns"/> x
    /// <paramref name="canvasRows"/>) when the canvas is stretched nearest-neighbour over the whole window
    /// (<paramref name="windowColumns"/> x <paramref name="windowRows"/>), with the same pixel-centre sampling as
    /// <see cref="InsetPixels"/>, expanded by one pixel on each side as a safety margin and clipped to the window.
    /// Null (the whole window) when an input is unusable; never empty for a usable input.</summary>
    /// <remarks>Destination index d shows source index floor((d + 0.5)·S/D), so source indices [a, b) are shown by
    /// destination indices [ceil(a·D/S − 0.5), ceil(b·D/S − 0.5)), computed in integers as
    /// ceil((2·a·D − S) / (2·S)).</remarks>
    public static ScreenPixelRect? DrawnRegion(Miploo.Core.PixelRect drawn, int canvasColumns, int canvasRows,
                                               int windowColumns, int windowRows)
    {
        if (canvasColumns <= 0 || canvasRows <= 0 || windowColumns <= 0 || windowRows <= 0
            || drawn.Width <= 0 || drawn.Height <= 0)
        {
            return null;
        }
        var (left, right) = DrawnSpan(drawn.X, drawn.X + drawn.Width, canvasColumns, windowColumns);
        var (top, bottom) = DrawnSpan(drawn.Y, drawn.Y + drawn.Height, canvasRows, windowRows);
        return new ScreenPixelRect(left, top, right - left, bottom - top);
    }

    /// <summary>Destination indices showing source indices [start, end), one more on each side, within
    /// [0, destination); at least one index.</summary>
    private static (int Start, int End) DrawnSpan(int start, int end, int source, int destination)
    {
        long s = Math.Clamp(start, 0, source);
        long e = Math.Clamp(end, 0, source);
        var first = CeilingDivide(2 * s * destination - source, 2L * source) - 1;
        var last = CeilingDivide(2 * e * destination - source, 2L * source) + 1;
        var clampedFirst = (int)Math.Clamp(first, 0, destination - 1);
        var clampedEnd = (int)Math.Clamp(last, clampedFirst + 1, destination);
        return (clampedFirst, clampedEnd);
    }

    /// <summary>ceil(numerator / denominator) for a positive denominator (C# division truncates toward zero, which
    /// is already the ceiling for a negative quotient).</summary>
    private static long CeilingDivide(long numerator, long denominator) =>
        numerator / denominator + (numerator % denominator > 0 ? 1 : 0);

    /// <summary>Window rows between the bottom edge and the lowest opaque drawn row when a canvas of
    /// <paramref name="canvasRows"/> source rows, <paramref name="insetRows"/> of them transparent at the bottom, is
    /// stretched nearest-neighbour over <paramref name="windowRows"/> rows.</summary>
    /// <remarks>Nearest-neighbour with pixel-centre sampling (H = canvasRows, N = windowRows, B = insetRows, rows
    /// counted from the top, 0-based): destination row d shows source row floor((d + 0.5)·H/N). The lowest opaque
    /// source row is L = H − 1 − B. Row d shows an opaque-or-higher row exactly when floor((d + 0.5)·H/N) ≤ L, i.e.
    /// (d + 0.5)·H/N &lt; H − B, i.e. d &lt; (H − B)·N/H − 0.5. The last such row is d* = ceil((H − B)·N/H − 0.5) − 1,
    /// and the rows below it number N − 1 − d* = N − ceil(N − B·N/H − 0.5) = floor(B·N/H + 0.5) (N is whole). At an
    /// exact tie the sample lands on source row H − B, which is transparent, hence floor(x + 0.5) and not
    /// ceil(x − 0.5). Computed in integers, floor((2·B·N + H) / (2·H)), so no floating-point noise can tip a tie.
    /// The renderer (Task 4) must draw the whole canvas over the whole window with this sampling convention.
    /// Unusable inputs (no rows, negative inset) give 0; an inset larger than the canvas counts as the whole
    /// canvas.</remarks>
    public static int InsetPixels(int insetRows, int canvasRows, int windowRows)
    {
        if (canvasRows <= 0 || windowRows <= 0 || insetRows <= 0)
        {
            return 0;
        }
        long b = Math.Min(insetRows, canvasRows);
        return (int)((2 * b * windowRows + canvasRows) / (2L * canvasRows));
    }

    private WindowPlacement Place(PointD feet, SizeD size, int insetRows, int canvasRows, bool clampToWorkArea)
    {
        var widthPx = Math.Max(Round(Usable(size.Width) * Scale), 1);
        var heightPx = Math.Max(Round(Usable(size.Height) * Scale), 1);
        var insetPx = InsetPixels(insetRows, canvasRows, heightPx);
        // Measured from the work area's left and bottom edges (whole pixels), so rounding does not depend on where
        // the work area sits on the virtual screen and a pet at an edge or on the floor lands on it exactly.
        var left = Usable(feet.X, VisibleFrame.MidX) - Usable(size.Width) / 2;
        var leftPx = WorkArea.X + Round((left - VisibleFrame.MinX) * Scale);
        if (clampToWorkArea && widthPx <= WorkArea.Width)
        {
            // The left edge and the width are rounded separately; when both round up (a width ending in .5 px) the
            // right edge would land one pixel past the work area.
            leftPx = Math.Clamp(leftPx, WorkArea.X, WorkArea.Right - widthPx);
        }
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

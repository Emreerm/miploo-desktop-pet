using DipSize = Avalonia.Size;
using ScreenPixelPoint = Avalonia.PixelPoint;
using ScreenPixelRect = Avalonia.PixelRect;

namespace Miploo.App.Shell;

/// <summary>One display as the popup placement needs it, in physical pixels (Avalonia <c>Screen</c>).</summary>
/// <param name="Bounds">The whole display.</param>
/// <param name="WorkArea">The display without the taskbar (wherever it is docked) and docked toolbars.</param>
/// <param name="Scaling">Physical pixels per DIP on this display.</param>
public readonly record struct PopupScreen(ScreenPixelRect Bounds, ScreenPixelRect WorkArea, double Scaling, bool IsPrimary);

/// <summary>Where the left-click tray popup goes: at the pointer, kept wholly inside the work area of the display
/// under the pointer, as the Windows tray menus do (it opens to the right and below the pointer when that fits, else
/// to the left and above, then it is pushed inside the work area; a taskbar on any edge is outside the work area, so
/// a popup opened from it lands next to it). With no pointer position (Windows: <c>GetCursorPos</c> refused while
/// another desktop has the input) it opens at the bottom-right corner of the primary display's work area.</summary>
public static class TrayPopupPlacement
{
    /// <summary>The popup's rectangle in physical pixels; null when no display is known.</summary>
    /// <param name="pointer">The pointer in physical pixels, or null when unknown.</param>
    /// <param name="size">The popup's size in DIPs (its laid-out content).</param>
    /// <param name="screens">Every display.</param>
    public static ScreenPixelRect? Place(ScreenPixelPoint? pointer, DipSize size, IReadOnlyList<PopupScreen> screens)
    {
        ArgumentNullException.ThrowIfNull(screens);
        var screen = ScreenFor(pointer, screens);
        if (screen is not { } chosen)
        {
            return null;
        }
        var scale = double.IsFinite(chosen.Scaling) && chosen.Scaling > 0 ? chosen.Scaling : 1;
        var width = Pixels(size.Width, scale);
        var height = Pixels(size.Height, scale);
        var area = chosen.WorkArea.Width > 0 && chosen.WorkArea.Height > 0 ? chosen.WorkArea : chosen.Bounds;
        int x;
        int y;
        if (pointer is { } at)
        {
            x = at.X + width <= area.Right ? at.X : at.X - width;
            y = at.Y + height <= area.Bottom ? at.Y : at.Y - height;
        }
        else
        {
            x = area.Right - width;
            y = area.Bottom - height;
        }
        return new ScreenPixelRect(Inside(x, width, area.X, area.Right), Inside(y, height, area.Y, area.Bottom), width, height);
    }

    /// <summary>The display containing the pointer, else the one nearest to it, else the primary (no pointer), else
    /// the first.</summary>
    internal static PopupScreen? ScreenFor(ScreenPixelPoint? pointer, IReadOnlyList<PopupScreen> screens)
    {
        if (screens.Count == 0)
        {
            return null;
        }
        if (pointer is not { } at)
        {
            return screens.FirstOrDefault(screen => screen.IsPrimary) is { Bounds.Width: > 0 } primary ? primary : screens[0];
        }
        PopupScreen? best = null;
        var bestDistance = long.MaxValue;
        foreach (var screen in screens)
        {
            var distance = DistanceSquared(at, screen.Bounds);
            if (distance < bestDistance)
            {
                best = screen;
                bestDistance = distance;
            }
        }
        return best;
    }

    /// <summary>Zero when <paramref name="point"/> is inside <paramref name="rect"/> (right and bottom edges
    /// excluded).</summary>
    private static long DistanceSquared(ScreenPixelPoint point, ScreenPixelRect rect)
    {
        long dx = point.X < rect.X ? rect.X - point.X : point.X >= rect.Right ? point.X - rect.Right + 1 : 0;
        long dy = point.Y < rect.Y ? rect.Y - point.Y : point.Y >= rect.Bottom ? point.Y - rect.Bottom + 1 : 0;
        return dx * dx + dy * dy;
    }

    /// <summary>A DIP length in whole physical pixels, at least one (rounded up, so the content is never cut).</summary>
    private static int Pixels(double dips, double scale) =>
        double.IsFinite(dips) && dips > 0 ? Math.Max(1, (int)Math.Ceiling(dips * scale - 1e-6)) : 1;

    /// <summary>The start of a span of <paramref name="length"/> pushed inside [<paramref name="low"/>,
    /// <paramref name="high"/>); a span longer than the range starts at <paramref name="low"/> (the top or left edge
    /// stays visible).</summary>
    private static int Inside(int start, int length, int low, int high) =>
        length >= high - low ? low : Math.Clamp(start, low, high - length);
}

namespace Miploo.Core;

/// <summary>Fits a window's content height to the screen it opens on.</summary>
public static class WindowFit
{
    /// <summary>Space kept free between the window and the edges of the screen's visible area.</summary>
    public const double ScreenMargin = 16.0;

    /// <summary><paramref name="ideal"/> when it fits in <paramref name="visibleHeight"/> below the title bar
    /// with <see cref="ScreenMargin"/> to spare; otherwise what does fit, but never less than
    /// <paramref name="minimum"/>. An unknown or invalid screen height keeps <paramref name="ideal"/>.</summary>
    public static double ContentHeight(double ideal, double minimum, double? visibleHeight, double titleBarHeight)
    {
        if (visibleHeight is not { } visible || !double.IsFinite(visible))
        {
            return ideal;
        }
        var available = visible - SwiftMath.Max(titleBarHeight, 0) - ScreenMargin;
        return SwiftMath.Max(SwiftMath.Min(ideal, available), SwiftMath.Min(minimum, ideal));
    }
}

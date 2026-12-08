namespace Miploo.App.Platform;

/// <summary>How a pet window lets clicks outside the pet reach the windows below (Windows only; the fallback
/// platform ignores it). Chosen with <c>--window-mode</c>; see <see cref="Windows.WindowsWindowStyler"/> for what
/// each mode does and why.</summary>
public enum WindowMode
{
    /// <summary><see cref="Layered"/> when Avalonia composes the window without a redirection bitmap
    /// (WinUI/DirectComposition), <see cref="Region"/> otherwise (redirection surface or software rendering).</summary>
    Auto,

    /// <summary>WS_EX_LAYERED (alpha 255) on the window, WS_EX_TRANSPARENT toggled for click-through.</summary>
    Layered,

    /// <summary>No layered style; the window region is cut to the pet's hit rectangle (SetWindowRgn).</summary>
    Region,

    /// <summary>Diagnostic: WS_EX_TRANSPARENT toggled without WS_EX_LAYERED. Expected to draw correctly but not to
    /// pass clicks through; it tells a rendering problem caused by the layered style apart from other ones.</summary>
    Plain,
}

public static class WindowModes
{
    /// <summary>Exact, case-sensitive: <c>auto</c>, <c>layered</c>, <c>region</c>, <c>plain</c>.</summary>
    public static bool TryParse(string? value, out WindowMode mode)
    {
        switch (value)
        {
            case "auto": mode = WindowMode.Auto; return true;
            case "layered": mode = WindowMode.Layered; return true;
            case "region": mode = WindowMode.Region; return true;
            case "plain": mode = WindowMode.Plain; return true;
            default: mode = default; return false;
        }
    }

    /// <summary>The mode a window uses: <see cref="WindowMode.Auto"/> becomes layered on a composition window (no
    /// redirection bitmap) and region otherwise; an explicit choice stays.</summary>
    public static WindowMode Resolve(WindowMode requested, bool composedWithoutRedirectionBitmap) => requested switch
    {
        WindowMode.Auto => composedWithoutRedirectionBitmap ? WindowMode.Layered : WindowMode.Region,
        _ => requested,
    };
}

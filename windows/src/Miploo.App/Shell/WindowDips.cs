namespace Miploo.App.Shell;

/// <summary>Window sizes for Avalonia, which takes DIPs and turns them into physical pixels itself.</summary>
public static class WindowDips
{
    /// <summary>The DIP length to give Avalonia so that a window is exactly <paramref name="pixels"/> physical pixels
    /// long at <paramref name="scaling"/>. Avalonia's Win32 backend truncates <c>dips × scaling</c> to whole pixels
    /// (<c>WindowImpl.Resize</c> in 12.2.1: <c>(int)(value.Width * RenderScaling)</c>), and
    /// <c>pixels / scaling × scaling</c> can land just below <paramref name="pixels"/> in floating point; this is the
    /// smallest DIP value that does not, so it also rounds to <paramref name="pixels"/>. 0 for unusable input.</summary>
    public static double ForPixels(int pixels, double scaling)
    {
        if (pixels <= 0 || !double.IsFinite(scaling) || scaling <= 0)
        {
            return 0;
        }
        var dips = pixels / scaling;
        while ((int)(dips * scaling) < pixels)
        {
            dips = Math.BitIncrement(dips);
        }
        return dips;
    }
}

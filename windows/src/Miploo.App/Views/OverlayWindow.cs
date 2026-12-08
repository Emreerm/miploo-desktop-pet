using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Miploo.App.Platform;
using Miploo.App.Shell;

namespace Miploo.App.Views;

/// <summary>What pet and bubble windows share (Swift <c>PetWindow</c> and <c>BubbleWindow</c>, both borderless,
/// transparent, shadowless, floating, never-key <c>NSPanel</c>s): the overlay properties, set in the constructor so they
/// are in place before <c>Show</c> as the <see cref="IWindowStyler"/> contract requires, and the physical-pixel sizing.
/// Each subclass calls <see cref="IWindowStyler.MakeOverlay"/> before <c>Show</c> and again on <c>Opened</c>.</summary>
public abstract class OverlayWindow : Window
{
    protected OverlayWindow(IPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        Platform = platform;
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyBackgroundFallback = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        SizeToContent = SizeToContent.Manual;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = false;
        Title = "Miploo";
        // No shadow or border: none come with WindowDecorations.None on Win32. Windows 11 rounds the corners of some
        // windows; the platform's MakeOverlay turns that off for overlay windows.
    }

    protected IPlatform Platform { get; }

    /// <summary>Pet or bubble: how the styler lets clicks through.</summary>
    protected abstract OverlayKind Kind { get; }

    /// <summary><see cref="IWindowStyler.MakeOverlay"/> for this window's <see cref="Kind"/>.</summary>
    protected void MakeOverlay() => Platform.Windows.MakeOverlay(this, Kind);

    /// <summary>The client area in physical pixels as Avalonia reports it (its DIP size at the window's scale).</summary>
    public PixelSize ClientPixelSize =>
        new((int)Math.Round(ClientSize.Width * RenderScaling), (int)Math.Round(ClientSize.Height * RenderScaling));

    /// <summary>Sizes the window to <paramref name="pixels"/> physical pixels at the window's own render scaling
    /// (<paramref name="fallbackScaling"/> before it has one): physical pixels are the same on every monitor, the DIPs
    /// Avalonia wants are not.</summary>
    protected void SizeToPixels(PixelSize pixels, double fallbackScaling)
    {
        var scaling = RenderScaling > 0 ? RenderScaling : fallbackScaling;
        Width = WindowDips.ForPixels(Math.Max(pixels.Width, 1), scaling);
        Height = WindowDips.ForPixels(Math.Max(pixels.Height, 1), scaling);
    }

    /// <summary>The first-layout diagnostic line: <paramref name="what"/> (for example "pet window abc"), the wanted
    /// pixel size against the real one, and the native rectangles where the platform has them.</summary>
    protected string DescribeFirstLayout(string what, PixelSize wanted)
    {
        var real = ClientPixelSize;
        var verdict = wanted == real ? "ok" : "MISMATCH";
        var native = Platform.Windows.DescribeNativeBounds(this) ?? "no native bounds";
        return FormattableString.Invariant(
            $"{what}: wanted {wanted.Width}x{wanted.Height} px, client {real.Width}x{real.Height} px at scale {RenderScaling} ({verdict}); {native}");
    }
}

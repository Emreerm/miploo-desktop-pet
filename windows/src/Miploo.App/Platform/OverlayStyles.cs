namespace Miploo.App.Platform;

/// <summary>What an overlay window shows, which decides how it lets clicks through.</summary>
public enum OverlayKind
{
    /// <summary>A pet: takes clicks on its visible pixels only, by the window mode's means (layered and
    /// <c>WS_EX_TRANSPARENT</c> toggled per tick, or a window region).</summary>
    Pet,

    /// <summary>A speech bubble: never takes a click (Swift <c>BubbleWindow.ignoresMouseEvents = true</c>), in every
    /// window mode.</summary>
    Bubble,

    /// <summary>The tour's card: takes every click in its rectangle without activating the app (Swift
    /// <c>TourCardPanel</c>, a non-activating panel that accepts the first mouse); never layered, never a region, in
    /// every window mode. Its pixels outside the card's shape are transparent but still take the click.</summary>
    Card,
}

/// <summary>How the Win32 layered attributes are set (<c>SetLayeredWindowAttributes</c>).</summary>
/// <param name="Flags"><see cref="OverlayStyles.LWA_ALPHA"/> or <see cref="OverlayStyles.LWA_COLORKEY"/>.</param>
/// <param name="Alpha">The constant alpha with <c>LWA_ALPHA</c> (255).</param>
/// <param name="ColorKey">The COLORREF (0x00BBGGRR) drawn as transparent with <c>LWA_COLORKEY</c>; 0 otherwise.</param>
public readonly record struct LayeredAttributes(uint Flags, byte Alpha, uint ColorKey);

/// <summary>The styles one overlay window gets.</summary>
/// <param name="ExStyle">The extended window style.</param>
/// <param name="UsesRegion">The window is cut to its hit area with a window region (pets in region mode).</param>
/// <param name="Layered">The layered attributes to set; null when the window is not layered.</param>
public readonly record struct OverlayPlan(long ExStyle, bool UsesRegion, LayeredAttributes? Layered)
{
    /// <summary>The window draws its transparent pixels in <see cref="OverlayStyles.BubbleKey"/>, which the colour key
    /// then removes: its background must be that colour and opaque.</summary>
    public bool NeedsKeyBackground => Layered is { Flags: OverlayStyles.LWA_COLORKEY };
}

/// <summary>The overlay styles as a pure function of the window mode, the overlay kind and how Avalonia composes the
/// window, so the decision is testable off Windows (<see cref="Windows.WindowsWindowStyler"/> applies it).
/// <list type="bullet">
/// <item>Pets: as before. Layered mode: <c>WS_EX_LAYERED</c> (<c>LWA_ALPHA</c> 255), <c>WS_EX_TRANSPARENT</c> while the
/// cursor is off the pet. Region mode: no layered style, the window region cut to the drawn pixels. Plain:
/// <c>WS_EX_TRANSPARENT</c> toggled without layered (diagnostic).</item>
/// <item>Bubbles: always <c>WS_EX_LAYERED | WS_EX_TRANSPARENT</c>, which passes every click to the windows below, in
/// every mode; never a region. On a composition window (no redirection bitmap: where Auto picks layered for pets)
/// <c>LWA_ALPHA</c> 255 keeps the per-pixel alpha, as for layered pets. On a redirection-surface window (where Auto
/// picks region, and plain) a constant alpha is expected to lose the per-pixel alpha, so the bubble uses
/// <c>LWA_COLORKEY</c> instead: the bubble art and its text are strictly opaque or fully transparent, the window's
/// background is painted in <see cref="BubbleKey"/>, a colour that never occurs in the art, and the key removes it.
/// The window mode then only names the path in the log.</item>
/// <item>The tour card: only the tool-window and no-activate bits, whatever the mode: it takes clicks.</item>
/// </list>
/// Every overlay is a tool window (not in the taskbar or Alt-Tab) that is never activated.</summary>
public static class OverlayStyles
{
    public const long WS_EX_TRANSPARENT = 0x0000_0020;
    public const long WS_EX_TOOLWINDOW = 0x0000_0080;
    public const long WS_EX_APPWINDOW = 0x0004_0000;
    public const long WS_EX_LAYERED = 0x0008_0000;
    public const long WS_EX_NOACTIVATE = 0x0800_0000;
    public const long WS_EX_NOREDIRECTIONBITMAP = 0x0020_0000;

    public const uint LWA_COLORKEY = 0x1;
    public const uint LWA_ALPHA = 0x2;

    /// <summary>The colour a bubble window's background is painted in on the colour-key path: magenta. The bundled
    /// bubble art and ink never contain it (checked when the art loads, <c>BubbleResources</c>).</summary>
    public static readonly (byte R, byte G, byte B) BubbleKey = (255, 0, 255);

    /// <summary><see cref="BubbleKey"/> as a Win32 COLORREF (0x00BBGGRR).</summary>
    public static uint BubbleKeyColorRef => (uint)(BubbleKey.B << 16 | BubbleKey.G << 8 | BubbleKey.R);

    /// <summary>The styles for an overlay window.</summary>
    /// <param name="mode">The resolved window mode (never <see cref="WindowMode.Auto"/>, see
    /// <see cref="WindowModes.Resolve"/>).</param>
    /// <param name="kind">Pet or bubble.</param>
    /// <param name="composed">Avalonia created the window without a redirection bitmap (WinUI or
    /// DirectComposition).</param>
    /// <param name="passThrough">A pet's click-through as of the last <c>SetClickThrough</c>; ignored for bubbles,
    /// which always pass clicks through.</param>
    /// <param name="exStyle">The window's current extended style; unrelated bits are kept.</param>
    public static OverlayPlan Plan(WindowMode mode, OverlayKind kind, bool composed, bool passThrough, long exStyle)
    {
        var style = (exStyle & ~WS_EX_APPWINDOW) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        if (kind == OverlayKind.Card)
        {
            return new OverlayPlan(style & ~(WS_EX_LAYERED | WS_EX_TRANSPARENT), UsesRegion: false, Layered: null);
        }
        if (kind == OverlayKind.Bubble)
        {
            var attributes = composed
                ? new LayeredAttributes(LWA_ALPHA, 255, 0)
                : new LayeredAttributes(LWA_COLORKEY, 0, BubbleKeyColorRef);
            return new OverlayPlan(style | WS_EX_LAYERED | WS_EX_TRANSPARENT, UsesRegion: false, attributes);
        }
        LayeredAttributes? layered = null;
        if (mode == WindowMode.Layered)
        {
            style |= WS_EX_LAYERED;
            layered = new LayeredAttributes(LWA_ALPHA, 255, 0);
        }
        style = passThrough && mode is WindowMode.Layered or WindowMode.Plain
            ? style | WS_EX_TRANSPARENT
            : style & ~WS_EX_TRANSPARENT;
        return new OverlayPlan(style, UsesRegion: mode == WindowMode.Region, layered);
    }
}

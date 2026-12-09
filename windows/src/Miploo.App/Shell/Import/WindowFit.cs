using Miploo.Core;

namespace Miploo.App.Shell.Import;

/// <summary>The import window's client size in DIPs.</summary>
public readonly record struct ImportWindowSize(double Width, double Height);

/// <summary>The import window's size and place on the display it opens on (Swift
/// <c>ImportWindowController.fittedContentSize</c> and <c>window.center()</c>): the Mac's ideal size when it fits in
/// the work area (the display without the taskbar, wherever it is docked) below the title bar with
/// <see cref="WindowFit.ScreenMargin"/> to spare, shorter when it does not (the steps then scroll), never shorter than
/// <see cref="MinimumHeight"/> unless the work area itself is (the frame always stays inside it); as wide as the
/// Mac's when the work area allows, else the work area's width (the content then scrolls sideways); centred in the
/// work area with its title bar inside it.</summary>
/// <remarks>Work areas and frames are in physical pixels, sizes in DIPs (pixels divided by the display's scale), as
/// Avalonia reports them on Windows.</remarks>
public static class ImportWindowFit
{
    /// <summary>The Mac's window width (<c>ImportStyle.windowSize</c>).</summary>
    public const double IdealWidth = 720;

    /// <summary>The pet strip across the top (<c>ImportStyle.petStripHeight</c>).</summary>
    public const double PetStripHeight = 54;

    /// <summary>The steps were laid out for 764 points; the pet strip and its 1-point divider sit on top.</summary>
    public const double IdealHeight = 764 + PetStripHeight + 1;

    /// <summary>The shortest the content gets on a small screen (<c>ImportStyle.minimumWindowHeight</c>).</summary>
    public const double MinimumHeight = 480;

    /// <summary>The title bar and frame height assumed before the window exists (Windows 10 and 11 at 100 %: a
    /// 31-DIP caption and a 1-DIP border); the window fits again with its real frame once shown.</summary>
    public const double EstimatedTitleBarHeight = 32;

    /// <param name="workArea">The work area of the display the window opens on, in physical pixels; null when no
    /// display is known.</param>
    /// <param name="scaling">Physical pixels per DIP on that display; anything not positive and finite counts as 1.</param>
    /// <param name="titleBarHeight">What the frame adds to the client height, in DIPs.</param>
    public static ImportWindowSize ContentSize(PixelRect? workArea, double scaling, double titleBarHeight)
    {
        double? visible = workArea is { Width: > 0, Height: > 0 } area ? area.Height / Scale(scaling) : null;
        var height = WindowFit.ContentHeight(IdealHeight, MinimumHeight, visible, titleBarHeight);
        // The Mac's floor gives way to a work area shorter than it plus the title bar, so the frame never reaches under
        // the taskbar (1366 × 768 at 150 %); a work area that cannot hold even the title bar is not believed.
        if (visible is { } shown && shown - Math.Max(titleBarHeight, 0) is var room && room >= 1)
        {
            height = Math.Min(height, room);
        }
        var width = workArea is { Width: > 0, Height: > 0 } wide ? Math.Min(IdealWidth, wide.Width / Scale(scaling)) : IdealWidth;
        return new ImportWindowSize(Math.Floor(width), Math.Floor(height));
    }

    /// <summary>The width the strip and the steps are laid out at, whatever the window's width: a narrower window
    /// (1366 px at 200 % gives 683 DIPs) scrolls them sideways.</summary>
    public const double LayoutWidth = IdealWidth;

    /// <summary>Whether a window of this size shows only part of the layout's width.</summary>
    public static bool ScrollsSideways(ImportWindowSize size) => size.Width < LayoutWidth;

    /// <summary>The window's outer size in physical pixels: the client size plus the title bar, at the scale.</summary>
    public static (int Width, int Height) FramePixels(ImportWindowSize size, double titleBarHeight, double scaling)
    {
        var scale = Scale(scaling);
        return ((int)Math.Ceiling(size.Width * scale),
                (int)Math.Ceiling((size.Height + Math.Max(titleBarHeight, 0)) * scale));
    }

    /// <summary>The top-left corner of a frame of the given physical size centred in <paramref name="workArea"/>; a
    /// frame larger than the work area starts at its top-left corner, so the title bar stays reachable.</summary>
    public static (int X, int Y) Centered(PixelRect workArea, int frameWidth, int frameHeight) =>
        (workArea.X + Math.Max((workArea.Width - frameWidth) / 2, 0),
         workArea.Y + Math.Max((workArea.Height - frameHeight) / 2, 0));

    private static double Scale(double scaling) => double.IsFinite(scaling) && scaling > 0 ? scaling : 1;
}

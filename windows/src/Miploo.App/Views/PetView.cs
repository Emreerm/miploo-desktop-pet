using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Miploo.App.Views;

/// <summary>Draws one frame with square pixels (Swift <c>PetView</c>: a layer with nearest filters and
/// <c>contentsGravity = .resize</c>): the whole bitmap over the whole control, nearest-neighbour. The window hands it
/// frames already stretched to its physical pixel size (<see cref="Shell.FrameBitmaps.Scaled"/>), so the renderer draws
/// one bitmap pixel per screen pixel and never resolves a sampling tie itself (Skia does that by floating-point noise);
/// the read-back tests check that this one-to-one drawing is exact at display scales 1 to 2. Input is handled by
/// <see cref="PetWindow"/>.
/// <para>The bitmap is always drawn one bitmap pixel per physical pixel, never stretched: when the real client area
/// is not the size the bitmap was made for (a Win32 rounding the app could not avoid, logged as MISMATCH), the bitmap
/// keeps its size at the client's top-left corner, as the window is placed by its top-left corner and Win32 grows or
/// cuts a window at the right and bottom: every drawn pixel stays where <see cref="ScreenSpace"/> put it (the pet's
/// feet on the floor, the bubble's tail its gap above the pet) and lines up with the window region
/// (<see cref="PetFrame.WindowRegion"/>, window pixels from the top-left). An extra column or row stays transparent
/// at the right or bottom; a missing one cuts the bitmap's last column or row. Used by pet and bubble windows.</para>
/// </summary>
public sealed class PetView : Control
{
    private Bitmap? _bitmap;
    /// <summary>Physical pixels per DIP when the view is not in a window (<see cref="RenderOffscreen"/>).</summary>
    private double _detachedScaling = 1;

    public PetView()
    {
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        // The window's client area is a whole number of physical pixels and this control fills it; rounding the
        // layout to pixels keeps its bounds on that grid.
        UseLayoutRounding = true;
        ClipToBounds = true;
    }

    /// <summary>The frame to draw; null draws nothing. Not owned: the caller disposes bitmaps after clearing this.</summary>
    public Bitmap? Bitmap
    {
        get => _bitmap;
        set
        {
            if (ReferenceEquals(_bitmap, value))
            {
                return;
            }
            _bitmap = value;
            InvalidateVisual();
        }
    }

    /// <summary>Draws <paramref name="bitmap"/> the way a pet window of <paramref name="pixels"/> physical pixels at
    /// <paramref name="scaling"/> does, offscreen (for <c>--dump-frame</c> and tests). The caller disposes the result.</summary>
    public static RenderTargetBitmap RenderOffscreen(Bitmap? bitmap, PixelSize pixels, double scaling)
    {
        // Detached from a window, layout rounding would round to whole DIPs (scale 1), not to this scale's pixels.
        var view = new PetView { Bitmap = bitmap, UseLayoutRounding = false, _detachedScaling = scaling };
        var size = new Size(pixels.Width / scaling, pixels.Height / scaling);
        view.Measure(size);
        view.Arrange(new Rect(size));
        var target = new RenderTargetBitmap(pixels, new Vector(96 * scaling, 96 * scaling));
        target.Render(view);
        return target;
    }

    public override void Render(DrawingContext context)
    {
        if (_bitmap is not { } bitmap || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? _detachedScaling;
        if (!(scaling > 0) || !double.IsFinite(scaling))
        {
            scaling = 1;
        }
        context.DrawImage(bitmap, new Rect(bitmap.Size), Destination(Bounds.Size, bitmap.PixelSize, scaling));
    }

    /// <summary>Where a bitmap of <paramref name="bitmapPixels"/> goes in a control of <paramref name="bounds"/> DIPs
    /// at <paramref name="scaling"/>: one bitmap pixel per physical pixel from the control's top-left corner. The whole
    /// control when the sizes agree (the drawing before this rule, byte for byte).</summary>
    internal static Rect Destination(Size bounds, PixelSize bitmapPixels, double scaling)
    {
        var clientWidth = (int)Math.Round(bounds.Width * scaling);
        var clientHeight = (int)Math.Round(bounds.Height * scaling);
        if (clientWidth == bitmapPixels.Width && clientHeight == bitmapPixels.Height)
        {
            return new Rect(bounds);
        }
        return new Rect(0, 0, bitmapPixels.Width / scaling, bitmapPixels.Height / scaling);
    }
}

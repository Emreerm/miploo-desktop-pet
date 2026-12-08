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
/// <see cref="PetWindow"/>.</summary>
public sealed class PetView : Control
{
    private Bitmap? _bitmap;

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
        var view = new PetView { Bitmap = bitmap, UseLayoutRounding = false };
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
        context.DrawImage(bitmap, new Rect(bitmap.Size), new Rect(Bounds.Size));
    }
}

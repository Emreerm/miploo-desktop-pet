using Miploo.App.Bubbles;
using Miploo.Core;
using ScreenPixelPoint = Avalonia.PixelPoint;
using ScreenPixelSize = Avalonia.PixelSize;

namespace Miploo.App.Shell;

/// <summary>What a bubble bitmap shows; equal keys give equal bitmaps, so a view can keep the last bitmap and
/// redraw only when the key changes (Swift <c>BubbleDrawing</c> as <c>Equatable</c>, PetController+Speech.swift:254-258,
/// plus the text and the scale the drawing is made for).</summary>
/// <param name="Text">The whole line.</param>
/// <param name="Width">Bubble width in bubble pixels, from the line laid out at <paramref name="PixelsPerBubblePixel"/>
/// (the width can depend on the scale, see <see cref="BubbleRaster.SizeFor"/>).</param>
/// <param name="TailX">The tail's left edge in bubble pixels from the bubble's left edge.</param>
/// <param name="PopIn">The pop-in stage: half size at the tail's tip, no text.</param>
/// <param name="Visible">Characters (grapheme clusters) shown; 0 during the pop-in.</param>
/// <param name="PixelsPerBubblePixel">Physical pixels per bubble pixel (<see cref="BubblePlacement.PixelsPerBubblePixel"/>).</param>
public readonly record struct BubbleImageKey(string Text, int Width, int TailX, bool PopIn, int Visible,
                                             int PixelsPerBubblePixel)
{
    /// <summary>The bitmap, one image pixel per physical pixel: <c>Width × PixelsPerBubblePixel</c> by
    /// <c>art height × PixelsPerBubblePixel</c>, the size of <see cref="BubbleFrame.WindowPixelSize"/>. Draw it one to
    /// one, never stretched (Swift <c>BubbleDrawing.image</c>). Pass the speech's own <paramref name="layout"/> (see
    /// <see cref="PetSpeech.Render"/>) so a reveal step does not rasterize every glyph again; a layout for another
    /// text or scale is ignored and the line is laid out here.</summary>
    public RgbaImage Render(BubbleRaster raster, BubbleText? layout = null)
    {
        ArgumentNullException.ThrowIfNull(raster);
        if (PopIn)
        {
            return raster.RenderPopIn(Width, TailX, PixelsPerBubblePixel);
        }
        var text = layout is not null && layout.Scale == PixelsPerBubblePixel && layout.Text == Text
            ? layout
            : raster.Layout(Text, PixelsPerBubblePixel);
        return raster.Render(text, TailX, Visible);
    }
}

/// <summary>Everything a bubble window needs for one tick, decided by <see cref="PetSpeech"/>; the view applies it as
/// it is. Value equality: an unchanged frame needs no work (Swift redraws only when the drawing changes and moves the
/// window only when its frame changes, PetController+Speech.swift:255-263).</summary>
/// <param name="Image">The bitmap to show (render it with <see cref="BubbleImageKey.Render"/>).</param>
/// <param name="WindowPosition">The window's top-left corner in physical screen pixels.</param>
/// <param name="WindowPixelSize">The window's size in physical pixels, equal to the bitmap's size.</param>
/// <param name="PopIn">The bubble is in its 0.08 s pop-in (also in <see cref="BubbleImageKey.PopIn"/>).</param>
public readonly record struct BubbleFrame(BubbleImageKey Image, ScreenPixelPoint WindowPosition,
                                          ScreenPixelSize WindowPixelSize, bool PopIn);

/// <summary>Where a bubble goes on screen: the core's <see cref="BubbleLayout"/> over the head half of the pet's pose
/// rect, laid out in pixel space (<see cref="ScreenSpace.WorkAreaPixelSpace"/>) so every result is a whole physical
/// pixel (Swift <c>showSpeech</c>, PetController+Speech.swift:240-254).</summary>
public static class BubblePlacement
{
    /// <summary>Points (DIPs) between the tail's tip and the top of the pet's visible pixels at the medium size
    /// (Swift <c>bubbleGap</c>, PetController+Speech.swift:41); <see cref="Place"/> scales it by
    /// <see cref="SizeFactor"/>.</summary>
    public const double Gap = 2;

    /// <summary>The bubble's window and tail.</summary>
    /// <param name="Position">Top-left corner, physical pixels.</param>
    /// <param name="PixelSize">Width and height in physical pixels (bubble size × pixels per bubble pixel).</param>
    /// <param name="TailX">The tail's left edge in bubble pixels.</param>
    /// <param name="PixelsPerBubblePixel">See <see cref="BubblePlacement.PixelsPerBubblePixel"/>.</param>
    public readonly record struct Result(ScreenPixelPoint Position, ScreenPixelSize PixelSize, int TailX,
                                         int PixelsPerBubblePixel);

    /// <summary>How much larger than at the medium size a bubble is drawn for a pet of <paramref name="size"/>: the
    /// pet's walk height over the medium one (small 2/3, medium 1, large 4/3).</summary>
    /// <remarks>A deliberate difference from the Mac (issue #61), Windows only: the Mac draws every bubble at
    /// <see cref="BubbleRaster.PointsPerPixel"/> points per bubble pixel whatever the Pet Size, so a small pet carries
    /// a bubble that looks too big. Here the bubble's pixel, and with it the text, the tail, the pop-in and the gap
    /// above the pet, grows and shrinks with the pet. The core's Mac numbers are unchanged; the factor is applied only
    /// here, and medium (factor 1) is drawn exactly as the Mac draws it.</remarks>
    public static double SizeFactor(PetSize size) => size.WalkHeightPoints / PetSize.Medium.WalkHeightPoints;

    /// <summary>Physical pixels per bubble pixel at display <paramref name="scale"/> for a pet of
    /// <paramref name="size"/>: the Mac's <see cref="BubbleRaster.PointsPerPixel"/> (2) points per bubble pixel times
    /// the scale times <see cref="SizeFactor"/>, rounded half away from zero to a whole number, at least 1. Medium:
    /// 100 % → 2, 125 % → 3, 150 % → 3, 175 % → 4, 200 % → 4; small at 100 % → 1, large at 100 % → 3. Whole, so every
    /// bubble pixel is a square of whole physical pixels and the text is rasterized at that scale directly, never
    /// stretched; the nearest whole number keeps the bubble within half a physical pixel per bubble pixel of the exact
    /// size, ties (medium at 125 %) going to the larger, more legible size. Capped at
    /// <see cref="MaxPixelsPerBubblePixel"/> (6): the Mac fixtures prove the text pixel for pixel at 1 to 6 only, so
    /// above that the bubble stays at 6 and is a little smaller than the exact size.</summary>
    public static int PixelsPerBubblePixel(double scale, PetSize size)
    {
        var exact = BubbleRaster.PointsPerPixel * scale * SizeFactor(size);
        if (!double.IsFinite(exact) || exact < 1)
        {
            return 1;
        }
        return (int)Math.Min(Math.Round(exact, MidpointRounding.AwayFromZero), MaxPixelsPerBubblePixel);
    }

    /// <summary>The largest <see cref="PixelsPerBubblePixel"/>: the largest scale the Mac fixtures cover.</summary>
    public const int MaxPixelsPerBubblePixel = 6;

    /// <summary>Places a bubble <paramref name="width"/> × <paramref name="height"/> bubble pixels above the head half
    /// of <paramref name="poseRect"/> (core points; Swift <c>BubbleLayout.headArea(of: poseRect, facing:)</c>),
    /// <see cref="Gap"/> points times <see cref="SizeFactor"/> above it, kept inside the work area, the tail centred on
    /// the head when the caps allow. Drawn at <see cref="PixelsPerBubblePixel"/> for the pet's
    /// <paramref name="size"/>.</summary>
    /// <param name="tailWidth">The art's tail width in bubble pixels.</param>
    /// <param name="capInset">The art's cap width in bubble pixels, which the tail stays inside of.</param>
    public static Result Place(ScreenSpace space, PetSize size, RectD poseRect, Facing facing, int width, int height, int tailWidth,
                               int capInset)
    {
        ArgumentNullException.ThrowIfNull(space);
        var perPixel = PixelsPerBubblePixel(space.Scale, size);
        var pixelSize = new ScreenPixelSize(Math.Max(width, 1) * perPixel, Math.Max(height, 1) * perPixel);
        var head = BubbleLayout.HeadArea(space.ToPixelSpace(poseRect), facing);
        var placement = BubbleLayout.Place(head, new SizeD(pixelSize.Width, pixelSize.Height),
            tailWidth: tailWidth * perPixel, bodyInset: capInset * perPixel,
            gap: Math.Ceiling(Gap * space.Scale * SizeFactor(size)),
            screen: space.WorkAreaPixelSpace);
        // Swift: Int((placement.tailX / points).rounded()).
        // The gap is whole pixels rounded up (review M-1): pixel space has y <= 0 on the primary monitor, where
        // BubbleLayout's half-away rounding of a .5 gap would round down; the Mac, in positive points, rounds it up.
        // A pose rect that is not finite cannot happen from a laid-out pet; the art clamps the tail anyway.
        var tailX = double.IsFinite(placement.TailX)
            ? (int)Math.Round(placement.TailX / perPixel, MidpointRounding.AwayFromZero)
            : capInset;
        var position = ScreenSpace.PixelSpaceTopLeft(placement.Origin, pixelSize.Height);
        return new Result(position, pixelSize, tailX, perPixel);
    }
}

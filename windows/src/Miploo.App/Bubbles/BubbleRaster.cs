using Miploo.App.Shell;
using Miploo.Core;
using SkiaSharp;

namespace Miploo.App.Bubbles;

/// <summary>Draws speech bubbles into bitmaps exactly as the Mac does (Swift <c>BubbleDrawing</c>, BubbleView.swift):
/// the art composed at the bubble's width with the tail at its x, the line in the art's ink colour, centred in the
/// cream body, capitals optically centred in the cream rows. Sizes are in bubble pixels; images are
/// <c>scale</c> device pixels per bubble pixel, and the text is rasterized at that scale (the font's few half-pixel
/// details, breve and cedilla, keep their shape at scale 2 and up).</summary>
/// <remarks>Immutable once loaded: every render makes a new image. The app uses it from the UI thread. Skia is used
/// here only to decode the sprite PNG; the text comes from the font's tables (<see cref="PixelFont"/>).</remarks>
public sealed class BubbleRaster : IDisposable
{
    /// <summary>Screen points (Windows: DIPs) per bubble pixel, whatever the pet size.</summary>
    public const int PointsPerPixel = 2;

    /// <summary>Cream pixels between the body's edge and the text, left and right.</summary>
    public const int TextPadding = 5;

    /// <summary>Manifest resource names of the embedded sprite and font (see the app's project file).</summary>
    public const string SpriteResource = "Miploo.Bubble.png";

    /// <inheritdoc cref="SpriteResource"/>
    public const string FontResource = "Miploo.PixelifySans.ttf";

    public BubbleRaster(BubbleArt art, PixelFont font)
    {
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(font);
        Art = art;
        Font = font;
    }

    public BubbleArt Art { get; }

    public PixelFont Font { get; }

    /// <summary>The sprite and font embedded in the app.</summary>
    /// <exception cref="InvalidDataException">A resource is missing or cannot be read; the app then shows no bubbles,
    /// as the Mac does without <c>bubble.png</c>.</exception>
    public static BubbleRaster LoadBundled()
    {
        var assembly = typeof(BubbleRaster).Assembly;
        RgbaImage sprite;
        using (var stream = assembly.GetManifestResourceStream(SpriteResource)
                            ?? throw new InvalidDataException($"The resource {SpriteResource} is missing."))
        {
            sprite = DecodePng(stream);
        }
        var art = BubbleArt.Load(sprite);
        using var fontStream = assembly.GetManifestResourceStream(FontResource)
                               ?? throw new InvalidDataException($"The resource {FontResource} is missing.");
        return new BubbleRaster(art, PixelFont.Load(fontStream));
    }

    /// <summary>Whether every Unicode scalar of <paramref name="text"/> is in the font (lines that are not are never
    /// spoken).</summary>
    public bool CanDraw(string text) => Font.CanDraw(text);

    /// <summary><paramref name="text"/> laid out and rasterized at <paramref name="scale"/> device pixels per font
    /// pixel (one font pixel is one bubble pixel).</summary>
    public BubbleText Layout(string text, int scale) => new(text, scale, Font);

    /// <summary>Bubble width in bubble pixels for <paramref name="text"/> (Swift <c>BubbleDrawing.width(for:art:)</c>).</summary>
    public int WidthFor(BubbleText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Math.Max(Art.MinimumWidth, Art.LeftEdge + TextPadding + text.Width + TextPadding + Art.RightEdge);
    }

    /// <summary>The bubble's size in bubble pixels, tail included (what <c>BubbleLayout</c> is given, times
    /// <see cref="PointsPerPixel"/>), for <paramref name="text"/> laid out at <paramref name="scale"/>.</summary>
    public (int Width, int Height) SizeFor(string text, int scale = 1) => (WidthFor(Layout(text, scale)), Art.Height);

    /// <summary>The bubble for <paramref name="text"/> with its first <paramref name="visible"/> characters (all when
    /// null), the tail's left edge at <paramref name="tailX"/> (kept between the caps; centred when null), at
    /// <paramref name="scale"/> device pixels per bubble pixel.</summary>
    public RgbaImage Render(string text, int? tailX = null, int scale = 1, int? visible = null) =>
        Render(Layout(text, scale), tailX, visible);

    /// <summary>As <see cref="Render(string, int?, int, int?)"/> with a layout made earlier, at its scale (Swift
    /// <c>BubbleDrawing.image</c>, stage <c>.text</c>).</summary>
    public RgbaImage Render(BubbleText text, int? tailX = null, int? visible = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var scale = text.Scale;
        var width = WidthFor(text);
        var image = Art.Image(width, tailX ?? CentredTailX(width), scale);
        var inner = width - Art.LeftEdge - Art.RightEdge;
        var left = Art.LeftEdge + (inner - text.Width) / 2;
        var capTop = Art.TextRowsFirst + (Art.TextRowCount - Font.CapHeight) / 2;
        var baselineFromTop = capTop + Font.CapHeight;
        var ink = Art.Ink;
        text.Draw(image, visible ?? text.Count, left * scale, baselineFromTop * scale, (ink.R, ink.G, ink.B, 255));
        return image;
    }

    /// <summary>The pop-in image (Swift stage <c>.popIn</c>): the whole bubble's canvas, <paramref name="width"/> x
    /// <see cref="BubbleArt.Height"/> bubble pixels at <paramref name="scale"/>, holding the bubble at half the scale
    /// (at least one device pixel per bubble pixel), no text, its bottom on the canvas's bottom and the tail's tip
    /// where the full bubble's tip will be; what falls outside the canvas is cut off.</summary>
    public RgbaImage RenderPopIn(int width, int tailX, int scale)
    {
        scale = Math.Max(scale, 1);
        var canvasWidth = Math.Max(width, 0) * scale;
        var canvasHeight = Art.Height * scale;
        var canvas = new RgbaImage(canvasWidth, canvasHeight, new byte[canvasWidth * canvasHeight * 4]);
        var half = Math.Max(scale / 2, 1);
        var small = Art.Image(width, tailX, half);
        var tip = tailX + Art.TailTip;
        var x = (int)Math.Round(tip * scale - tip * half, MidpointRounding.AwayFromZero);
        var y = canvasHeight - small.Height;
        for (var row = 0; row < small.Height; row++)
        {
            var targetRow = y + row;
            if (targetRow < 0 || targetRow >= canvasHeight)
            {
                continue;
            }
            for (var column = 0; column < small.Width; column++)
            {
                var targetColumn = x + column;
                var pixel = small.Pixel(column, row);
                if (targetColumn >= 0 && targetColumn < canvasWidth && pixel.A != 0)
                {
                    canvas.SetPixel(targetColumn, targetRow, pixel);
                }
            }
        }
        return canvas;
    }

    /// <summary><paramref name="image"/> stretched by <paramref name="factor"/> on both axes to whole pixels (each size
    /// rounded half away from zero, at least one), with the integer nearest-neighbour model of
    /// <see cref="FrameBitmaps.Scaled"/>: for a display whose device pixels per bubble pixel are not a whole number,
    /// render at a whole scale and stretch the rest. The same image when the factor is 1.</summary>
    public static RgbaImage Scaled(RgbaImage image, double factor)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!double.IsFinite(factor) || factor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor, "The factor must be a positive number.");
        }
        var width = Math.Max(1, (int)Math.Round(image.Width * factor, MidpointRounding.AwayFromZero));
        var height = Math.Max(1, (int)Math.Round(image.Height * factor, MidpointRounding.AwayFromZero));
        return FrameBitmaps.Scaled(image, width, height);
    }

    public void Dispose() => Font.Dispose();

    /// <summary>The tail's left edge when none is given: centred under the body.</summary>
    private int CentredTailX(int width) => (width - Art.TailWidth) / 2;

    /// <summary>Decodes a PNG to straight RGBA (the sprite has only fully opaque and fully clear pixels).</summary>
    private static RgbaImage DecodePng(Stream stream)
    {
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        using var data = SKData.CreateCopy(copy.ToArray());
        using var codec = data is null ? null : SKCodec.Create(data);
        if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0)
        {
            throw new InvalidDataException("The bubble sprite cannot be decoded.");
        }
        using var srgb = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul, srgb);
        var pixels = new byte[info.Width * info.Height * 4];
        if (codec.GetPixels(info, pixels) != SKCodecResult.Success)
        {
            throw new InvalidDataException("The bubble sprite cannot be decoded.");
        }
        return new RgbaImage(info.Width, info.Height, pixels);
    }
}

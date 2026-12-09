using Miploo.Core;

namespace Miploo.App.Views.Tour;

/// <summary>One cell of a <see cref="PixelCanvas"/>: nothing, or one of the card's three colours (Swift
/// <c>PixelCanvas.Color</c>).</summary>
public enum PixelColor : byte
{
    Clear,
    Ink,
    Paper,
    Lilac,
}

/// <summary>The card's pixel drawing (Swift <c>PixelCanvas</c>, TourCardArt.swift:6-110): a grid of card pixels in the
/// speech bubble's three colours, drawn with hard edges, each card pixel a square of whole device pixels. Rows are
/// counted from the top.</summary>
public sealed class PixelCanvas
{
    private readonly PixelColor[] _cells;

    /// <summary>At least one pixel each way (Swift <c>max(width, 1)</c>).</summary>
    public PixelCanvas(int width, int height)
    {
        Width = Math.Max(width, 1);
        Height = Math.Max(height, 1);
        _cells = new PixelColor[Width * Height];
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Outside the canvas: reads clear, writes are dropped.</summary>
    public PixelColor this[int x, int y]
    {
        get => Contains(x, y) ? _cells[y * Width + x] : PixelColor.Clear;
        set
        {
            if (Contains(x, y))
            {
                _cells[y * Width + x] = value;
            }
        }
    }

    public bool Contains(int x, int y) => x >= 0 && x < Width && y >= 0 && y < Height;

    public void Fill(int x, int y, int width, int height, PixelColor color)
    {
        for (var row = y; row < y + height; row++)
        {
            for (var column = x; column < x + width; column++)
            {
                this[column, row] = color;
            }
        }
    }

    /// <summary>Fills <paramref name="inside"/> with paper, its edge (any of the four neighbours outside) with ink and
    /// the paper pixels just inside the right and bottom ink with lilac, as the bubble does (Swift
    /// <c>paintShape</c>).</summary>
    public void PaintShape(Func<int, int, bool> inside)
    {
        ArgumentNullException.ThrowIfNull(inside);
        bool IsEdge(int x, int y) =>
            inside(x, y) && (!inside(x - 1, y) || !inside(x + 1, y) || !inside(x, y - 1) || !inside(x, y + 1));
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (!inside(x, y))
                {
                    continue;
                }
                this[x, y] = IsEdge(x, y) ? PixelColor.Ink
                    : IsEdge(x + 1, y) || IsEdge(x, y + 1) ? PixelColor.Lilac
                    : PixelColor.Paper;
            }
        }
    }

    /// <summary>Each card pixel as a <paramref name="scale"/> × <paramref name="scale"/> block of device pixels
    /// (straight RGBA, rows from the top), then <paramref name="overlay"/> on top (Swift <c>image(scale:overlay:)</c>,
    /// whose context is y-up; the text drawing here takes rows from the top).</summary>
    public RgbaImage Image(int scale, Action<RgbaImage>? overlay = null)
    {
        scale = Math.Max(scale, 1);
        var image = new RgbaImage(Width * scale, Height * scale, (0, 0, 0, 0));
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (ColorOf(this[x, y]) is not { } color)
                {
                    continue;
                }
                for (var dy = 0; dy < scale; dy++)
                {
                    for (var dx = 0; dx < scale; dx++)
                    {
                        image.SetPixel(x * scale + dx, y * scale + dy, color);
                    }
                }
            }
        }
        overlay?.Invoke(image);
        return image;
    }

    /// <summary>The colour of a cell; null for clear.</summary>
    public static (byte R, byte G, byte B, byte A)? ColorOf(PixelColor color) => color switch
    {
        PixelColor.Ink => TourCardArt.Ink,
        PixelColor.Paper => TourCardArt.Paper,
        PixelColor.Lilac => TourCardArt.Lilac,
        _ => null,
    };
}

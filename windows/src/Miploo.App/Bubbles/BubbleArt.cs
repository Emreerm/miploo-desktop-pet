using Miploo.Core;

namespace Miploo.App.Bubbles;

/// <summary>The speech bubble sprite (<c>bubble.png</c>, one pixel per bubble pixel) cut into a left cap, a one-column
/// middle that repeats, a right cap and the tail (Swift <c>BubbleArt</c>). The tail's columns are replaced by the plain
/// bottom edge, so the tail can be laid back at any x. Composes bubbles of any width at an integer scale with
/// nearest-neighbour pixels. Coordinates are in bubble pixels, rows counted from the top.</summary>
public sealed class BubbleArt
{
    /// <summary>One straight-alpha RGBA pixel; opaque from alpha 128.</summary>
    public readonly record struct Pixel(byte R, byte G, byte B, byte A)
    {
        public static readonly Pixel Clear = new(0, 0, 0, 0);

        public bool IsOpaque => A >= 128;
    }

    private readonly Pixel[][] _leftCap;   // columns
    private readonly Pixel[] _middle;
    private readonly Pixel[][] _rightCap;
    private readonly Pixel[][] _tail;      // columns, rows TailTop..<Height
    private readonly int _tailTop;

    private BubbleArt(Pixel[][] columns)
    {
        if (columns.Length < 3 || columns[0].Length < 3)
        {
            throw Unexpected();
        }
        var rows = columns[0].Length;
        var plain = PlainColumn(columns);
        var bodyBottom = Array.FindLastIndex(plain, p => p.IsOpaque);
        var textTop = Array.FindIndex(plain, p => p.IsOpaque && p != plain[0]);
        if (bodyBottom < 0 || textTop < 0)
        {
            throw Unexpected();
        }
        var fill = plain[textTop];
        var tailColumns = Enumerable.Range(0, columns.Length)
            .Where(c => columns[c].Skip(bodyBottom + 1).Any(p => p.IsOpaque)).ToList();
        if (tailColumns.Count == 0)
        {
            throw Unexpected();
        }
        int tailStart = tailColumns[0], tailEnd = tailColumns[^1];
        var tailTop = Enumerable.Range(0, rows)
            .Select(r => (int?)r)
            .FirstOrDefault(r => tailColumns.Any(c => columns[c][r!.Value] != plain[r.Value]));
        if (tailTop is null)
        {
            throw Unexpected();
        }
        bool IsPlain(int c) => !(c >= tailStart && c <= tailEnd) && columns[c].AsSpan().SequenceEqual(plain);
        var leftWidth = Enumerable.Range(0, columns.Length).Select(c => (int?)c).FirstOrDefault(c => IsPlain(c!.Value));
        var lastPlain = Enumerable.Range(0, columns.Length).Select(c => (int?)c).LastOrDefault(c => IsPlain(c!.Value));
        if (leftWidth is null || lastPlain is null || leftWidth >= tailStart || lastPlain <= tailEnd)
        {
            throw Unexpected();
        }
        var tailPiece = columns[tailStart..(tailEnd + 1)].Select(column => column[tailTop.Value..]).ToArray();
        var tipRow = tailPiece.Select(column => Array.FindLastIndex(column, p => p.IsOpaque)).Max();
        var tips = Enumerable.Range(0, tailPiece.Length)
            .Where(i => Array.FindLastIndex(tailPiece[i], p => p.IsOpaque) == tipRow).ToList();
        if (tips.Count == 0)
        {
            throw Unexpected();
        }
        var lastFill = Array.LastIndexOf(plain, fill);
        var textRowsLast = lastFill >= 0 ? lastFill : textTop;
        var middleRow = (textTop + textRowsLast) / 2;

        Height = rows;
        _leftCap = columns[..leftWidth.Value];
        _middle = plain;
        _rightCap = columns[(lastPlain.Value + 1)..];
        _tail = tailPiece;
        _tailTop = tailTop.Value;
        TailWidth = tailPiece.Length;
        TailTip = (tips[0] + tips[^1] + 1) / 2.0;
        TextRowsFirst = textTop;
        TextRowsLast = textRowsLast;
        var leftFill = Array.FindIndex(_leftCap, column => column[middleRow] == fill);
        LeftEdge = leftFill >= 0 ? leftFill : _leftCap.Length;
        RightEdge = _rightCap.Length - 1 - Array.FindLastIndex(_rightCap, column => column[middleRow] == fill);
        Ink = plain[0];
    }

    /// <summary>Height of every composed bubble, tail included.</summary>
    public int Height { get; }

    /// <summary>Width of the tail piece.</summary>
    public int TailWidth { get; }

    /// <summary>Centre of the tail's tip (its lowest opaque pixels) from the tail piece's left edge, in bubble
    /// pixels.</summary>
    public double TailTip { get; }

    /// <summary>Widest cap: the tail stays at least this far from either end.</summary>
    public int CapInset => Math.Max(_leftCap.Length, _rightCap.Length);

    /// <summary>First of the body rows the text may use: the cream rows of the plain column (the shadow row does not
    /// count).</summary>
    public int TextRowsFirst { get; }

    /// <summary>Last of the text rows (inclusive).</summary>
    public int TextRowsLast { get; }

    /// <summary>Number of text rows.</summary>
    public int TextRowCount => TextRowsLast - TextRowsFirst + 1;

    /// <summary>Columns at the left edge that are not cream in the text rows (outline, shadow).</summary>
    public int LeftEdge { get; }

    /// <summary>Columns at the right edge that are not cream in the text rows (outline, shadow).</summary>
    public int RightEdge { get; }

    /// <summary>The outline colour, used for the text.</summary>
    public Pixel Ink { get; }

    /// <summary>Narrowest bubble that still fits both caps and the tail between them.</summary>
    public int MinimumWidth => 2 * CapInset + TailWidth;

    /// <summary>Cuts <paramref name="sprite"/> (straight RGBA, one pixel per bubble pixel).</summary>
    /// <exception cref="InvalidDataException">The sprite does not have the expected shape (Swift
    /// <c>LoadError.unexpectedShape</c>).</exception>
    public static BubbleArt Load(RgbaImage sprite)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        return new BubbleArt(Columns(sprite));
    }

    /// <summary>The tail's left edge for a requested one: kept between the caps of a bubble
    /// <paramref name="width"/> wide (Swift: inside <c>image(width:tailX:scale:)</c>).</summary>
    public int ClampedTailX(int width, int tailX)
    {
        var actual = Math.Max(width, MinimumWidth);
        return Math.Min(Math.Max(tailX, CapInset), actual - CapInset - TailWidth);
    }

    /// <summary>The bubble <paramref name="width"/> bubble pixels wide (at least <see cref="MinimumWidth"/>) with the
    /// tail's left edge at <paramref name="tailX"/> (kept between the caps), one image pixel per bubble pixel.</summary>
    public RgbaImage Compose(int width, int tailX) => Image(width, tailX, 1);

    /// <summary>As <see cref="Compose"/>, each bubble pixel a <paramref name="scale"/> x <paramref name="scale"/>
    /// block (at least 1); pixels that are not opaque come out fully clear.</summary>
    public RgbaImage Image(int width, int tailX, int scale)
    {
        scale = Math.Max(scale, 1);
        var actualWidth = Math.Max(width, MinimumWidth);
        var tail = ClampedTailX(width, tailX);
        var columns = new List<Pixel[]>(actualWidth);
        columns.AddRange(_leftCap);
        for (var i = 0; i < actualWidth - _leftCap.Length - _rightCap.Length; i++)
        {
            columns.Add(_middle);
        }
        columns.AddRange(_rightCap);
        for (var offset = 0; offset < _tail.Length; offset++)
        {
            var column = (Pixel[])columns[tail + offset].Clone();
            Array.Copy(_tail[offset], 0, column, _tailTop, _tail[offset].Length);
            columns[tail + offset] = column;
        }
        return Render(columns, scale);
    }

    /// <summary>The column most body columns share: the longest run of equal adjacent columns.</summary>
    private static Pixel[] PlainColumn(Pixel[][] columns)
    {
        Pixel[] best = [];
        var bestCount = 0;
        var index = 0;
        while (index < columns.Length)
        {
            var end = index;
            while (end + 1 < columns.Length && columns[end + 1].AsSpan().SequenceEqual(columns[index]))
            {
                end++;
            }
            if (end - index + 1 > bestCount)
            {
                best = columns[index];
                bestCount = end - index + 1;
            }
            index = end + 1;
        }
        if (bestCount < 2)
        {
            throw Unexpected();
        }
        return best;
    }

    /// <summary>The sprite as columns. Swift draws it into a premultiplied context and keeps the premultiplied bytes
    /// of pixels with alpha ≥ 128 as opaque colours; the sprite holds only fully opaque or fully clear pixels, where
    /// that is the straight colour. A partly transparent pixel is premultiplied the same way here.</summary>
    private static Pixel[][] Columns(RgbaImage image)
    {
        var columns = new Pixel[image.Width][];
        for (var x = 0; x < image.Width; x++)
        {
            columns[x] = new Pixel[image.Height];
            for (var y = 0; y < image.Height; y++)
            {
                var (r, g, b, a) = image.Pixel(x, y);
                columns[x][y] = a >= 128
                    ? new Pixel(Premultiply(r, a), Premultiply(g, a), Premultiply(b, a), 255)
                    : Pixel.Clear;
            }
        }
        return columns;
    }

    private static byte Premultiply(byte channel, byte alpha) =>
        alpha == 255 ? channel : (byte)((channel * alpha + 127) / 255);

    private static RgbaImage Render(List<Pixel[]> columns, int scale)
    {
        var rows = columns.Count > 0 ? columns[0].Length : 0;
        var width = columns.Count * scale;
        var height = rows * scale;
        var bytes = new byte[width * height * 4];
        for (var x = 0; x < columns.Count; x++)
        {
            for (var y = 0; y < rows; y++)
            {
                var pixel = columns[x][y];
                if (!pixel.IsOpaque)
                {
                    continue;
                }
                for (var dy = 0; dy < scale; dy++)
                {
                    var i = ((y * scale + dy) * width + x * scale) * 4;
                    for (var dx = 0; dx < scale; dx++, i += 4)
                    {
                        bytes[i] = pixel.R;
                        bytes[i + 1] = pixel.G;
                        bytes[i + 2] = pixel.B;
                        bytes[i + 3] = 255;
                    }
                }
            }
        }
        return new RgbaImage(width, height, bytes);
    }

    private static InvalidDataException Unexpected() => new("The bubble sprite does not have the expected shape.");
}

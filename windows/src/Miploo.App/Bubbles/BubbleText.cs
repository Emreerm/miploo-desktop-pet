using System.Globalization;

namespace Miploo.App.Bubbles;

/// <summary>One line laid out on whole font pixels and rasterized at one scale (Swift <c>BubbleText</c>): each
/// character (grapheme cluster, Swift <c>Character</c>) starts at a whole font pixel and advances by its rounded width,
/// so the reveal never shifts what is already shown. All glyphs of one character are drawn at its origin.</summary>
public sealed class BubbleText
{
    private readonly IReadOnlyList<IReadOnlyList<PixelRun>> _characters;

    public BubbleText(string text, int scale, PixelFont font)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(font);
        scale = Math.Max(scale, 1);
        Text = text;
        Scale = scale;
        var placed = new List<IReadOnlyList<PixelRun>>();
        var cache = new Dictionary<string, (IReadOnlyList<PixelRun> Pixels, int Advance)>(StringComparer.Ordinal);
        var x = 0;
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            var character = elements.GetTextElement();
            if (!cache.TryGetValue(character, out var shape))
            {
                var glyphs = font.Glyphs(character);
                shape = (font.Pixels(glyphs, scale), font.Advance(glyphs));
                cache[character] = shape;
            }
            var offset = x * scale;
            placed.Add(shape.Pixels.Select(run => run with { X = run.X + offset }).ToList());
            x += shape.Advance;
        }
        var ink = PixelFont.Ink(placed.SelectMany(runs => runs));
        // Shift so the first ink column is at a whole font pixel's left edge.
        var left = ink is { } box ? FloorDiv(box.MinX, scale) : 0;
        _characters = placed
            .Select(runs => (IReadOnlyList<PixelRun>)runs.Select(run => run with { X = run.X - left * scale }).ToList())
            .ToList();
        Width = ink is { } b ? CeilDiv(b.MaxX, scale) - left : 0;
    }

    public string Text { get; }

    /// <summary>Device pixels per font pixel this layout was rasterized for.</summary>
    public int Scale { get; }

    /// <summary>Ink width in font pixels.</summary>
    public int Width { get; }

    /// <summary>Characters (grapheme clusters), as <c>SpeechSession</c> counts them.</summary>
    public int Count => _characters.Count;

    /// <summary>Character <paramref name="index"/>'s filled device pixels: x from the line's first ink pixel, y up
    /// from the baseline.</summary>
    public IReadOnlyList<PixelRun> Character(int index) => _characters[index];

    /// <summary>Fills the first <paramref name="visible"/> characters into <paramref name="image"/> (straight RGBA,
    /// rows from the top) in <paramref name="color"/>, the first ink pixel at column <paramref name="left"/> and the
    /// baseline under row <paramref name="baselineFromTop"/> − 1, in device pixels; pixels outside the image are
    /// skipped (Swift <c>draw(in:visible:origin:color:)</c>, whose y-up origin is image height − baseline).</summary>
    internal void Draw(Miploo.Core.RgbaImage image, int visible, int left, int baselineFromTop,
        (byte R, byte G, byte B, byte A) color)
    {
        ArgumentNullException.ThrowIfNull(image);
        var count = Math.Clamp(visible, 0, _characters.Count);
        for (var i = 0; i < count; i++)
        {
            foreach (var run in _characters[i])
            {
                // A run in row r (y up, row 0 just above the baseline) covers image row baseline − 1 − r.
                var y = baselineFromTop - 1 - run.Y;
                if (y < 0 || y >= image.Height)
                {
                    continue;
                }
                var from = Math.Max(left + run.X, 0);
                var to = Math.Min(left + run.X + run.Width, image.Width);
                for (var x = from; x < to; x++)
                {
                    image.SetPixel(x, y, color);
                }
            }
        }
    }

    private static int FloorDiv(int value, int divisor) => (int)Math.Floor((double)value / divisor);

    private static int CeilDiv(int value, int divisor) => (int)Math.Ceiling((double)value / divisor);
}

using System.Buffers;
using System.Globalization;
using System.Text;
using SkiaSharp;

namespace Miploo.App.Bubbles;

/// <summary>One filled run of device pixels, one pixel high: <see cref="Width"/> pixels from column <see cref="X"/>
/// in row <see cref="Y"/>. Rows count up from the baseline (row 0 is the first row above it), as in the Swift code's
/// y-up <c>CGRect</c>s.</summary>
public readonly record struct PixelRun(int X, int Y, int Width);

/// <summary>The bubble's font and its pixel grid (Swift <c>PixelFont</c>, BubbleText.swift). Pixelify Sans builds
/// every glyph from squares 90.75 font units wide, on a grid that starts 60 units right of the glyph origin and 12
/// units below the baseline; each square overlaps its neighbours by about 10 units. Glyphs are rasterized here from
/// their outlines: each device pixel whose centre lies inside the outline (winding rule) is filled, on a grid shifted
/// by half the overlap, origin (60 + 5, −12 + 4.5) units. No anti-aliasing, no hinting, no shaping: each character
/// maps to glyphs one Unicode scalar at a time, as <c>CTFontGetGlyphsForCharacters</c> does, through the
/// font's own cmap (<see cref="FontCmap"/>), never through the platform's font backend.</summary>
/// <remarks>The Mac falls back to the system monospaced font when Pixelify Sans cannot be registered; this edition
/// has no fallback: <see cref="Load"/> throws and the app shows no bubbles (see <see cref="BubbleRaster.Bundled"/>).
/// Not thread-safe (one Skia font object): use it from one thread, the UI thread in the app.</remarks>
public sealed class PixelFont : IDisposable
{
    /// <summary>Font units per font pixel.</summary>
    public const double UnitsPerPixel = 90.75;

    /// <summary>The pixel grid's origin relative to the glyph origin, in font units, y up.</summary>
    public const double GridOriginX = 60 + 5;

    /// <inheritdoc cref="GridOriginX"/>
    public const double GridOriginY = -12 + 4.5;

    private readonly SKTypeface _typeface;
    private readonly FontCmap _cmap;
    private readonly SKFont _font;
    private readonly Dictionary<ushort, SKPath?> _paths = [];

    private PixelFont(SKTypeface typeface, FontCmap cmap)
    {
        _typeface = typeface;
        _cmap = cmap;
        UnitsPerEm = typeface.UnitsPerEm;
        // One path unit per font unit (Swift: the font at size unitsPerEm). Linear metrics and no hinting, so
        // advances and outlines are the font's own numbers.
        _font = new SKFont(typeface, UnitsPerEm)
        {
            Hinting = SKFontHinting.None,
            LinearMetrics = true,
            Subpixel = true,
            Edging = SKFontEdging.Alias,
            Embolden = false,
            ScaleX = 1,
            SkewX = 0,
        };
        CapHeight = 1;
        var ink = Ink(Pixels(Glyphs("H"), 1));
        CapHeight = ink is { } box ? Math.Max(1, box.MaxY) : 1;
    }

    /// <summary>The font's units per em (Pixelify Sans: 1000).</summary>
    public int UnitsPerEm { get; }

    /// <summary>Height of a capital letter in font pixels, measured once from "H".</summary>
    public int CapHeight { get; }

    /// <summary>Reads a TrueType font (Pixelify Sans) from <paramref name="ttf"/>; the stream is read to its end and
    /// not kept. A variable font gives its default instance, which for Pixelify Sans is Regular (400), the instance
    /// the Mac uses (PostScript name <c>PixelifySans-Regular</c>); the parity fixtures prove the outlines match.</summary>
    /// <exception cref="InvalidDataException">The data is not a font Skia can read, its character map is malformed
    /// (<see cref="FontCmap.Parse"/>), or it has no glyph for "H".</exception>
    public static PixelFont Load(Stream ttf)
    {
        ArgumentNullException.ThrowIfNull(ttf);
        using var copy = new MemoryStream();
        ttf.CopyTo(copy);
        var bytes = copy.ToArray();
        // Characters map to glyphs through the font's own cmap, read here on every platform; Skia only gives the
        // outlines and advances of glyph ids.
        var cmap = FontCmap.Parse(bytes);
        using var data = SKData.CreateCopy(bytes);
        var typeface = data is null ? null : SKTypeface.FromData(data);
        if (typeface is null || typeface.UnitsPerEm <= 0)
        {
            typeface?.Dispose();
            throw new InvalidDataException("The bubble font cannot be read.");
        }
        PixelFont? font = null;
        try
        {
            font = new PixelFont(typeface, cmap);
            if (font.Glyphs("H").Count == 0)
            {
                throw new InvalidDataException("The bubble font has no capital H.");
            }
            return font;
        }
        catch
        {
            if (font is null)
            {
                typeface.Dispose();
            }
            else
            {
                font.Dispose();
            }
            throw;
        }
    }

    /// <summary>Whether the font has a glyph for every Unicode scalar of <paramref name="text"/> (Swift
    /// <c>PetController.canDraw</c>: <c>CTFontCopyCharacterSet</c> contains every scalar). True for the empty string.
    /// An unpaired surrogate is not a scalar the font has.</summary>
    public bool CanDraw(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var scalar in Scalars(text))
        {
            if (scalar < 0 || Glyph(scalar) == 0)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Advance of <paramref name="text"/> in whole font pixels: each character (grapheme cluster) advances
    /// by its own rounded width, as <see cref="BubbleText"/> lays it out.</summary>
    public int Advance(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var total = 0;
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            total += Advance(Glyphs(elements.GetTextElement()));
        }
        return total;
    }

    /// <summary>The glyphs of one character (grapheme cluster), one per Unicode scalar the font maps, in order; scalars
    /// the font lacks are left out (Swift <c>glyphs(for:)</c>, which drops glyph 0).</summary>
    public IReadOnlyList<ushort> Glyphs(string character)
    {
        ArgumentNullException.ThrowIfNull(character);
        var glyphs = new List<ushort>();
        foreach (var scalar in Scalars(character))
        {
            if (scalar < 0)
            {
                continue; // an unpaired surrogate: no scalar, no glyph
            }
            var glyph = Glyph(scalar);
            if (glyph != 0)
            {
                glyphs.Add(glyph);
            }
        }
        return glyphs;
    }

    /// <summary>Advance of <paramref name="glyphs"/> drawn together, in whole font pixels, at least one (Swift
    /// <c>advance(of:)</c>: the sum in font units over 90.75, rounded half away from zero).</summary>
    public int Advance(IReadOnlyList<ushort> glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        double units = 0;
        if (glyphs.Count > 0)
        {
            var widths = _font.GetGlyphWidths(glyphs.ToArray());
            foreach (var width in widths)
            {
                units += width;
            }
        }
        return Math.Max(1, (int)Math.Round(units / UnitsPerPixel, MidpointRounding.AwayFromZero));
    }

    /// <summary>Filled device pixels of <paramref name="glyphs"/> (all drawn at the same origin) at
    /// <paramref name="scale"/> device pixels per font pixel, as one-pixel-high runs; x from the grid origin, y up from
    /// the baseline (Swift <c>pixels(of:scale:)</c>, the same arithmetic in doubles).</summary>
    public IReadOnlyList<PixelRun> Pixels(IReadOnlyList<ushort> glyphs, int scale)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        var perUnit = (double)Math.Max(scale, 1) / UnitsPerPixel;
        var runs = new List<PixelRun>();
        foreach (var glyph in glyphs)
        {
            var path = Path(glyph);
            if (path is null)
            {
                continue;
            }
            // Skia's glyph paths are y-down; the grid is y-up as in Core Text: y_up = −y_skia.
            var bounds = path.TightBounds;
            double minX = bounds.Left, maxX = bounds.Right, minY = -bounds.Bottom, maxY = -bounds.Top;
            var firstColumn = (int)Math.Floor((minX - GridOriginX) * perUnit);
            var lastColumn = (int)Math.Ceiling((maxX - GridOriginX) * perUnit);
            var firstRow = (int)Math.Floor((minY - GridOriginY) * perUnit);
            var lastRow = (int)Math.Ceiling((maxY - GridOriginY) * perUnit);
            for (var row = firstRow; row <= lastRow; row++)
            {
                int? start = null;
                for (var column = firstColumn; column <= lastColumn + 1; column++)
                {
                    var x = (column + 0.5) / perUnit + GridOriginX;
                    var y = (row + 0.5) / perUnit + GridOriginY;
                    var inside = column <= lastColumn && path.Contains((float)x, (float)-y);
                    if (inside && start is null)
                    {
                        start = column;
                    }
                    if (!inside && start is { } first)
                    {
                        runs.Add(new PixelRun(first, row, column - first));
                        start = null;
                    }
                }
            }
        }
        return runs;
    }

    public void Dispose()
    {
        foreach (var path in _paths.Values)
        {
            path?.Dispose();
        }
        _paths.Clear();
        _font.Dispose();
        _typeface.Dispose();
    }

    /// <summary>The bounding box of <paramref name="runs"/> in pixels (x from the left edge of the first column,
    /// <c>MaxY</c> one past the top row), or null when there are none (Swift: the union of the rectangles,
    /// <c>CGRect.null</c> when empty).</summary>
    internal static (int MinX, int MaxX, int MinY, int MaxY)? Ink(IEnumerable<PixelRun> runs)
    {
        (int MinX, int MaxX, int MinY, int MaxY)? box = null;
        foreach (var run in runs)
        {
            if (run.Width <= 0)
            {
                continue;
            }
            box = box is { } b
                ? (Math.Min(b.MinX, run.X), Math.Max(b.MaxX, run.X + run.Width), Math.Min(b.MinY, run.Y),
                    Math.Max(b.MaxY, run.Y + 1))
                : (run.X, run.X + run.Width, run.Y, run.Y + 1);
        }
        return box;
    }

    /// <summary>Every Unicode scalar the font maps to a glyph (its cmap), the set <see cref="CanDraw"/> checks
    /// against.</summary>
    public IReadOnlySet<int> Characters => _cmap.Characters;

    private ushort Glyph(int codePoint) => _cmap.Glyph(codePoint);

    /// <summary>The outline of <paramref name="glyph"/> at one unit per font unit with its fill rule set to winding,
    /// or null when the glyph has no outline (a space); kept once read.</summary>
    private SKPath? Path(ushort glyph)
    {
        if (_paths.TryGetValue(glyph, out var cached))
        {
            return cached;
        }
        var path = _font.GetGlyphPath(glyph);
        if (path is not null && path.IsEmpty)
        {
            path.Dispose();
            path = null;
        }
        if (path is not null)
        {
            path.FillType = SKPathFillType.Winding;
        }
        _paths[glyph] = path;
        return path;
    }

    /// <summary>The Unicode scalars of <paramref name="text"/> in order; −1 for each unpaired surrogate (which
    /// <see cref="string.EnumerateRunes"/> would turn into U+FFFD, a character the font might have).</summary>
    private static IEnumerable<int> Scalars(string text)
    {
        for (var i = 0; i < text.Length;)
        {
            if (Rune.DecodeFromUtf16(text.AsSpan(i), out var rune, out var consumed) == OperationStatus.Done)
            {
                yield return rune.Value;
            }
            else
            {
                yield return -1;
            }
            i += Math.Max(consumed, 1);
        }
    }
}

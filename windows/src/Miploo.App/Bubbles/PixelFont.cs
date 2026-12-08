using System.Buffers;
using System.Globalization;
using System.Text;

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
/// maps to glyphs one Unicode scalar at a time, as <c>CTFontGetGlyphsForCharacters</c> does.
/// <para>Everything comes from the font file's own tables, never from a platform font backend (Core Text, DirectWrite,
/// FreeType), so the pixels are the same on every OS and OS build: the character map from <c>cmap</c>
/// (<see cref="FontCmap"/>), outlines and advances in font units from <c>glyf</c>/<c>hmtx</c>
/// (<see cref="FontGlyphs"/>). The fill test is a non-zero winding number over those polygons, in doubles.</para></summary>
/// <remarks>The Mac falls back to the system monospaced font when Pixelify Sans cannot be registered; this edition
/// has no fallback: <see cref="Load"/> throws and the app shows no bubbles (see
/// <see cref="BubbleRaster.LoadBundled"/>). Immutable after <see cref="Load"/>; <see cref="Dispose"/> does
/// nothing and stays for callers that dispose the raster.</remarks>
public sealed class PixelFont : IDisposable
{
    /// <summary>Font units per font pixel.</summary>
    public const double UnitsPerPixel = 90.75;

    /// <summary>The pixel grid's origin relative to the glyph origin, in font units, y up.</summary>
    public const double GridOriginX = 60 + 5;

    /// <inheritdoc cref="GridOriginX"/>
    public const double GridOriginY = -12 + 4.5;

    private readonly FontCmap _cmap;
    private readonly FontGlyphs _glyphs;

    private PixelFont(FontCmap cmap, FontGlyphs glyphs)
    {
        _cmap = cmap;
        _glyphs = glyphs;
        UnitsPerEm = glyphs.UnitsPerEm;
        CapHeight = 1;
        var ink = Ink(Pixels(Glyphs("H"), 1));
        CapHeight = ink is { } box ? Math.Max(1, box.MaxY) : 1;
    }

    /// <summary>The font's units per em (Pixelify Sans: 1000).</summary>
    public int UnitsPerEm { get; }

    /// <summary>Height of a capital letter in font pixels, measured once from "H".</summary>
    public int CapHeight { get; }

    /// <summary>Reads a TrueType font (Pixelify Sans) from <paramref name="ttf"/>; the stream is read to its end and
    /// not kept. A variable font's tables hold its default instance, which must be Regular (wght 400), the instance the
    /// Mac uses (PostScript name <c>PixelifySans-Regular</c>); the parity fixtures prove the pixels match.</summary>
    /// <exception cref="InvalidDataException">The data is not a TrueType font, a table is malformed, a glyph is not a
    /// polygon (<see cref="FontGlyphs.Read"/>), the default weight is not 400, or the font has no glyph for "H".
    /// </exception>
    public static PixelFont Load(Stream ttf)
    {
        ArgumentNullException.ThrowIfNull(ttf);
        using var copy = new MemoryStream();
        ttf.CopyTo(copy);
        var tables = FontTables.Read(copy.ToArray());
        var font = new PixelFont(FontCmap.Parse(tables), FontGlyphs.Read(tables));
        if (font.Glyphs("H").Count == 0)
        {
            throw new InvalidDataException("The bubble font has no capital H.");
        }
        return font;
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
        foreach (var glyph in glyphs)
        {
            units += _glyphs.Advance(glyph);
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
            var outline = _glyphs.Outline(glyph);
            if (outline.Count == 0)
            {
                continue;
            }
            // Font units, y up as in Core Text; the bounds of a polygon are those of its points.
            double minX = outline.Min(c => c.Min(p => p.X)), maxX = outline.Max(c => c.Max(p => p.X));
            double minY = outline.Min(c => c.Min(p => p.Y)), maxY = outline.Max(c => c.Max(p => p.Y));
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
                    var inside = column <= lastColumn && Winding(outline, x, y) != 0;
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
        // Nothing to release: no native object is held.
    }

    /// <summary>Winding number of the closed polygons around (<paramref name="x"/>, <paramref name="y"/>): each edge
    /// crossing the horizontal line through the point to its right counts +1 upward and −1 downward (an edge's lower
    /// end counts as on it, its upper end not). Non-zero means inside, Core Graphics' <c>.winding</c> rule. Pixel
    /// centres never fall on a whole font unit at scales 1 to 6 (each coordinate is an odd multiple of 1/8, 1/16, 1/32
    /// or 1/40 of a unit), so no centre lies on a vertex's row or on a horizontal or vertical edge.</summary>
    internal static int Winding(IReadOnlyList<(int X, int Y)[]> contours, double x, double y)
    {
        var winding = 0;
        foreach (var contour in contours)
        {
            for (var i = 0; i < contour.Length; i++)
            {
                var (ax, ay) = contour[i];
                var (bx, by) = contour[(i + 1) % contour.Length];
                if (ay <= y)
                {
                    if (by > y && Side(ax, ay, bx, by, x, y) > 0)
                    {
                        winding++;
                    }
                }
                else if (by <= y && Side(ax, ay, bx, by, x, y) < 0)
                {
                    winding--;
                }
            }
        }
        return winding;
    }

    /// <summary>Positive when (x, y) is left of the edge a→b, negative when right, zero on its line.</summary>
    private static double Side(int ax, int ay, int bx, int by, double x, double y) =>
        (bx - ax) * (y - ay) - (x - ax) * (by - ay);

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

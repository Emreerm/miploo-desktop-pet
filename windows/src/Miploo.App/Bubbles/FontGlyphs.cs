namespace Miploo.App.Bubbles;

/// <summary>The glyph outlines and advances of a TrueType font, read straight from its <c>head</c>, <c>maxp</c>,
/// <c>hhea</c>, <c>hmtx</c>, <c>loca</c> and <c>glyf</c> tables in font units (y up), never through a platform font
/// backend: Core Text, DirectWrite and FreeType may extract outlines at another size and scale them, quantise points
/// or round composite offsets, and change between OS builds. The bubble font (Pixelify Sans) is made of polygons, so
/// this reader takes exactly those: simple glyphs whose points are all on the curve, and composites of whole-unit XY
/// offsets. Anything else (an off-curve point, a scaled or rotated component, point-matched components) is refused at
/// load rather than approximated. A component's ROUND_XY_TO_GRID flag changes nothing at one unit per font unit,
/// which is the scale Core Text gives the Mac app its paths at.</summary>
/// <remarks>For a variable font the tables hold the default instance; <see cref="Read"/> checks that the default
/// weight is 400 (Regular), the instance the Mac app draws, so no variation deltas apply. Every glyph is read and
/// checked at load. Every read is bounds-checked (<see cref="FontTables"/>); a composite that refers to itself,
/// directly or through others, or nests deeper than <see cref="MaxDepth"/> is refused.</remarks>
internal sealed class FontGlyphs
{
    /// <summary>Deepest nesting of composite glyphs accepted (TrueType fonts in practice use one or two levels).</summary>
    public const int MaxDepth = 8;

    private const ushort OnCurve = 0x01;
    private const ushort XShort = 0x02;
    private const ushort YShort = 0x04;
    private const ushort Repeat = 0x08;
    private const ushort XSameOrPositive = 0x10;
    private const ushort YSameOrPositive = 0x20;

    private const ushort ArgsAreWords = 0x0001;
    private const ushort ArgsAreXyValues = 0x0002;
    private const ushort HaveScale = 0x0008;
    private const ushort MoreComponents = 0x0020;
    private const ushort HaveXyScale = 0x0040;
    private const ushort HaveTwoByTwo = 0x0080;

    private readonly IReadOnlyList<(int X, int Y)[]>[] _outlines;
    private readonly int[] _advances;

    private FontGlyphs(int unitsPerEm, IReadOnlyList<(int X, int Y)[]>[] outlines, int[] advances)
    {
        UnitsPerEm = unitsPerEm;
        _outlines = outlines;
        _advances = advances;
    }

    public int UnitsPerEm { get; }

    public int GlyphCount => _outlines.Length;

    /// <summary>Closed polygons of <paramref name="glyph"/> in font units, y up (empty for a glyph without an
    /// outline, such as the space, or a glyph id the font does not have).</summary>
    public IReadOnlyList<(int X, int Y)[]> Outline(int glyph) =>
        glyph >= 0 && glyph < _outlines.Length ? _outlines[glyph] : [];

    /// <summary>Advance width of <paramref name="glyph"/> in font units (<c>hmtx</c>); 0 for a glyph id the font does not
    /// have.</summary>
    public int Advance(int glyph) => glyph >= 0 && glyph < _advances.Length ? _advances[glyph] : 0;

    /// <exception cref="InvalidDataException">A table is missing, short or inconsistent, a glyph has a curve or a
    /// transformed component, a composite loops or nests too deep, or the default instance is not Regular.</exception>
    public static FontGlyphs Read(FontTables font)
    {
        ArgumentNullException.ThrowIfNull(font);
        var (head, _) = font.Require("head", 54);
        if (font.U32(head + 12) != 0x5F0F3CF5)
        {
            throw FontTables.Malformed("head magic number");
        }
        var unitsPerEm = font.U16(head + 18);
        if (unitsPerEm is < 16 or > 16384)
        {
            throw FontTables.Malformed("units per em out of range");
        }
        var longOffsets = font.S16(head + 50) switch
        {
            0 => false,
            1 => true,
            _ => throw FontTables.Malformed("unknown loca format"),
        };
        var (maxp, _) = font.Require("maxp", 6);
        int glyphCount = font.U16(maxp + 4);
        if (glyphCount == 0)
        {
            throw FontTables.Malformed("no glyphs");
        }
        CheckDefaultInstance(font);
        var advances = ReadAdvances(font, glyphCount);
        var locations = ReadLocations(font, glyphCount, longOffsets);
        var (glyf, _) = font.Require("glyf");
        var outlines = new IReadOnlyList<(int X, int Y)[]>?[glyphCount];
        var reader = new GlyphReader(font, glyf, locations, outlines);
        for (var glyph = 0; glyph < glyphCount; glyph++)
        {
            _ = reader.Outline(glyph, depth: 0);
        }
        return new FontGlyphs(unitsPerEm, Array.ConvertAll(outlines, outline => outline ?? []), advances);
    }

    /// <summary>For a variable font (<c>fvar</c>), the default of the weight axis must be 400: the Regular instance
    /// the Mac app asks for by name, drawn here as the tables store it.</summary>
    private static void CheckDefaultInstance(FontTables font)
    {
        if (font.Find("fvar") is not { } fvar)
        {
            return;
        }
        var axesOffset = font.U16(fvar.Offset + 4);
        var axisCount = font.U16(fvar.Offset + 8);
        var axisSize = font.U16(fvar.Offset + 10);
        if (axisSize < 20 || axesOffset + (long)axisCount * axisSize > fvar.Length)
        {
            throw FontTables.Malformed("fvar axes past the table");
        }
        for (var i = 0; i < axisCount; i++)
        {
            var axis = fvar.Offset + axesOffset + i * axisSize;
            if (font.U32(axis) == 0x77676874u /* wght */ && font.S32(axis + 8) != 400 << 16)
            {
                throw FontTables.Malformed("the default weight is not 400 (Regular)");
            }
        }
    }

    private static int[] ReadAdvances(FontTables font, int glyphCount)
    {
        var (hhea, _) = font.Require("hhea", 36);
        int metrics = font.U16(hhea + 34);
        if (metrics == 0 || metrics > glyphCount)
        {
            throw FontTables.Malformed("hhea metric count");
        }
        var (hmtx, _) = font.Require("hmtx", 4 * metrics);
        var advances = new int[glyphCount];
        for (var glyph = 0; glyph < glyphCount; glyph++)
        {
            // Glyphs past the last full metric share its advance.
            advances[glyph] = font.U16(hmtx + 4 * Math.Min(glyph, metrics - 1));
        }
        return advances;
    }

    private static int[] ReadLocations(FontTables font, int glyphCount, bool longOffsets)
    {
        var (loca, _) = font.Require("loca", (glyphCount + 1) * (longOffsets ? 4 : 2));
        var (_, glyfLength) = font.Require("glyf");
        var locations = new int[glyphCount + 1];
        for (var i = 0; i <= glyphCount; i++)
        {
            long location = longOffsets ? font.U32(loca + 4L * i) : 2L * font.U16(loca + 2L * i);
            if (location > glyfLength || (i > 0 && location < locations[i - 1]))
            {
                throw FontTables.Malformed("loca offsets out of order or past glyf");
            }
            locations[i] = (int)location;
        }
        return locations;
    }

    /// <summary>Reads glyph outlines, composites through their components; <c>_outlines</c> doubles as the memo of
    /// glyphs already read, <c>_reading</c> as the cycle guard.</summary>
    private sealed class GlyphReader(
        FontTables font,
        int glyf,
        int[] locations,
        IReadOnlyList<(int X, int Y)[]>?[] outlines)
    {
        private readonly HashSet<int> _reading = [];

        public IReadOnlyList<(int X, int Y)[]> Outline(int glyph, int depth)
        {
            if (outlines[glyph] is { } done)
            {
                return done;
            }
            if (depth > MaxDepth || !_reading.Add(glyph))
            {
                throw FontTables.Malformed($"composite glyph {glyph} loops or nests too deep");
            }
            var start = glyf + locations[glyph];
            var length = locations[glyph + 1] - locations[glyph];
            IReadOnlyList<(int X, int Y)[]> result;
            if (length == 0)
            {
                result = [];
            }
            else
            {
                if (length < 10)
                {
                    throw FontTables.Malformed($"glyph {glyph} header");
                }
                font.Require(start, length);
                var contours = font.S16(start);
                result = contours >= 0
                    ? Simple(glyph, start, start + length, contours)
                    : Composite(glyph, start, start + length, depth);
            }
            _reading.Remove(glyph);
            outlines[glyph] = result;
            return result;
        }

        private List<(int X, int Y)[]> Simple(int glyph, int start, int end, int contourCount)
        {
            var at = start + 10;
            var ends = new int[contourCount];
            for (var c = 0; c < contourCount; c++)
            {
                ends[c] = Read16(ref at, end);
                if (c > 0 && ends[c] <= ends[c - 1])
                {
                    throw FontTables.Malformed($"glyph {glyph} contour ends out of order");
                }
            }
            var pointCount = contourCount == 0 ? 0 : ends[^1] + 1;
            var instructions = Read16(ref at, end);
            at += instructions;
            var flags = new ushort[pointCount];
            for (var p = 0; p < pointCount;)
            {
                var flag = ReadByte(ref at, end);
                if ((flag & OnCurve) == 0)
                {
                    throw FontTables.Malformed($"glyph {glyph} has a curve; only polygons are supported");
                }
                flags[p++] = flag;
                if ((flag & Repeat) != 0)
                {
                    var times = ReadByte(ref at, end);
                    if (p + times > pointCount)
                    {
                        throw FontTables.Malformed($"glyph {glyph} flags past the last point");
                    }
                    for (var r = 0; r < times; r++)
                    {
                        flags[p++] = flag;
                    }
                }
            }
            var xs = Coordinates(flags, ref at, end, XShort, XSameOrPositive);
            var ys = Coordinates(flags, ref at, end, YShort, YSameOrPositive);
            var result = new List<(int X, int Y)[]>(contourCount);
            var first = 0;
            foreach (var last in ends)
            {
                var contour = new (int X, int Y)[last - first + 1];
                for (var p = first; p <= last; p++)
                {
                    contour[p - first] = (xs[p], ys[p]);
                }
                result.Add(contour);
                first = last + 1;
            }
            return result;
        }

        private int[] Coordinates(ushort[] flags, ref int at, int end, ushort isShort, ushort sameOrPositive)
        {
            var values = new int[flags.Length];
            var value = 0;
            for (var p = 0; p < flags.Length; p++)
            {
                var flag = flags[p];
                if ((flag & isShort) != 0)
                {
                    var delta = ReadByte(ref at, end);
                    value += (flag & sameOrPositive) != 0 ? delta : -delta;
                }
                else if ((flag & sameOrPositive) == 0)
                {
                    value += (short)Read16(ref at, end);
                }
                values[p] = value;
            }
            return values;
        }

        private List<(int X, int Y)[]> Composite(int glyph, int start, int end, int depth)
        {
            var at = start + 10;
            var result = new List<(int X, int Y)[]>();
            ushort flags;
            do
            {
                flags = (ushort)Read16(ref at, end);
                var component = Read16(ref at, end);
                if ((flags & ArgsAreXyValues) == 0)
                {
                    throw FontTables.Malformed($"glyph {glyph} places a component by point numbers");
                }
                if ((flags & (HaveScale | HaveXyScale | HaveTwoByTwo)) != 0)
                {
                    throw FontTables.Malformed($"glyph {glyph} scales or rotates a component");
                }
                int dx, dy;
                if ((flags & ArgsAreWords) != 0)
                {
                    dx = (short)Read16(ref at, end);
                    dy = (short)Read16(ref at, end);
                }
                else
                {
                    dx = (sbyte)ReadByte(ref at, end);
                    dy = (sbyte)ReadByte(ref at, end);
                }
                if (component >= outlines.Length)
                {
                    throw FontTables.Malformed($"glyph {glyph} refers to a glyph the font does not have");
                }
                foreach (var contour in Outline(component, depth + 1))
                {
                    result.Add(contour.Select(point => (point.X + dx, point.Y + dy)).ToArray());
                }
            }
            while ((flags & MoreComponents) != 0);
            // Instructions after the components are hinting only.
            return result;
        }

        private int Read16(ref int at, int end)
        {
            if (at + 2 > end)
            {
                throw FontTables.Malformed("glyph data past its end");
            }
            var value = font.U16(at);
            at += 2;
            return value;
        }

        private byte ReadByte(ref int at, int end)
        {
            if (at + 1 > end)
            {
                throw FontTables.Malformed("glyph data past its end");
            }
            var value = font.U8(at);
            at += 1;
            return value;
        }
    }
}

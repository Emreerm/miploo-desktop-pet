using System.Buffers.Binary;

namespace Miploo.App.Bubbles;

/// <summary>A TrueType/OpenType font's character map (<c>cmap</c> table) read straight from the font file: which
/// Unicode scalar maps to which glyph. One reader for every platform, so what the bubble font can draw (and so what a
/// pet may say) never depends on the Skia backend: Core Text (the Mac app, and Skia on macOS) adds a few characters the
/// table does not map (<see cref="CoreTextEquivalents"/>), DirectWrite does not; this reader adds the same ones, so
/// the set is the Mac's. Reads the Unicode subtables only: format 12 (platform 3 encoding 10, or
/// platform 0 encoding 4 or 6) when there is one, otherwise format 4 (platform 3 encoding 1, or platform 0 encoding
/// 0 to 3). Glyph 0 and glyph ids past the font's glyph count mean "not drawable".</summary>
/// <remarks>Also compiled into the core tests (linked source, see Miploo.Core.Tests.csproj), whose
/// <c>FontCharacters</c> checks every shipped line against the same set. Every read is bounds-checked: a malformed
/// table throws <see cref="InvalidDataException"/> from <see cref="Parse"/>.</remarks>
internal sealed class FontCmap
{
    private readonly Dictionary<int, ushort> _glyphs;

    private FontCmap(Dictionary<int, ushort> glyphs)
    {
        _glyphs = glyphs;
        Characters = glyphs.Keys.ToHashSet();
    }

    /// <summary>Every Unicode scalar the font maps to a real glyph.</summary>
    public IReadOnlySet<int> Characters { get; }

    /// <summary>The glyph for <paramref name="codePoint"/>, or 0 when the font has none.</summary>
    public ushort Glyph(int codePoint) => _glyphs.GetValueOrDefault(codePoint);

    /// <exception cref="InvalidDataException">Not a font, no <c>cmap</c> table, no Unicode subtable of format 4 or 12,
    /// or a table that runs past its data.</exception>
    public static FontCmap Parse(ReadOnlySpan<byte> font)
    {
        var reader = new Reader(font);
        var version = reader.U32(0);
        if (version is not (0x00010000u or 0x4F54544Fu /* OTTO */ or 0x74727565u /* true */))
        {
            throw Malformed("not a TrueType or OpenType font");
        }
        var tableCount = reader.U16(4);
        int? cmap = null;
        int? maxp = null;
        for (var i = 0; i < tableCount; i++)
        {
            var record = 12 + 16 * i;
            var tag = reader.U32(record);
            var offset = reader.Offset(record + 8);
            var length = reader.Offset(record + 12);
            reader.Require(offset, length);
            if (tag == 0x636D6170u /* cmap */)
            {
                cmap = offset;
            }
            else if (tag == 0x6D617870u /* maxp */)
            {
                maxp = offset;
            }
        }
        if (cmap is not { } table)
        {
            throw Malformed("no cmap table");
        }
        var glyphCount = maxp is { } m ? reader.U16(m + 4) : 0x10000;

        int? format12 = null;
        int? format4 = null;
        var subtableCount = reader.U16(table + 2);
        for (var i = 0; i < subtableCount; i++)
        {
            var record = table + 4 + 8 * i;
            var platform = reader.U16(record);
            var encoding = reader.U16(record + 2);
            var subtable = Add(table, reader.Offset(record + 4));
            var format = reader.U16(subtable);
            var fullRepertoire = (platform == 3 && encoding == 10) || (platform == 0 && encoding is 4 or 6);
            var basic = (platform == 3 && encoding == 1) || (platform == 0 && encoding <= 3);
            if (format == 12 && fullRepertoire)
            {
                format12 ??= subtable;
            }
            else if (format == 4 && (basic || fullRepertoire))
            {
                format4 ??= subtable;
            }
        }
        var glyphs = new Dictionary<int, ushort>();
        if (format12 is { } twelve)
        {
            ReadFormat12(reader, twelve, glyphCount, glyphs);
        }
        else if (format4 is { } four)
        {
            ReadFormat4(reader, four, glyphCount, glyphs);
        }
        else
        {
            throw Malformed("no Unicode cmap subtable of format 4 or 12");
        }
        foreach (var (character, stand) in CoreTextEquivalents)
        {
            if (!glyphs.ContainsKey(character) && glyphs.TryGetValue(stand, out var glyph))
            {
                glyphs[character] = glyph;
            }
        }
        return new FontCmap(glyphs);
    }

    /// <summary>Characters Core Text draws with another character's glyph when the font does not map them, as its
    /// <c>CTFontGetGlyphsForCharacters</c> and <c>CTFontCopyCharacterSet</c> do for Pixelify Sans (measured on macOS
    /// 27): tab, line feed, carriage return, line and paragraph separator as the space; hyphen and non-breaking hyphen
    /// as the hyphen-minus; modifier letter colon as the colon. With them the set is the Mac's 582 scalars exactly.
    /// Skia's CoreText backend reports them too, its DirectWrite backend does not.</summary>
    private static readonly (int Character, int Stand)[] CoreTextEquivalents =
    [
        (0x09, 0x20), (0x0A, 0x20), (0x0D, 0x20), (0x2028, 0x20), (0x2029, 0x20),
        (0x2010, 0x2D), (0x2011, 0x2D),
        (0xA789, 0x3A),
    ];

    private static void ReadFormat4(Reader reader, int subtable, int glyphCount, Dictionary<int, ushort> glyphs)
    {
        var length = reader.U16(subtable + 2);
        reader.Require(subtable, length);
        var end = subtable + length;
        var segments = reader.U16(subtable + 6) / 2;
        var endCodes = subtable + 14;
        var startCodes = endCodes + 2 * segments + 2;
        var deltas = startCodes + 2 * segments;
        var rangeOffsets = deltas + 2 * segments;
        if (rangeOffsets + 2 * segments > end)
        {
            throw Malformed("format 4 segments run past the subtable");
        }
        // Segments are sorted by end code (as the format requires), so each code point is read at most once.
        var previousEnd = -1;
        for (var s = 0; s < segments; s++)
        {
            int first = reader.U16(startCodes + 2 * s), last = reader.U16(endCodes + 2 * s);
            if (last <= previousEnd)
            {
                throw Malformed("format 4 segments out of order");
            }
            var segmentStart = first;
            first = Math.Max(first, previousEnd + 1);
            previousEnd = last;
            var delta = reader.U16(deltas + 2 * s);
            var rangeOffsetAt = rangeOffsets + 2 * s;
            var rangeOffset = reader.U16(rangeOffsetAt);
            for (var c = first; c <= last && c != 0xFFFF; c++)
            {
                int glyph;
                if (rangeOffset == 0)
                {
                    glyph = (c + delta) & 0xFFFF;
                }
                else
                {
                    var at = rangeOffsetAt + rangeOffset + 2 * (c - segmentStart);
                    if (at + 2 > end)
                    {
                        throw Malformed("format 4 glyph index past the subtable");
                    }
                    glyph = reader.U16(at);
                    glyph = glyph == 0 ? 0 : (glyph + delta) & 0xFFFF;
                }
                Put(glyphs, c, glyph, glyphCount);
            }
        }
    }

    private static void ReadFormat12(Reader reader, int subtable, int glyphCount, Dictionary<int, ushort> glyphs)
    {
        var length = reader.Offset(subtable + 4);
        reader.Require(subtable, length);
        var groups = reader.Offset(subtable + 12);
        if (groups > (length - 16) / 12)
        {
            throw Malformed("format 12 groups run past the subtable");
        }
        uint previousLast = 0;
        for (var g = 0; g < groups; g++)
        {
            var group = subtable + 16 + 12 * g;
            var first = reader.U32(group);
            var last = reader.U32(group + 4);
            var startGlyph = reader.U32(group + 8);
            if (first > last || last > 0x10FFFF)
            {
                throw Malformed("format 12 group out of the Unicode range");
            }
            // Groups are sorted and do not overlap (as the format requires), so each code point is read once.
            if (g > 0 && first <= previousLast)
            {
                throw Malformed("format 12 groups out of order");
            }
            previousLast = last;
            for (var c = first; c <= last; c++)
            {
                var glyph = startGlyph + (c - first);
                Put(glyphs, (int)c, glyph > 0xFFFF ? 0 : (int)glyph, glyphCount);
            }
        }
    }

    /// <summary>Records a scalar's glyph; the first mapping wins, as in a font's lookup; surrogates, glyph 0 and
    /// glyphs past the glyph count are not drawable.</summary>
    private static void Put(Dictionary<int, ushort> glyphs, int codePoint, int glyph, int glyphCount)
    {
        if (glyph == 0 || glyph >= glyphCount || codePoint is >= 0xD800 and <= 0xDFFF)
        {
            return;
        }
        glyphs.TryAdd(codePoint, (ushort)glyph);
    }

    private static int Add(int offset, int delta)
    {
        var sum = (long)offset + delta;
        return sum <= int.MaxValue ? (int)sum : throw Malformed("offset out of range");
    }

    private static InvalidDataException Malformed(string what) => new($"The font's character map is malformed: {what}.");

    /// <summary>Big-endian reads that throw <see cref="InvalidDataException"/> instead of reading past the data.</summary>
    private readonly ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;

        public ushort U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(Slice(at, 2));

        public uint U32(int at) => BinaryPrimitives.ReadUInt32BigEndian(Slice(at, 4));

        /// <summary>A 32-bit offset or length that must fit in the data's index range.</summary>
        public int Offset(int at)
        {
            var value = U32(at);
            return value <= (uint)_data.Length ? (int)value : throw Malformed("offset past the end of the file");
        }

        public void Require(int at, long length)
        {
            if (at < 0 || length < 0 || at + length > _data.Length)
            {
                throw Malformed("table past the end of the file");
            }
        }

        private ReadOnlySpan<byte> Slice(int at, int length)
        {
            Require(at, length);
            return _data.Slice(at, length);
        }
    }
}

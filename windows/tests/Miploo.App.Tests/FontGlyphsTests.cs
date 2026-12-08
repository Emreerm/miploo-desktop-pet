using System.Buffers.Binary;
using Miploo.App.Bubbles;

namespace Miploo.App.Tests;

/// <summary>The glyph outlines and advances read from the font's own tables (<see cref="FontGlyphs"/>), and how a
/// malformed font is refused. The pixels themselves are proven against the Mac by <see cref="BubbleParityTests"/>.</summary>
public sealed class FontGlyphsTests
{
    private static readonly Lazy<byte[]> FontBytes = new(() =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Resources", "PixelifySans.ttf")));

    private static FontGlyphs Read(byte[] bytes) => FontGlyphs.Read(FontTables.Read(bytes));

    [Fact]
    public void TheBundledFontIsPolygonsOnAThousandUnitEm()
    {
        var glyphs = Read(FontBytes.Value);
        Assert.Equal(1000, glyphs.UnitsPerEm);
        Assert.Equal(576, glyphs.GlyphCount);
        var cmap = FontCmap.Parse(FontBytes.Value);
        // "H" is two stems and a bar; the space has no outline but an advance.
        Assert.NotEmpty(glyphs.Outline(cmap.Glyph('H')));
        Assert.Empty(glyphs.Outline(cmap.Glyph(' ')));
        Assert.True(glyphs.Advance(cmap.Glyph(' ')) > 0);
        // A composite (Ö) is its base letter plus the diaeresis, moved by whole units.
        Assert.True(glyphs.Outline(cmap.Glyph('Ö')).Count > glyphs.Outline(cmap.Glyph('O')).Count);
        Assert.Empty(glyphs.Outline(-1));
        Assert.Empty(glyphs.Outline(10_000));
        Assert.Equal(0, glyphs.Advance(10_000));
    }

    [Fact]
    public void WindingIsNonZero()
    {
        (int X, int Y)[] square = [(0, 0), (10, 0), (10, 10), (0, 10)];
        (int X, int Y)[] inner = [(3, 3), (3, 7), (7, 7), (7, 3)]; // the other direction: a hole
        (int X, int Y)[] overlapping = [(5, 5), (15, 5), (15, 15), (5, 15)]; // same direction: counts twice
        Assert.NotEqual(0, PixelFont.Winding([square], 5.5, 5.5));
        Assert.Equal(0, PixelFont.Winding([square], 10.5, 5.5));
        Assert.Equal(0, PixelFont.Winding([square, inner], 5.5, 5.5));
        Assert.NotEqual(0, PixelFont.Winding([square, inner], 1.5, 5.5));
        Assert.Equal(2, Math.Abs(PixelFont.Winding([square, overlapping], 7.5, 7.5)));
        (int X, int Y)[] diagonal = [(0, 0), (10, 10), (0, 10)];
        Assert.NotEqual(0, PixelFont.Winding([diagonal], 2.5, 7.5));
        Assert.Equal(0, PixelFont.Winding([diagonal], 7.5, 2.5));
    }

    [Fact]
    public void EveryTruncationIsRefusedWithInvalidData()
    {
        var bytes = FontBytes.Value;
        // Up to the end of the last table (the file may have padding after it).
        var end = new[] { "cmap", "glyf", "loca", "hmtx", "hhea", "head", "maxp", "fvar" }
            .Select(tag => Table(bytes, tag)).Max(table => table.Offset + table.Length);
        for (var length = 0; length < end; length += length < 3000 ? 7 : 211)
        {
            Assert.Throws<InvalidDataException>(() => PixelFont.Load(new MemoryStream(bytes[..length])));
        }
    }

    [Fact]
    public void CorruptedGlyphTablesLoadOrThrowInvalidDataOnly()
    {
        var original = FontBytes.Value;
        var random = new Random(20261208);
        var tables = new[] { "glyf", "loca", "hmtx", "hhea", "head", "maxp" }.Select(tag => Table(original, tag)).ToArray();
        for (var round = 0; round < 1500; round++)
        {
            var bytes = (byte[])original.Clone();
            var (offset, length) = tables[random.Next(tables.Length)];
            for (var flips = random.Next(1, 4); flips > 0; flips--)
            {
                bytes[offset + random.Next(Math.Min(length, 4000))] = (byte)random.Next(256);
            }
            try
            {
                using var font = PixelFont.Load(new MemoryStream(bytes));
                _ = font.Pixels(font.Glyphs("Ağ"), 4);
            }
            catch (InvalidDataException)
            {
                // A clear rejection is fine.
            }
        }
    }

    [Fact]
    public void AGlyphWithACurveIsRefused()
    {
        var bytes = (byte[])FontBytes.Value.Clone();
        var flags = FirstFlag(bytes, Glyph(bytes, 'H'));
        bytes[flags] = (byte)(bytes[flags] & ~0x01); // first point off the curve
        var error = Assert.Throws<InvalidDataException>(() => Read(bytes));
        Assert.Contains("curve", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AScaledOrPointMatchedComponentIsRefused()
    {
        foreach (var (set, clear, word) in new[] { (0x0008, 0, "scales"), (0, 0x0002, "point") })
        {
            var bytes = (byte[])FontBytes.Value.Clone();
            var component = GlyphStart(bytes, Glyph(bytes, 'Ö')) + 10;
            var flags = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(component));
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(component), (ushort)((flags | set) & ~clear));
            var error = Assert.Throws<InvalidDataException>(() => Read(bytes));
            Assert.Contains(word, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ACompositeThatContainsItselfIsRefused()
    {
        var bytes = (byte[])FontBytes.Value.Clone();
        var glyph = Glyph(bytes, 'Ö');
        var component = GlyphStart(bytes, glyph) + 10;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(component + 2), (ushort)glyph);
        var error = Assert.Throws<InvalidDataException>(() => Read(bytes));
        Assert.Contains("loops", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ADefaultWeightOtherThanRegularIsRefused()
    {
        var bytes = (byte[])FontBytes.Value.Clone();
        var (fvar, _) = Table(bytes, "fvar");
        var axis = fvar + BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(fvar + 4));
        Assert.Equal("wght", System.Text.Encoding.ASCII.GetString(bytes, axis, 4));
        Assert.Equal(400 << 16, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(axis + 8)));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(axis + 8), 700 << 16);
        var error = Assert.Throws<InvalidDataException>(() => Read(bytes));
        Assert.Contains("400", error.Message, StringComparison.Ordinal);
    }

    private static (int Offset, int Length) Table(byte[] font, string tag)
    {
        var count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var i = 0; i < count; i++)
        {
            var record = 12 + 16 * i;
            if (System.Text.Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                return ((int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8)),
                    (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12)));
            }
        }
        throw new InvalidOperationException($"no {tag}");
    }

    private static int Glyph(byte[] font, char character) => FontCmap.Parse(font).Glyph(character);

    private static int GlyphStart(byte[] font, int glyph)
    {
        var (head, _) = Table(font, "head");
        var (loca, _) = Table(font, "loca");
        var (glyf, _) = Table(font, "glyf");
        var longOffsets = BinaryPrimitives.ReadInt16BigEndian(font.AsSpan(head + 50)) == 1;
        var location = longOffsets
            ? (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(loca + 4 * glyph))
            : 2 * BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(loca + 2 * glyph));
        return glyf + location;
    }

    /// <summary>Offset of the first flag byte of simple glyph <paramref name="glyph"/>.</summary>
    private static int FirstFlag(byte[] font, int glyph)
    {
        var start = GlyphStart(font, glyph);
        var contours = BinaryPrimitives.ReadInt16BigEndian(font.AsSpan(start));
        Assert.True(contours > 0);
        var instructions = start + 10 + 2 * contours;
        return instructions + 2 + BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(instructions));
    }
}

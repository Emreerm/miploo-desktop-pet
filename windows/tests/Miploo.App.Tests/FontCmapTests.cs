using System.Buffers.Binary;
using Miploo.App.Bubbles;
using SkiaSharp;

namespace Miploo.App.Tests;

public sealed class FontCmapTests
{
    private static readonly Lazy<byte[]> FontBytes = new(() =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Resources", "PixelifySans.ttf")));

    [Fact]
    public void TheCmapGivesTheMacsCharactersAndSkiasGlyphIds()
    {
        var cmap = FontCmap.Parse(FontBytes.Value);
        Assert.Equal(BubbleFixtures.MacCharacters().Order(), cmap.Characters.Order());
        // Outlines and advances come from Skia by glyph id, so the ids must be the ones Skia would pick wherever the
        // platform backend maps a character at all; it never maps one the cmap lacks.
        using var typeface = SKTypeface.FromData(SKData.CreateCopy(FontBytes.Value));
        using var font = new SKFont(typeface);
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (codePoint is >= 0xD800 and <= 0xDFFF)
            {
                continue;
            }
            var skia = font.GetGlyph(codePoint);
            if (skia != 0 && skia != cmap.Glyph(codePoint))
            {
                Assert.Fail($"U+{codePoint:X4}: Skia glyph {skia}, cmap glyph {cmap.Glyph(codePoint)}");
            }
        }
        // What Core Text adds beyond the table: drawn with the stand-in character's glyph.
        foreach (var (character, stand) in new[] { (0x09, 0x20), (0x0A, 0x20), (0x0D, 0x20), (0x2028, 0x20),
                     (0x2029, 0x20), (0x2010, 0x2D), (0x2011, 0x2D), (0xA789, 0x3A) })
        {
            Assert.NotEqual(0, cmap.Glyph(stand));
            Assert.Equal(cmap.Glyph(stand), cmap.Glyph(character));
        }
        Assert.Equal(0, cmap.Glyph(0x4E00));
        Assert.Equal(0, cmap.Glyph(-1));
    }

    [Fact]
    public void EveryTruncationOfTheFontThrowsOnlyInvalidData()
    {
        var bytes = FontBytes.Value;
        for (var length = 0; length < bytes.Length; length += length < 6000 ? 1 : 997)
        {
            try
            {
                _ = FontCmap.Parse(bytes.AsSpan(0, length));
            }
            catch (InvalidDataException)
            {
                // Expected for a truncated table.
            }
        }
        Assert.Throws<InvalidDataException>(() => FontCmap.Parse(bytes.AsSpan(0, CmapEnd(bytes) - 1)));
    }

    [Fact]
    public void CorruptedTablesThrowOnlyInvalidData()
    {
        var original = FontBytes.Value;
        var (cmap, length) = Table(original, "cmap");
        var random = new Random(20261208);
        for (var round = 0; round < 3000; round++)
        {
            var bytes = (byte[])original.Clone();
            for (var flips = random.Next(1, 4); flips > 0; flips--)
            {
                // Mostly the cmap's header and segment arrays, sometimes the table directory.
                var at = random.Next(4) == 0 ? random.Next(0, 12 + 16 * 20) : cmap + random.Next(0, Math.Min(length, 600));
                bytes[at] = (byte)random.Next(256);
            }
            try
            {
                var parsed = FontCmap.Parse(bytes);
                Assert.DoesNotContain(parsed.Characters, c => c is < 0 or > 0x10FFFF or (>= 0xD800 and <= 0xDFFF));
            }
            catch (InvalidDataException)
            {
                // A clear rejection is fine.
            }
        }
    }

    [Fact]
    public void AFileWithoutAUsableCmapIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => FontCmap.Parse([]));
        Assert.Throws<InvalidDataException>(() => FontCmap.Parse(new byte[64]));
        var noCmap = (byte[])FontBytes.Value.Clone();
        var record = Record(noCmap, "cmap");
        noCmap[record] = (byte)'x'; // rename the table
        Assert.Throws<InvalidDataException>(() => FontCmap.Parse(noCmap));
        var noUnicode = (byte[])FontBytes.Value.Clone();
        var (cmap, _) = Table(noUnicode, "cmap");
        var subtables = BinaryPrimitives.ReadUInt16BigEndian(noUnicode.AsSpan(cmap + 2));
        for (var i = 0; i < subtables; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(noUnicode.AsSpan(cmap + 4 + 8 * i), 1); // Macintosh platform
        }
        Assert.Throws<InvalidDataException>(() => FontCmap.Parse(noUnicode));
    }

    [Fact]
    public void GlyphsPastTheFontsGlyphCountAreNotDrawable()
    {
        var bytes = (byte[])FontBytes.Value.Clone();
        var (maxp, _) = Table(bytes, "maxp");
        // Claim only 4 glyphs: every character mapped to a later glyph is no longer drawable.
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(maxp + 4), 4);
        var cmap = FontCmap.Parse(bytes);
        Assert.All(cmap.Characters, c => Assert.InRange(cmap.Glyph(c), 1, 3));
        Assert.True(cmap.Characters.Count < FontCmap.Parse(FontBytes.Value).Characters.Count);
        Assert.Equal(0, cmap.Glyph('a'));
    }

    private static int Record(byte[] font, string tag)
    {
        var count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (var i = 0; i < count; i++)
        {
            var record = 12 + 16 * i;
            if (System.Text.Encoding.ASCII.GetString(font, record, 4) == tag)
            {
                return record;
            }
        }
        throw new InvalidOperationException($"no {tag}");
    }

    private static (int Offset, int Length) Table(byte[] font, string tag)
    {
        var record = Record(font, tag);
        return ((int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8)),
            (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12)));
    }

    private static int CmapEnd(byte[] font)
    {
        var (offset, length) = Table(font, "cmap");
        return offset + length;
    }
}

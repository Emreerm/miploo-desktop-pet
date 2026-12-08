using System.Globalization;
using Miploo.App.Bubbles;
using Miploo.Core;
using Miploo.Core.Tests;

namespace Miploo.App.Tests;

public sealed class BubbleTextTests
{
    private static readonly Lazy<BubbleRaster> Raster = new(BubbleFixtures.NewRaster);
    private static readonly string[] Languages = ["en-US", "tr-TR"];

    /// <summary>Widest bubble any shipped line may make, in DIPs: half of an 800-DIP work area, so a bubble fits
    /// beside the screen edge on the smallest screens Windows supports.</summary>
    private const int MaxBubbleDips = 400;

    [Fact]
    public void CanDrawEqualsTheFontsCharacterSetForEveryScalar()
    {
        var font = Raster.Value.Font;
        var characters = FontCharacters.Load();
        var mac = BubbleFixtures.MacCharacters();
        Assert.Equal(582, mac.Count);
        Assert.Equal(mac.Order(), characters.Order());
        Assert.Equal(mac.Order(), font.Characters.Order());
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (codePoint is >= 0xD800 and <= 0xDFFF)
            {
                continue;
            }
            if (font.CanDraw(char.ConvertFromUtf32(codePoint)) != mac.Contains(codePoint))
            {
                Assert.Fail($"U+{codePoint:X4}: CanDraw {!mac.Contains(codePoint)}");
            }
        }
    }

    /// <summary>Tab, line feed and carriage return are not in the font's cmap, but Core Text draws them with the
    /// space glyph and lists them in the Mac's character set; this set has them whatever the platform's font backend
    /// reports (DirectWrite does not).</summary>
    [Fact]
    public void TheControlCharactersTheFontMapsAreDrawable()
    {
        var font = Raster.Value.Font;
        foreach (var codePoint in new[] { 0x09, 0x0A, 0x0D })
        {
            Assert.Contains(codePoint, BubbleFixtures.MacCharacters());
            Assert.Contains(codePoint, font.Characters);
            Assert.Contains(codePoint, FontCharacters.Load());
            Assert.True(font.CanDraw(char.ConvertFromUtf32(codePoint)), $"U+{codePoint:X4}");
            Assert.Equal(font.Glyphs(" "), font.Glyphs(char.ConvertFromUtf32(codePoint)));
        }
    }

    [Fact]
    public void UndrawableTextIsReportedAndStillRendersWithoutThrowing()
    {
        var raster = Raster.Value;
        foreach (var text in new[] { "Hi 🐱!", "👩‍💻", "猫", "a\uD800b", "\uDC00", "x\u0000", "Boncuk‍" })
        {
            Assert.False(raster.CanDraw(text), text);
            // The Mac never speaks such a line; drawing it anyway leaves a one-pixel gap per missing glyph, as on the
            // Mac (see the emoji fixture), and never throws.
            var image = raster.Render(text, tailX: 0, scale: 2);
            Assert.Equal(raster.Art.Height * 2, image.Height);
        }
        Assert.True(raster.CanDraw(""));
        Assert.True(raster.CanDraw("Çağrı İğdır ÖŞÜ âî…’"));
    }

    [Fact]
    public void AnEmptyLineIsTheNarrowestBubble()
    {
        var raster = Raster.Value;
        var empty = raster.Layout("", 1);
        Assert.Equal(0, empty.Width);
        Assert.Equal(0, empty.Count);
        Assert.Equal((raster.Art.MinimumWidth, raster.Art.Height), raster.SizeFor(""));
        Assert.Equal(raster.Art.Compose(raster.Art.MinimumWidth, (raster.Art.MinimumWidth - raster.Art.TailWidth) / 2),
            raster.Render(""));
    }

    [Fact]
    public void CharactersAreGraphemeClustersEachStartingOnAWholeFontPixel()
    {
        var font = Raster.Value.Font;
        // "é" written as e + combining acute is one character: both glyphs at one origin, their advances added in
        // font units and rounded once (so not always the sum of the two rounded advances).
        var combined = new BubbleText("é", 1, font);
        Assert.Equal(1, combined.Count);
        Assert.Equal(2, font.Glyphs("é").Count);
        Assert.Equal(font.Advance(font.Glyphs("é")), font.Advance("é"));
        // Shapes repeat exactly, shifted by whole advances; the second "a" is the first moved by a's advance.
        var twice = new BubbleText("aa", 3, font);
        var advance = font.Advance(font.Glyphs("a"));
        Assert.Equal(twice.Character(0).Select(run => run with { X = run.X + advance * 3 }), twice.Character(1));
        // Missing glyphs still advance one font pixel (Swift: max(1, …)).
        Assert.Equal(1, font.Advance(font.Glyphs("🐱")));
        Assert.Empty(font.Glyphs("🐱"));
    }

    [Fact]
    public void AScaleBelowOneIsOne()
    {
        var font = Raster.Value.Font;
        var zero = new BubbleText("a", 0, font);
        Assert.Equal(1, zero.Scale);
        Assert.Equal(new BubbleText("a", 1, font).Character(0), zero.Character(0));
    }

    [Fact]
    public void EveryShippedLineCanBeDrawnAndFits()
    {
        var raster = Raster.Value;
        var lines = ShippedLines().ToList();
        Assert.True(lines.Count > 300);
        foreach (var line in lines)
        {
            Assert.True(raster.CanDraw(line), line);
            var layout = raster.Layout(line, 1);
            Assert.True(layout.Count <= SpeechLines.MaxLength, line);
            Assert.Equal(new StringInfo(line).LengthInTextElements, layout.Count);
            var (width, height) = raster.SizeFor(line);
            Assert.True(width * BubbleRaster.PointsPerPixel <= MaxBubbleDips, $"{line}: {width}");
            Assert.Equal(raster.Art.Height, height);
            // The text's ink stays inside the cream body: outside it the bubble is the bare art.
            var tailX = (width - raster.Art.TailWidth) / 2;
            var image = raster.Render(line, tailX);
            var bare = raster.Art.Compose(width, tailX);
            Assert.Equal(width, image.Width);
            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    var inBody = y >= raster.Art.TextRowsFirst && y <= raster.Art.TextRowsLast
                                 && x >= raster.Art.LeftEdge && x < width - raster.Art.RightEdge;
                    Assert.True(inBody || image.Pixel(x, y) == bare.Pixel(x, y), $"{line}: ink at ({x},{y})");
                }
            }
        }
    }

    private static IEnumerable<string> ShippedLines()
    {
        foreach (var language in Languages)
        {
            foreach (var speechEvent in Enum.GetValues<SpeechEvent>())
            {
                for (var hour = 0; hour < 24; hour++)
                {
                    foreach (var line in SpeechLines.Lines(speechEvent, language, hour, isFirstReturnToday: true))
                    {
                        yield return line;
                    }
                    foreach (var line in SpeechLines.Lines(speechEvent, language, hour, isFirstReturnToday: false))
                    {
                        yield return line;
                    }
                }
            }
            foreach (var exchange in GreetingExchange.All(language))
            {
                foreach (var name in new[] { null, "Boncuk", "Tarçın" })
                {
                    var (opener, reply) = exchange.Texts(name, name, _ => true);
                    yield return opener;
                    yield return reply;
                }
            }
            foreach (var step in Enum.GetValues<TourStep>())
            {
                yield return TourLines.Line(step, "Boncuk", language, _ => true);
                foreach (var cheer in TourLines.Cheers(step, language))
                {
                    yield return cheer;
                }
            }
        }
    }
}

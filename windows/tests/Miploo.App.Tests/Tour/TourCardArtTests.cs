using System.Text.Json;
using Miploo.App.Bubbles;
using Miploo.App.Shell.Tour;
using Miploo.App.Views.Tour;
using Miploo.Core;

namespace Miploo.App.Tests.Tour;

/// <summary>The card's pixel art against the Mac's own drawing (Fixtures/tourcard/README.md: the outline, the paw, the
/// number squares, the rules and the whole pixel layer with its pixel-font title and digits, at 1 to 6 device pixels per
/// card pixel), and the Windows-only tails (down, left, right: the card points at a taskbar that is not at the top).
/// Swift TourCardArt.swift and TourCardContent.swift (paint).</summary>
public sealed class TourCardArtTests : IDisposable
{
    private readonly BubbleRaster _raster = BubbleRaster.LoadBundled();

    public void Dispose() => _raster.Dispose();

    private static string Directory => Path.Combine(AppContext.BaseDirectory, "Fixtures", "tourcard");

    private static readonly Lazy<JsonDocument> Document = new(() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(Directory, "cases.json"))));

    private static IEnumerable<JsonElement> Cases => Document.Value.RootElement.GetProperty("cases").EnumerateArray();

    private static JsonElement Case(string name) => Cases.Single(c => c.GetProperty("name").GetString() == name);

    private static int Int(JsonElement element, string name) => element.GetProperty(name).GetInt32();

    private static int[] Ints(JsonElement element, string name) =>
        element.GetProperty(name).EnumerateArray().Select(value => value.GetInt32()).ToArray();

    public static TheoryData<string, int> Images()
    {
        var data = new TheoryData<string, int>();
        foreach (var item in Cases)
        {
            foreach (var file in item.GetProperty("files").EnumerateObject())
            {
                data.Add(item.GetProperty("name").GetString()!, int.Parse(file.Name, System.Globalization.CultureInfo.InvariantCulture));
            }
        }
        return data;
    }

    [Fact]
    public void TheFixturesCoverEveryKind()
    {
        var kinds = Cases.Select(item => item.GetProperty("kind").GetString()).ToHashSet();
        Assert.Equal(["badge", "card", "layer", "paw", "rule"], kinds.Order(StringComparer.Ordinal));
        Assert.Contains(Cases, item => item.GetProperty("kind").GetString() == "layer"
            && item.GetProperty("files").EnumerateObject().Count() == 6);
    }

    [Fact]
    public void TheConstantsAreTheMacs()
    {
        var art = Document.Value.RootElement.GetProperty("art");
        Assert.Equal(TourCardArt.TailHeight, Int(art, "tailHeight"));
        Assert.Equal(TourCardArt.Unit, Int(art, "unit"));
        Assert.Equal(TourCardArt.BadgeSize, Int(art, "badgeSize"));
        Assert.Equal(TourCardArt.PawWidth, Int(art, "pawWidth"));
        Assert.Equal(TourCardArt.PawHeight, Int(art, "pawHeight"));
        Assert.Equal((0x2C, 0x18, 0x3C, 0xFF), Rgb(TourCardArt.Ink));
        Assert.Equal((0xF8, 0xEC, 0xD4, 0xFF), Rgb(TourCardArt.Paper));
        Assert.Equal((0xC8, 0xB8, 0xE0, 0xFF), Rgb(TourCardArt.Lilac));
    }

    private static (int, int, int, int) Rgb((byte R, byte G, byte B, byte A) color) => (color.R, color.G, color.B, color.A);

    [Theory]
    [MemberData(nameof(Images))]
    public void EachImageEqualsTheMacs(string name, int scale)
    {
        var item = Case(name);
        var expected = RgbaImage.Load(Path.Combine(Directory, item.GetProperty("files").GetProperty($"{scale}").GetString()!));

        var actual = Render(item, scale);

        Assert.Null(BubbleFixtures.Difference(expected, actual));
    }

    private RgbaImage Render(JsonElement item, int scale)
    {
        switch (item.GetProperty("kind").GetString())
        {
            case "card":
                return TourCardArt.Card(Int(item, "width"), Int(item, "bodyHeight"), Int(item, "tailX")).Image(scale);
            case "paw":
            {
                var canvas = new PixelCanvas(Int(item, "canvasWidth"), Int(item, "canvasHeight"));
                TourCardArt.DrawPaw(canvas, Int(item, "x"), Int(item, "y"));
                return canvas.Image(scale);
            }
            case "badge":
            {
                var canvas = new PixelCanvas(Int(item, "canvasWidth"), Int(item, "canvasHeight"));
                TourCardArt.DrawBadge(canvas, Int(item, "x"), Int(item, "y"));
                return canvas.Image(scale);
            }
            case "rule":
            {
                var canvas = new PixelCanvas(Int(item, "canvasWidth"), Int(item, "canvasHeight"));
                TourCardArt.DrawRule(canvas, Int(item, "x"), Int(item, "y"), Int(item, "width"));
                return canvas.Image(scale);
            }
            case "layer":
                Assert.Equal(TourCardRows.PawRow, Int(item, "pawRow"));
                Assert.Equal(Int(item, "capHeight"), _raster.Font.CapHeight);
                var rows = new TourCardRows(Int(item, "rows"), Ints(item, "ruleRows"), Ints(item, "badgeRows"));
                return TourCardArt.Layer(rows, new CardTail(TailSide.Top, Int(item, "tailX")),
                    item.GetProperty("title").GetString()!, _raster.Font, scale);
            default:
                throw new InvalidOperationException("Unknown kind.");
        }
    }

    // The canvas

    [Fact]
    public void ACanvasIsAtLeastOnePixelAndIgnoresWritesOutsideIt()
    {
        var canvas = new PixelCanvas(0, -3);
        Assert.Equal(1, canvas.Width);
        Assert.Equal(1, canvas.Height);

        canvas[5, 0] = PixelColor.Ink;
        canvas[-1, 0] = PixelColor.Ink;
        canvas.Fill(-2, -2, 10, 10, PixelColor.Lilac);

        Assert.Equal(PixelColor.Lilac, canvas[0, 0]);
        Assert.Equal(PixelColor.Clear, canvas[5, 0]);
        Assert.False(canvas.Contains(1, 0));
    }

    [Fact]
    public void ImageScalesEachCellToASquareAndLeavesClearCellsTransparent()
    {
        var canvas = new PixelCanvas(2, 1);
        canvas[1, 0] = PixelColor.Paper;

        var image = canvas.Image(3);

        Assert.Equal((6, 3), (image.Width, image.Height));
        Assert.Equal(0, image.Pixel(2, 2).A);
        Assert.Equal(TourCardArt.Paper, image.Pixel(3, 0));
        Assert.Equal(TourCardArt.Paper, image.Pixel(5, 2));
        // A scale under 1 is 1.
        Assert.Equal((2, 1), (canvas.Image(0).Width, canvas.Image(-2).Height));
    }

    // Tails toward a taskbar that is not at the top (Windows only)

    public static TheoryData<TailSide> Sides => new() { TailSide.Top, TailSide.Bottom, TailSide.Left, TailSide.Right };

    /// <summary>Inside the shape: anything but clear.</summary>
    private static bool[,] Shape(PixelCanvas canvas)
    {
        var shape = new bool[canvas.Width, canvas.Height];
        for (var y = 0; y < canvas.Height; y++)
        {
            for (var x = 0; x < canvas.Width; x++)
            {
                shape[x, y] = canvas[x, y] != PixelColor.Clear;
            }
        }
        return shape;
    }

    [Fact]
    public void TheTopTailIsTheMacCard()
    {
        foreach (var tail in new[] { -5, 0, 11, 40, 86, 160, 1000 })
        {
            var mac = TourCardArt.Card(172, 40, tail);
            var side = TourCardArt.Card(172, 40, new CardTail(TailSide.Top, tail));
            Assert.Equal(mac.Image(1), side.Image(1));
        }
    }

    [Theory]
    [MemberData(nameof(Sides))]
    public void EachTailSideIsTheTopCardTurnedWithTheMacColoringRule(TailSide side)
    {
        // A body 60 wide and 40 high; the tail on the given side, its tip 20 in from the side's start.
        var card = TourCardArt.Card(60, 40, new CardTail(side, 20));
        var vertical = side is TailSide.Top or TailSide.Bottom;
        Assert.Equal(vertical ? (60, 46) : (66, 40), (card.Width, card.Height));

        // The shape is the top card's shape (of the body along the tail's side) mirrored or turned so the tail points
        // at the side. The stepped corners are the same either way round.
        var top = vertical ? TourCardArt.Card(60, 40, 20) : TourCardArt.Card(40, 60, 20);
        var from = Shape(top);
        for (var y = 0; y < card.Height; y++)
        {
            for (var x = 0; x < card.Width; x++)
            {
                var (sx, sy) = side switch
                {
                    TailSide.Top => (x, y),
                    TailSide.Bottom => (x, card.Height - 1 - y),
                    TailSide.Left => (y, x),
                    _ => (y, card.Width - 1 - x),
                };
                Assert.Equal(from[sx, sy], card[x, y] != PixelColor.Clear);
            }
        }

        // Colored as the Mac colors any shape: ink at the edge, lilac just inside the right and bottom ink, paper else.
        var shape = Shape(card);
        bool Inside(int x, int y) => x >= 0 && y >= 0 && x < card.Width && y < card.Height && shape[x, y];
        bool Edge(int x, int y) => Inside(x, y) && (!Inside(x - 1, y) || !Inside(x + 1, y) || !Inside(x, y - 1) || !Inside(x, y + 1));
        for (var y = 0; y < card.Height; y++)
        {
            for (var x = 0; x < card.Width; x++)
            {
                var expected = !Inside(x, y) ? PixelColor.Clear
                    : Edge(x, y) ? PixelColor.Ink
                    : Edge(x + 1, y) || Edge(x, y + 1) ? PixelColor.Lilac
                    : PixelColor.Paper;
                Assert.Equal(expected, card[x, y]);
            }
        }
    }

    [Theory]
    [InlineData(TailSide.Bottom, 0, 11)]
    [InlineData(TailSide.Bottom, 1000, 48)]
    [InlineData(TailSide.Left, -3, 11)]
    [InlineData(TailSide.Right, 1000, 28)]
    public void TheTipIsClampedAwayFromTheCornersOnEverySide(TailSide side, int at, int tip)
    {
        // 60 wide and 40 high: along a side of length n the tip stays within 11 ... n − 12 (Swift card's clamp).
        var card = TourCardArt.Card(60, 40, new CardTail(side, at));
        var (x, y) = side switch
        {
            TailSide.Bottom => (tip, card.Height - 1),
            TailSide.Left => (0, tip),
            _ => (card.Width - 1, tip),
        };
        Assert.Equal(PixelColor.Ink, card[x, y]);
        Assert.Equal(1, Enumerable.Range(0, side is TailSide.Bottom ? card.Width : card.Height)
            .Count(i => side is TailSide.Bottom ? card[i, y] != PixelColor.Clear : card[x, i] != PixelColor.Clear));
    }

    [Fact]
    public void TheLayerPutsTheContentOnTheBodyWhateverTheTailSide()
    {
        var rows = new TourCardRows(150, [27, 128], [34, 62, 96]);
        var top = TourCardArt.Layer(rows, new CardTail(TailSide.Top, 100), "Make your own pet", _raster.Font, 2);
        var bottom = TourCardArt.Layer(rows, new CardTail(TailSide.Bottom, 100), "Make your own pet", _raster.Font, 2);
        var left = TourCardArt.Layer(rows, new CardTail(TailSide.Left, 60), "Make your own pet", _raster.Font, 2);
        var right = TourCardArt.Layer(rows, new CardTail(TailSide.Right, 60), "Make your own pet", _raster.Font, 2);

        // The title's line, 40 rows of the body from row 11 (the paw's top) on, is the same in each.
        var tail = TourCardArt.TailHeight * 2;
        var body = top.Cropped(new Miploo.Core.PixelRect(16, tail + 14, 300, 40));
        Assert.Equal(body, bottom.Cropped(new Miploo.Core.PixelRect(16, 14, 300, 40)));
        Assert.Equal(body, left.Cropped(new Miploo.Core.PixelRect(16 + tail, 14, 300, 40)));
        Assert.Equal(body, right.Cropped(new Miploo.Core.PixelRect(16, 14, 300, 40)));
        Assert.Equal((344, 300), (top.Width, top.Height));
        Assert.Equal((356, 288), (left.Width, left.Height));
    }

    // The buttons' face (Swift PixelButton.draw)

    [Fact]
    public void AButtonFaceHasCutCornersAShadowRowAndAPaperFace()
    {
        var face = TourCardArt.ButtonFace(10, 8, isMain: false, pressed: false, focused: false);

        string Row(int y) => string.Concat(Enumerable.Range(0, 10).Select(x => face[x, y] switch
        {
            PixelColor.Ink => '#', PixelColor.Paper => '.', PixelColor.Lilac => 'l', _ => ' ',
        }));
        Assert.Equal(new[]
        {
            "          ",
            "  ######  ",
            " #.....l# ",
            " #.....l# ",
            " #llllll# ",
            "  ######  ",
            "  ######  ",
            "          ",
        }, Enumerable.Range(0, 8).Select(Row));
    }

    [Fact]
    public void APressedFaceDropsOnePixelAndLosesItsShadowRow()
    {
        var face = TourCardArt.ButtonFace(10, 8, isMain: false, pressed: true, focused: false);

        Assert.Equal(PixelColor.Clear, face[2, 1]);
        Assert.Equal(PixelColor.Ink, face[2, 2]);
        Assert.Equal(PixelColor.Ink, face[2, 6]);
        Assert.Equal(PixelColor.Clear, face[2, 7]);
    }

    [Fact]
    public void TheMainButtonsFaceIsInkAndFocusAddsAnOuterOutline()
    {
        var main = TourCardArt.ButtonFace(10, 8, isMain: true, pressed: false, focused: false);
        // The plain button's face with every paper and lilac pixel turned ink (its lilac at [7, 2] and [3, 4] too).
        var plain = TourCardArt.ButtonFace(10, 8, isMain: false, pressed: false, focused: false);
        Assert.Equal(PixelColor.Lilac, plain[7, 2]);
        Assert.All(Enumerable.Range(0, 10), x => Assert.All(Enumerable.Range(0, 8), y =>
            Assert.Equal(plain[x, y] == PixelColor.Clear ? PixelColor.Clear : PixelColor.Ink, main[x, y])));

        var focused = TourCardArt.ButtonFace(10, 8, isMain: false, pressed: false, focused: true);
        Assert.Equal(PixelColor.Ink, focused[1, 0]);
        Assert.Equal(PixelColor.Ink, focused[0, 3]);
        Assert.Equal(PixelColor.Ink, focused[9, 6]);
        Assert.Equal(PixelColor.Clear, focused[0, 0]);
        Assert.Equal(PixelColor.Clear, focused[9, 7]);
    }

    [Fact]
    public void TooSmallAButtonHasNoFace()
    {
        var face = TourCardArt.ButtonFace(4, 9, isMain: true, pressed: false, focused: true);
        Assert.All(Enumerable.Range(0, 4), x => Assert.All(Enumerable.Range(0, 9),
            y => Assert.Equal(PixelColor.Clear, face[x, y])));
    }

    [Theory]
    [InlineData(TailSide.Top, 2)]
    [InlineData(TailSide.Left, 3)]
    public void WithoutThePixelFontTheLayerIsTheArtWithoutItsText(TailSide side, int scale)
    {
        var rows = new TourCardRows(150, [27, 128], [34, 62, 96]);
        var tail = new CardTail(side, 40);
        var canvas = TourCardArt.Card(TourCardLayout.Columns, rows.Rows - TourCardArt.TailHeight, tail);
        var (dx, dy) = side == TailSide.Top ? (0, 0) : (TourCardArt.TailHeight, -TourCardArt.TailHeight);
        TourCardArt.DrawPaw(canvas, 8 + dx, TourCardRows.PawRow + dy);
        foreach (var row in rows.RuleRows)
        {
            TourCardArt.DrawRule(canvas, 8 + dx, row + dy, TourCardLayout.Columns - 16);
        }
        foreach (var row in rows.BadgeRows)
        {
            TourCardArt.DrawBadge(canvas, 8 + dx, row + dy);
        }

        Assert.Equal(canvas.Image(scale), TourCardArt.Layer(rows, tail, "Make your own pet", null, scale));
        Assert.NotEqual(canvas.Image(scale), TourCardArt.Layer(rows, tail, "Make your own pet", _raster.Font, scale));
    }
}

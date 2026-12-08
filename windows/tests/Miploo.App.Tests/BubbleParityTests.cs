using Miploo.App.Bubbles;

namespace Miploo.App.Tests;

/// <summary>Every bubble the Mac's code rendered (Fixtures/bubbles) equals the C# render pixel for pixel, RGBA exact,
/// and every size and advance matches.</summary>
public sealed class BubbleParityTests
{
    private static readonly Lazy<BubbleRaster> Raster = new(BubbleFixtures.NewRaster);

    public static TheoryData<string> Names() => new(BubbleFixtures.Cases.Select(c => c.GetProperty("name").GetString()!));

    [Fact]
    public void TheFixturesCoverTheListedCases()
    {
        var cases = BubbleFixtures.Cases.ToList();
        Assert.True(cases.Count >= 40);
        var files = cases.Sum(c => c.GetProperty("files").EnumerateObject().Count()
                                   + (c.TryGetProperty("popIn", out var pop) ? pop.EnumerateObject().Count() : 0));
        Assert.Equal(Directory.GetFiles(BubbleFixtures.Directory, "*.png").Length, files);
    }

    [Fact]
    public void ArtMetricsMatchTheMac()
    {
        var art = Raster.Value.Art;
        var mac = BubbleFixtures.Art;
        Assert.Equal(mac.GetProperty("height").GetInt32(), art.Height);
        Assert.Equal(mac.GetProperty("tailWidth").GetInt32(), art.TailWidth);
        Assert.Equal(mac.GetProperty("tailTip").GetDouble(), art.TailTip);
        Assert.Equal(mac.GetProperty("capInset").GetInt32(), art.CapInset);
        Assert.Equal(mac.GetProperty("minimumWidth").GetInt32(), art.MinimumWidth);
        Assert.Equal(mac.GetProperty("textRowsFirst").GetInt32(), art.TextRowsFirst);
        Assert.Equal(mac.GetProperty("textRowsLast").GetInt32(), art.TextRowsLast);
        Assert.Equal(mac.GetProperty("leftEdge").GetInt32(), art.LeftEdge);
        Assert.Equal(mac.GetProperty("rightEdge").GetInt32(), art.RightEdge);
        var ink = mac.GetProperty("ink").EnumerateArray().Select(v => (byte)v.GetInt32()).ToArray();
        Assert.Equal(new BubbleArt.Pixel(ink[0], ink[1], ink[2], ink[3]), art.Ink);
        Assert.Equal(mac.GetProperty("capHeight").GetInt32(), Raster.Value.Font.CapHeight);
        Assert.Equal(PixelFont.UnitsPerPixel, mac.GetProperty("unitsPerPixel").GetDouble());
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void SizesAndAdvancesMatchTheMac(string name)
    {
        var mac = BubbleFixtures.Case(name);
        var raster = Raster.Value;
        var text = mac.GetProperty("text").GetString()!;
        var layout = raster.Layout(text, 1);
        Assert.Equal(mac.GetProperty("inkWidth").GetInt32(), layout.Width);
        Assert.Equal(mac.GetProperty("count").GetInt32(), layout.Count);
        Assert.Equal(mac.GetProperty("advance").GetInt32(), raster.Font.Advance(text));
        Assert.Equal(mac.GetProperty("canDraw").GetBoolean(), raster.CanDraw(text));
        Assert.Equal((mac.GetProperty("width").GetInt32(), mac.GetProperty("height").GetInt32()), raster.SizeFor(text));
        var width = raster.WidthFor(layout);
        Assert.Equal(mac.GetProperty("clampedTailX").GetInt32(),
            raster.Art.ClampedTailX(width, mac.GetProperty("tailX").GetInt32()));
        // The bubble is sized from the layout at the device scale; a half-pixel detail (a slash's end) can make it
        // wider than at scale 1, on the Mac as here.
        var inkWidths = mac.GetProperty("inkWidths");
        foreach (var entry in mac.GetProperty("widths").EnumerateObject())
        {
            var scale = int.Parse(entry.Name, System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(inkWidths.GetProperty(entry.Name).GetInt32(), raster.Layout(text, scale).Width);
            Assert.Equal(entry.Value.GetInt32(), raster.SizeFor(text, scale).Width);
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void BubblesMatchTheMacPixelForPixel(string name)
    {
        var mac = BubbleFixtures.Case(name);
        var raster = Raster.Value;
        var text = mac.GetProperty("text").GetString()!;
        var tailX = mac.GetProperty("tailX").GetInt32();
        var visible = mac.GetProperty("visible").GetInt32();
        foreach (var file in mac.GetProperty("files").EnumerateObject())
        {
            var scale = int.Parse(file.Name, System.Globalization.CultureInfo.InvariantCulture);
            // A centred tail is centred under the bubble at that scale's width (the generator's convention).
            var actual = raster.Render(text, mac.GetProperty("tailCentred").GetBoolean() ? null : tailX, scale, visible);
            var difference = BubbleFixtures.Difference(BubbleFixtures.Image(file.Value.GetString()!), actual);
            Assert.True(difference is null, $"{file.Value.GetString()}: {difference}");
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void PopInsMatchTheMacPixelForPixel(string name)
    {
        var mac = BubbleFixtures.Case(name);
        if (!mac.TryGetProperty("popIn", out var popIns))
        {
            return;
        }
        var raster = Raster.Value;
        var width = mac.GetProperty("width").GetInt32();
        var tailX = mac.GetProperty("tailX").GetInt32();
        foreach (var file in popIns.EnumerateObject())
        {
            var scale = int.Parse(file.Name, System.Globalization.CultureInfo.InvariantCulture);
            var actual = raster.RenderPopIn(width, tailX, scale);
            var difference = BubbleFixtures.Difference(BubbleFixtures.Image(file.Value.GetString()!), actual);
            Assert.True(difference is null, $"{file.Value.GetString()}: {difference}");
        }
    }
}

using Miploo.App.Bubbles;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Tests;

public sealed class BubbleArtTests
{
    private static readonly Lazy<BubbleRaster> Raster = new(BubbleFixtures.NewRaster);

    private static BubbleArt Art => Raster.Value.Art;

    [Fact]
    public void TheSpriteAndFontAreEmbeddedAndTheLicenceShipsBesideTheApp()
    {
        var assembly = typeof(BubbleRaster).Assembly;
        Assert.Contains(BubbleRaster.SpriteResource, assembly.GetManifestResourceNames());
        Assert.Contains(BubbleRaster.FontResource, assembly.GetManifestResourceNames());
        var licence = Path.Combine(Path.GetDirectoryName(assembly.Location)!, "OFL.txt");
        Assert.True(File.Exists(licence), licence);
        Assert.Contains("SIL OPEN FONT LICENSE", File.ReadAllText(licence), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ComposedBubblesAreAtLeastTheMinimumWidthAndKeepTheTailBetweenTheCaps()
    {
        var art = Art;
        Assert.Equal(art.MinimumWidth, art.Compose(0, 0).Width);
        Assert.Equal(art.MinimumWidth, art.Compose(-5, 0).Width);
        Assert.Equal(art.Height, art.Compose(40, 10).Height);
        Assert.Equal(art.CapInset, art.ClampedTailX(40, int.MinValue));
        Assert.Equal(40 - art.CapInset - art.TailWidth, art.ClampedTailX(40, int.MaxValue));
        Assert.Equal(art.Compose(40, art.CapInset), art.Compose(40, -100));
        Assert.Equal(art.Compose(40, 40 - art.CapInset - art.TailWidth), art.Compose(40, 1000));
        Assert.NotEqual(art.Compose(40, art.CapInset), art.Compose(40, art.CapInset + 1));
    }

    [Fact]
    public void AScaledImageIsTheComposedOneInWholeBlocks()
    {
        var art = Art;
        var one = art.Compose(33, 12);
        var three = art.Image(33, 12, 3);
        Assert.Equal(one.Width * 3, three.Width);
        for (var y = 0; y < three.Height; y++)
        {
            for (var x = 0; x < three.Width; x++)
            {
                Assert.Equal(one.Pixel(x / 3, y / 3), three.Pixel(x, y));
            }
        }
        // Every pixel is fully opaque or fully clear: nothing is blended.
        for (var i = 3; i < one.Pixels.Length; i += 4)
        {
            Assert.True(one.Pixels[i] is 0 or 255);
        }
        Assert.Equal(one, art.Image(33, 12, 0));
    }

    [Fact]
    public void ScalingUsesThePetFramesIntegerModel()
    {
        var image = Raster.Value.Render("Hi!", scale: 2);
        Assert.Same(image, BubbleRaster.Scaled(image, 1));
        foreach (var factor in new[] { 1.25, 1.5, 1.75, 2.5, 0.5 })
        {
            var width = (int)Math.Round(image.Width * factor, MidpointRounding.AwayFromZero);
            var height = (int)Math.Round(image.Height * factor, MidpointRounding.AwayFromZero);
            Assert.Equal(FrameBitmaps.Scaled(image, width, height), BubbleRaster.Scaled(image, factor));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => BubbleRaster.Scaled(image, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => BubbleRaster.Scaled(image, double.NaN));
        Assert.Equal((1, 1), Size(BubbleRaster.Scaled(image, 1e-9)));
    }

    [Fact]
    public void ASpriteWithoutTheBubblesShapeIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => BubbleArt.Load(new RgbaImage(2, 2, (0, 0, 0, 0))));
        Assert.Throws<InvalidDataException>(() => BubbleArt.Load(new RgbaImage(10, 10, (0, 0, 0, 0))));
        Assert.Throws<InvalidDataException>(() => BubbleArt.Load(new RgbaImage(10, 10, (255, 255, 255, 255))));
        // A bubble with no tail.
        var sprite = BubbleFixtures.Image("hi@1.png");
        var noTail = sprite.Cropped(new PixelRect(0, 0, sprite.Width, Art.TextRowsLast + 2));
        Assert.Throws<InvalidDataException>(() => BubbleArt.Load(noTail));
    }

    [Fact]
    public void AFontThatCannotBeReadIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => PixelFont.Load(new MemoryStream([1, 2, 3])));
        Assert.Throws<InvalidDataException>(() => PixelFont.Load(new MemoryStream()));
    }

    private static (int, int) Size(RgbaImage image) => (image.Width, image.Height);
}

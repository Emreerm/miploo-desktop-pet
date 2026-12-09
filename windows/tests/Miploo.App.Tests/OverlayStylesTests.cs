using Miploo.App.Bubbles;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;
using static Miploo.App.Platform.OverlayStyles;

namespace Miploo.App.Tests;

/// <summary>The overlay styles as a pure function (what <c>WindowsWindowStyler</c> applies), and the bubble art's fitness
/// for the colour key the bubble windows use on redirection surfaces.</summary>
public sealed class OverlayStylesTests
{
    private const long Base = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
    private const long Through = WS_EX_LAYERED | WS_EX_TRANSPARENT;

    public static TheoryData<WindowMode, OverlayKind, bool, bool, long, bool, string> Table => new()
    {
        // Pets: unchanged from before the overlay kind (mode decides; composition does not).
        { WindowMode.Layered, OverlayKind.Pet, true, false, Base | WS_EX_LAYERED, false, "alpha" },
        { WindowMode.Layered, OverlayKind.Pet, true, true, Base | Through, false, "alpha" },
        { WindowMode.Layered, OverlayKind.Pet, false, true, Base | Through, false, "alpha" },
        { WindowMode.Region, OverlayKind.Pet, false, false, Base, true, "none" },
        { WindowMode.Region, OverlayKind.Pet, false, true, Base, true, "none" },
        { WindowMode.Region, OverlayKind.Pet, true, true, Base, true, "none" },
        { WindowMode.Plain, OverlayKind.Pet, false, true, Base | WS_EX_TRANSPARENT, false, "none" },
        { WindowMode.Plain, OverlayKind.Pet, false, false, Base, false, "none" },
        // Bubbles: layered and transparent in every mode, never a region; alpha on composition, key otherwise.
        { WindowMode.Layered, OverlayKind.Bubble, true, false, Base | Through, false, "alpha" },
        { WindowMode.Layered, OverlayKind.Bubble, false, false, Base | Through, false, "key" },
        { WindowMode.Region, OverlayKind.Bubble, false, false, Base | Through, false, "key" },
        { WindowMode.Region, OverlayKind.Bubble, false, true, Base | Through, false, "key" },
        { WindowMode.Region, OverlayKind.Bubble, true, false, Base | Through, false, "alpha" },
        { WindowMode.Plain, OverlayKind.Bubble, false, false, Base | Through, false, "key" },
        { WindowMode.Plain, OverlayKind.Bubble, true, true, Base | Through, false, "alpha" },
        // The tour card: takes every click in its rectangle, never activated, never layered or cut to a region.
        { WindowMode.Layered, OverlayKind.Card, true, false, Base, false, "none" },
        { WindowMode.Layered, OverlayKind.Card, false, true, Base, false, "none" },
        { WindowMode.Region, OverlayKind.Card, false, false, Base, false, "none" },
        { WindowMode.Region, OverlayKind.Card, true, true, Base, false, "none" },
        { WindowMode.Plain, OverlayKind.Card, false, true, Base, false, "none" },
    };

    [Theory]
    [MemberData(nameof(Table))]
    public void ThePlanForEachModeKindAndComposition(WindowMode mode, OverlayKind kind, bool composed, bool passThrough,
                                                     long exStyle, bool region, string layered)
    {
        var plan = Plan(mode, kind, composed, passThrough, exStyle: 0);

        Assert.Equal(exStyle, plan.ExStyle);
        Assert.Equal(region, plan.UsesRegion);
        var expected = layered switch
        {
            "alpha" => new LayeredAttributes(LWA_ALPHA, 255, 0),
            "key" => new LayeredAttributes(LWA_COLORKEY, 0, 0x00FF00FF),
            _ => (LayeredAttributes?)null,
        };
        Assert.Equal(expected, plan.Layered);
        Assert.Equal(layered == "key", plan.NeedsKeyBackground);
    }

    [Theory]
    [InlineData(OverlayKind.Pet)]
    [InlineData(OverlayKind.Bubble)]
    [InlineData(OverlayKind.Card)]
    public void UnrelatedBitsAreKeptAndTheTaskbarBitIsDropped(OverlayKind kind)
    {
        const long other = 0x0000_0100 | WS_EX_NOREDIRECTIONBITMAP;
        var plan = Plan(WindowMode.Layered, kind, composed: true, passThrough: false, exStyle: other | WS_EX_APPWINDOW);

        Assert.Equal(other, plan.ExStyle & other);
        Assert.Equal(0, plan.ExStyle & WS_EX_APPWINDOW);
    }

    [Fact]
    public void ABubbleTurnsTransparentToTheMouseEvenWhenItsPetSaysNot()
    {
        foreach (var mode in new[] { WindowMode.Layered, WindowMode.Region, WindowMode.Plain })
        {
            foreach (var composed in new[] { true, false })
            {
                var plan = Plan(mode, OverlayKind.Bubble, composed, passThrough: false, exStyle: WS_EX_TRANSPARENT);
                Assert.Equal(Through, plan.ExStyle & Through);
            }
        }
    }

    [Fact]
    public void TheKeyIsMagentaAsAColorRef()
    {
        Assert.Equal((255, 0, 255), BubbleKey);
        Assert.Equal(0x00FF00FFu, BubbleKeyColorRef);
    }

    [Fact]
    public void TheBundledArtPassesTheColourKeyCheck()
    {
        using var raster = BubbleRaster.LoadBundled();
        BubbleResources.CheckForColourKey(raster);
        using var resources = SpeechBubbles.Bundled();
        Assert.NotNull(resources.Raster);
    }

    /// <summary>Every image a bubble window can show (pop-in and every reveal step, scales 1 to 6) is fully opaque or
    /// fully clear and never shows the key, so the colour key removes exactly the background.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void EveryBubbleImageIsBinaryAlphaWithoutTheKey(int scale)
    {
        using var raster = BubbleRaster.LoadBundled();
        const string text = "Selam Boncuk! Nereye? ğüşİö";
        var layout = raster.Layout(text, scale);
        var width = raster.WidthFor(layout);
        var tailX = (width - raster.Art.TailWidth) / 2;
        var images = new List<RgbaImage> { new BubbleImageKey(text, width, tailX, true, 0, scale).Render(raster) };
        for (var visible = 0; visible <= layout.Count; visible += 5)
        {
            images.Add(new BubbleImageKey(text, width, tailX, false, visible, scale).Render(raster, layout));
        }
        images.Add(new BubbleImageKey(text, width, tailX, false, layout.Count, scale).Render(raster, layout));
        foreach (var image in images)
        {
            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    var (r, g, b, a) = image.Pixel(x, y);
                    Assert.True(a is 0 or 255, $"({x},{y}) has alpha {a} at scale {scale}");
                    Assert.False(a == 255 && (r, g, b) == BubbleKey, $"({x},{y}) is the key colour at scale {scale}");
                }
            }
        }
    }

    /// <summary>A partly transparent sprite pixel needs no case here: the art itself makes every pixel fully opaque or
    /// fully clear (<see cref="BubbleArt.Image"/>), which the check confirms on what it composes.</summary>
    [Fact]
    public void ArtThatUsesTheKeyColourIsRefusedAndMeansNoBubbles()
    {
        var sprite = BundledSprite();
        // The first opaque pixel of the sprite (in a cap, so every bubble uses it).
        var (x, y) = FirstOpaque(sprite);
        sprite.SetPixel(x, y, (BubbleKey.R, BubbleKey.G, BubbleKey.B, (byte)255));
        using var fontStream = typeof(BubbleRaster).Assembly.GetManifestResourceStream(BubbleRaster.FontResource)
            ?? throw new InvalidOperationException("No font resource.");
        // Owned by the resources below, which dispose it when the check refuses the art.
        var broken = new BubbleRaster(BubbleArt.Load(sprite), PixelFont.Load(fontStream));

        Assert.Throws<InvalidDataException>(() => BubbleResources.CheckForColourKey(broken));
        var lines = new List<string>();
        var resources = new BubbleResources(() => broken, lines.Add);
        Assert.Null(resources.Raster);
        Assert.Contains("no speech bubbles", Assert.Single(lines));
    }

    private static RgbaImage BundledSprite()
    {
        using var stream = typeof(BubbleRaster).Assembly.GetManifestResourceStream(BubbleRaster.SpriteResource)
            ?? throw new InvalidOperationException("No sprite resource.");
        using var directory = new TempDirectory("miploo-sprite");
        Directory.CreateDirectory(directory.Path);
        var path = Path.Combine(directory.Path, "bubble.png");
        using (var file = File.Create(path))
        {
            stream.CopyTo(file);
        }
        return RgbaImage.Load(path);
    }

    private static (int X, int Y) FirstOpaque(RgbaImage image)
    {
        for (var x = 0; x < image.Width; x++)
        {
            for (var y = 0; y < image.Height; y++)
            {
                if (image.Pixel(x, y).A == 255)
                {
                    return (x, y);
                }
            }
        }
        throw new InvalidOperationException("The sprite has no opaque pixel.");
    }
}

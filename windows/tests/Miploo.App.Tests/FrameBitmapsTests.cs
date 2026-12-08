using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Miploo.App.Shell;
using Miploo.App.Views;
using Miploo.Core;

namespace Miploo.App.Tests;

public sealed class FrameBitmapsTests
{
    private static readonly (byte R, byte G, byte B, byte A) Half = (200, 100, 51, 128);
    private static readonly (byte R, byte G, byte B, byte A) Opaque = (12, 34, 56, 255);
    private static readonly (byte R, byte G, byte B, byte A) Clear = (0, 0, 0, 0);

    /// <summary>3 x 2: (0,0) half alpha, (1,0) opaque, (2,0) transparent; row 1 transparent except (0,1) opaque, so
    /// the two facings differ.</summary>
    private static RgbaImage Sample()
    {
        var image = new RgbaImage(3, 2, fill: Clear);
        image.SetPixel(0, 0, Half);
        image.SetPixel(1, 0, Opaque);
        image.SetPixel(0, 1, Opaque);
        return image;
    }

    private static (byte B, byte G, byte R, byte A) Premultiplied((byte R, byte G, byte B, byte A) c) =>
        ((byte)Math.Round(c.B * c.A / 255.0, MidpointRounding.AwayFromZero),
         (byte)Math.Round(c.G * c.A / 255.0, MidpointRounding.AwayFromZero),
         (byte)Math.Round(c.R * c.A / 255.0, MidpointRounding.AwayFromZero), c.A);

    [Fact]
    public void PremultiplyingRoundsToTheNearestValue()
    {
        for (var a = 0; a <= 255; a++)
        {
            for (var c = 0; c <= 255; c++)
            {
                var exact = c * a / 255.0;
                Assert.Equal((byte)Math.Round(exact, MidpointRounding.AwayFromZero), FrameBitmaps.Premultiply((byte)c, (byte)a));
            }
        }
    }

    [Fact]
    public void ScalingPicksThePixelUnderEachPixelCentre()
    {
        // 2 rows drawn 3 tall: window row 1 samples at source y 1.0 exactly and takes row 1.
        Assert.Equal(new[] { 0, 1, 1 }, FrameBitmaps.SourceIndices(2, 3));
        Assert.Equal(new[] { 0, 0, 1, 1, 2, 2 }, FrameBitmaps.SourceIndices(3, 6));
        Assert.Equal(new[] { 1, 3, 5 }, FrameBitmaps.SourceIndices(6, 3));
        Assert.Equal(new[] { 1 }, FrameBitmaps.SourceIndices(3, 1));

        var image = new RgbaImage(3, 2, fill: Clear);
        image.SetPixel(0, 0, Half);
        image.SetPixel(2, 1, Opaque);
        var scaled = FrameBitmaps.Scaled(image, 6, 3);
        Assert.Equal(6, scaled.Width);
        Assert.Equal(3, scaled.Height);
        Assert.Equal(Half, scaled.Pixel(1, 0));
        Assert.Equal(Clear, scaled.Pixel(2, 0));
        Assert.Equal(Opaque, scaled.Pixel(5, 1));
        Assert.Equal(Opaque, scaled.Pixel(4, 2));
        Assert.Equal(Clear, scaled.Pixel(3, 2));
        Assert.Same(image, FrameBitmaps.Scaled(image, 3, 2));
    }

    /// <summary>The stretch the app draws is the one <see cref="ScreenSpace.InsetPixels"/> and
    /// <see cref="ScreenSpace.DrawnRegion"/> are derived for: the transparent rows under the feet match, and every drawn
    /// pixel lies inside the region.</summary>
    [Fact]
    public void ScalingAgreesWithTheGeometry()
    {
        var random = new Random(7);
        for (var run = 0; run < 400; run++)
        {
            var width = random.Next(1, 40);
            var height = random.Next(1, 40);
            var image = new RgbaImage(width, height, fill: Clear);
            var block = new Miploo.Core.PixelRect(random.Next(0, width), random.Next(0, height), 0, 0);
            block = block with { Width = random.Next(1, width - block.X + 1), Height = random.Next(1, height - block.Y + 1) };
            for (var y = block.Y; y < block.Y + block.Height; y++)
            {
                for (var x = block.X; x < block.X + block.Width; x++)
                {
                    image.SetPixel(x, y, (1, 2, 3, (byte)random.Next(1, 256)));
                }
            }
            var inset = height - block.Y - block.Height;
            var windowWidth = random.Next(1, 90);
            var windowHeight = random.Next(1, 90);
            var scaled = FrameBitmaps.Scaled(image, windowWidth, windowHeight);
            var region = ScreenSpace.DrawnRegion(block, width, height, windowWidth, windowHeight);
            int lowest = -1;
            for (var y = 0; y < windowHeight; y++)
            {
                for (var x = 0; x < windowWidth; x++)
                {
                    if (scaled.Pixel(x, y).A == 0)
                    {
                        continue;
                    }
                    lowest = Math.Max(lowest, y);
                    Assert.NotNull(region);
                    Assert.True(region!.Value.Contains(new Avalonia.PixelPoint(x, y)), $"run {run}: ({x},{y}) outside {region}");
                }
            }
            if (lowest >= 0)
            {
                Assert.Equal(ScreenSpace.InsetPixels(inset, height, windowHeight), windowHeight - 1 - lowest);
            }
        }
    }

    [Fact]
    public void PixelsBecomePremultipliedBgra()
    {
        var bytes = FrameBitmaps.ToPremultipliedBgra(Sample());
        Assert.Equal(new byte[] { 26, 50, 100, 128 }, bytes[0..4]);
        Assert.Equal(new byte[] { 56, 34, 12, 255 }, bytes[4..8]);
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, bytes[8..12]);
    }

    [Fact]
    public void ABitmapKeepsExactPixelsForBothFacings()
    {
        HeadlessApp.Run(() =>
        {
            var action = new LoadedAction([Sample(), Sample()], new ActionTiming(2, 4), loops: true, scale: 1);
            var (right, left) = FrameBitmaps.For(action);
            try
            {
                Assert.Equal(2, right.Count);
                Assert.Equal(2, left.Count);
                foreach (var bitmap in right.Concat(left))
                {
                    Assert.Equal(new PixelSize(3, 2), bitmap.PixelSize);
                    Assert.Equal(new Size(3, 2), bitmap.Size);
                }
                var r = new ReadBack(right[0]);
                Assert.Equal(Premultiplied(Half), r[0, 0]);
                Assert.Equal(Premultiplied(Opaque), r[1, 0]);
                Assert.Equal(Premultiplied(Clear), r[2, 0]);
                Assert.Equal(Premultiplied(Opaque), r[0, 1]);
                Assert.Equal(Premultiplied(Clear), r[2, 1]);
                var l = new ReadBack(left[1]);
                Assert.Equal(Premultiplied(Clear), l[0, 0]);
                Assert.Equal(Premultiplied(Opaque), l[1, 0]);
                Assert.Equal(Premultiplied(Half), l[2, 0]);
                Assert.Equal(Premultiplied(Opaque), l[2, 1]);
                Assert.Equal(Premultiplied(Clear), l[0, 1]);
            }
            finally
            {
                foreach (var bitmap in right.Concat(left))
                {
                    bitmap.Dispose();
                }
            }
        });
    }

    /// <summary>Drawn by the pet view into a transparent window (one source pixel per window pixel), the half-alpha
    /// pixel and the transparent pixel come out exactly as stored: no blending with a background, no filtering.</summary>
    [Fact]
    public void DrawnPixelsSurviveExactly()
    {
        HeadlessApp.Run(() =>
        {
            using var bitmap = FrameBitmaps.ToBitmap(Sample());
            var frame = Rendering.Capture(bitmap, 3, 2, scaling: 1);
            Assert.Equal(Premultiplied(Half), frame[0, 0]);
            Assert.Equal(Premultiplied(Opaque), frame[1, 0]);
            Assert.Equal(Premultiplied(Clear), frame[2, 0]);
            Assert.Equal(Premultiplied(Opaque), frame[0, 1]);
            Assert.Equal(Premultiplied(Clear), frame[1, 1]);
        });
    }

    [Fact]
    public void PetBitmapsCoverEveryActionAndAreDisposedWithThePet()
    {
        HeadlessApp.Run(() =>
        {
            var pet = ControllerPets.Full();
            var bitmaps = new PetBitmaps(pet);
            foreach (var (action, loaded) in pet.Actions)
            {
                for (var index = 0; index < loaded.Frames.Count; index++)
                {
                    Assert.NotNull(bitmaps.Get(action, index, facingLeft: false));
                    Assert.NotNull(bitmaps.Get(action, index, facingLeft: true));
                }
                Assert.Null(bitmaps.Get(action, loaded.Frames.Count, facingLeft: false));
                Assert.Null(bitmaps.Get(action, -1, facingLeft: true));
            }
            bitmaps.Dispose();
            Assert.Null(bitmaps.Get(PetAction.Walk, 0, facingLeft: false));
            bitmaps.Dispose();
        });
    }

    [Fact]
    public void AMissingActionHasNoBitmap()
    {
        HeadlessApp.Run(() =>
        {
            using var bitmaps = new PetBitmaps(ControllerPets.Pet());
            Assert.Null(bitmaps.Get(PetAction.Petted, 0, facingLeft: false));
        });
    }
}

/// <summary>Renders a <see cref="PetView"/> in a headless window and reads the frame back.</summary>
internal static class Rendering
{
    /// <summary>A borderless transparent window of exactly <paramref name="columns"/> x <paramref name="rows"/>
    /// physical pixels at <paramref name="scaling"/>, filled by a pet view showing <paramref name="bitmap"/>.</summary>
    public static ReadBack Capture(Bitmap bitmap, int columns, int rows, double scaling, Control? content = null)
    {
        var view = content ?? new PetView { Bitmap = bitmap };
        var window = new Window
        {
            WindowDecorations = WindowDecorations.None,
            Background = Brushes.Transparent,
            TransparencyBackgroundFallback = Brushes.Transparent,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            CanResize = false,
            Content = view,
        };
        Avalonia.Headless.HeadlessWindowExtensions.SetRenderScaling(window, scaling);
        window.Width = WindowDips.ForPixels(columns, scaling);
        window.Height = WindowDips.ForPixels(rows, scaling);
        window.Show();
        try
        {
            using var captured = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)
                ?? throw new InvalidOperationException("No frame was rendered.");
            var result = new ReadBack(captured);
            Assert.Equal(columns, result.Width);
            Assert.Equal(rows, result.Height);
            return result;
        }
        finally
        {
            window.Close();
        }
    }
}

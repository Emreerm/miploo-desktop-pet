using Miploo.Core;

namespace Miploo.App.Tests;

public sealed class PawIconTests
{
    [Fact]
    public void ThePawIsAThirtyTwoPixelImageWithClearCornersAndASolidPad()
    {
        var image = PawIcon.CreateImage();

        Assert.Equal(PawIcon.Size, image.Width);
        Assert.Equal(PawIcon.Size, image.Height);
        Assert.Equal(0, image.Pixel(0, 0).A);
        Assert.Equal(0, image.Pixel(31, 31).A);
        Assert.Equal(255, image.Pixel(16, 21).A);
        // Light pad inside, dark outline at the pad's edge.
        Assert.True(image.Pixel(16, 21).R > 200);
        Assert.True(image.Pixel(16, 29).R < 120);
    }

    [Fact]
    public void ThePngDecodesToTheSameShape()
    {
        var path = Path.Combine(Path.GetTempPath(), $"miploo-paw-{Guid.NewGuid():N}.png");
        try
        {
            File.WriteAllBytes(path, PawIcon.CreatePng());

            // Alpha survives exactly; colour of partly transparent pixels may round through premultiplication.
            var drawn = PawIcon.CreateImage();
            var decoded = RgbaImage.Load(path);
            Assert.Equal((drawn.Width, drawn.Height), (decoded.Width, decoded.Height));
            for (var y = 0; y < drawn.Height; y++)
            {
                for (var x = 0; x < drawn.Width; x++)
                {
                    Assert.Equal(drawn.Pixel(x, y).A, decoded.Pixel(x, y).A);
                }
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
}

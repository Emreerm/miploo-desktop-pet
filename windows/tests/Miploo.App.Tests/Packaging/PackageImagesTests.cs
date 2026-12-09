using Miploo.Core;
using Miploo.Packaging;

namespace Miploo.App.Tests.Packaging;

/// <summary>The tile images under <c>windows/packaging/images/</c> are the generator's output from the Mac app's icon.
/// <c>windows/packaging/Make-Images.sh</c> runs <see cref="TheCommittedImagesAreTheGeneratorsOutput"/> with
/// <see cref="WriteVariable"/> set to that folder, which writes the images instead of failing.</summary>
public sealed class PackageImagesTests
{
    public const string WriteVariable = "MIPLOO_WRITE_PACKAGE_IMAGES";

    [Fact]
    public void TheCommittedImagesAreTheGeneratorsOutput()
    {
        var source = RgbaImage.Load(PackagingFiles.IconSourcePath);
        var writeTo = Environment.GetEnvironmentVariable(WriteVariable);
        var committedFolder = PackagingFiles.ImagesFolder;
        if (!string.IsNullOrEmpty(writeTo))
        {
            // Writing mode: the copies next to the tests predate this run, so the check reads the files just written.
            PackageImages.WriteAll(source, writeTo);
            committedFolder = writeTo;
        }

        var scratch = Directory.CreateTempSubdirectory("miploo-package-images-");
        try
        {
            foreach (var image in PackageImages.All)
            {
                // Both sides go through the same PNG encode and decode, so the comparison is exact.
                var generated = Path.Combine(scratch.FullName, image.FileName);
                PackageImages.Render(source, image).WritePng(generated);
                var committed = Path.Combine(committedFolder, image.FileName);
                Assert.True(File.Exists(committed), $"{image.FileName} is missing: run windows/packaging/Make-Images.sh");
                Assert.True(RgbaImage.Load(generated) == RgbaImage.Load(committed),
                    $"{image.FileName} differs from the generator's output: run windows/packaging/Make-Images.sh");
            }
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    [Fact]
    public void RenderingIsDeterministic()
    {
        var source = Checker(256);
        foreach (var image in PackageImages.All.Where(i => i.IconSide <= 256))
        {
            Assert.Equal(PackageImages.Render(source, image), PackageImages.Render(source, image));
        }
    }

    [Fact]
    public void DownscalingAveragesEachBlockWithoutDarkeningTransparentEdges()
    {
        // 2 x 2: opaque red, transparent, opaque red, transparent -> one pixel of red at half alpha, not dark red.
        var source = new RgbaImage(2, 2, new byte[] { 255, 0, 0, 255, 0, 0, 0, 0, 255, 0, 0, 255, 0, 0, 0, 0 });

        var scaled = PackageImages.Downscale(source, 1, 1);

        Assert.Equal((255, 0, 0, 128), Tuple(scaled.Pixel(0, 0)));
    }

    [Fact]
    public void DownscalingByANonWholeFactorWeighsPartlyCoveredPixels()
    {
        // 3 x 1 -> 2 x 1: the middle pixel is split evenly between the two outputs.
        var source = new RgbaImage(3, 1, new byte[] { 0, 0, 0, 255, 90, 90, 90, 255, 180, 180, 180, 255 });

        var scaled = PackageImages.Downscale(source, 2, 1);

        Assert.Equal((30, 30, 30, 255), Tuple(scaled.Pixel(0, 0)));
        Assert.Equal((150, 150, 150, 255), Tuple(scaled.Pixel(1, 0)));
    }

    [Fact]
    public void AnImageKeepsAUniformColourWhenScaled()
    {
        var source = new RgbaImage(97, 97, (10, 200, 30, 255));

        var scaled = PackageImages.Downscale(source, 44, 44);

        for (var y = 0; y < 44; y++)
        {
            for (var x = 0; x < 44; x++)
            {
                Assert.Equal((10, 200, 30, 255), Tuple(scaled.Pixel(x, y)));
            }
        }
    }

    [Fact]
    public void TheIconIsCentredOnATransparentCanvas()
    {
        var wide = PackageImages.All.Single(i => i.FileName == "Wide310x150Logo.scale-100.png");
        var rendered = PackageImages.Render(new RgbaImage(128, 128, (255, 255, 255, 255)), wide);

        Assert.Equal((310, 150), (rendered.Width, rendered.Height));
        Assert.Equal(0, rendered.Pixel(0, 0).A);
        Assert.Equal(0, rendered.Pixel(309, 149).A);
        Assert.Equal(255, rendered.Pixel(155, 75).A);
        var bounds = rendered.OpaqueBounds()!.Value;
        Assert.Equal(wide.IconSide, bounds.Width);
        Assert.Equal(wide.IconSide, bounds.Height);
        Assert.InRange(bounds.X - (310 - bounds.X - bounds.Width), -1, 1);
        Assert.InRange(bounds.Y - (150 - bounds.Y - bounds.Height), -1, 1);
    }

    [Fact]
    public void TheMacIconSourceIsTheExpectedSquare()
    {
        var source = RgbaImage.Load(PackagingFiles.IconSourcePath);

        Assert.Equal(1024, source.Width);
        Assert.Equal(1024, source.Height);
        Assert.All(PackageImages.All, image => Assert.True(image.IconSide <= source.Width, image.FileName));
    }

    private static (int, int, int, int) Tuple((byte R, byte G, byte B, byte A) p) => (p.R, p.G, p.B, p.A);

    private static RgbaImage Checker(int side)
    {
        var image = new RgbaImage(side, side, (0, 0, 0, 0));
        for (var y = 0; y < side; y++)
        {
            for (var x = 0; x < side; x++)
            {
                image.SetPixel(x, y, (x + y) % 2 == 0
                    ? ((byte)x, (byte)y, (byte)200, (byte)255)
                    : ((byte)0, (byte)0, (byte)0, (byte)(x * 3)));
            }
        }
        return image;
    }
}

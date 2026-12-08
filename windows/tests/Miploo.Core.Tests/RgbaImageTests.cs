namespace Miploo.Core.Tests;

public sealed class RgbaImageTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _tempPath;

    public RgbaImageTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"RgbaImageTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
        _tempPath = Path.Combine(_tempDirectory, "image.png");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Best effort, as the Swift tearDown's `try?`.
        }
    }

    [Fact]
    public void PngRoundTripKeepsOpaqueAndTransparentPixels()
    {
        var img = new RgbaImage(2, 1, [255, 0, 255, 255, 0, 0, 0, 0]);
        img.WritePng(_tempPath);
        Assert.Equal(img, RgbaImage.Load(_tempPath));
    }

    [Fact]
    public void CropAndOpaqueBounds()
    {
        var img = new RgbaImage(4, 4, fill: (0, 0, 0, 0));
        img.SetPixel(1, 2, (10, 20, 30, 255));
        img.SetPixel(2, 3, (40, 50, 60, 255));
        var bounds = img.OpaqueBounds();
        Assert.Equal(new PixelRect(X: 1, Y: 2, Width: 2, Height: 2), bounds);

        var cropped = img.Cropped(new PixelRect(X: 1, Y: 2, Width: 2, Height: 2));
        Assert.Equal(2, cropped.Width);
        Assert.Equal(2, cropped.Height);
        Assert.True(cropped.Pixel(0, 0) == (10, 20, 30, 255));
        Assert.True(cropped.Pixel(1, 1) == (40, 50, 60, 255));
        Assert.True(cropped.Pixel(1, 0) == (0, 0, 0, 0));
    }

    [Fact]
    public void OpaqueBoundsNilWhenEmpty()
    {
        var img = new RgbaImage(3, 3, fill: (255, 255, 255, 127));
        Assert.Null(img.OpaqueBounds());
    }

    [Fact]
    public void FlipHorizontally()
    {
        var img = new RgbaImage(2, 1, [1, 2, 3, 255, 4, 5, 6, 255]);
        var flipped = img.FlippedHorizontally();
        Assert.Equal([4, 5, 6, 255, 1, 2, 3, 255], flipped.Pixels);
    }

    [Fact]
    public void UnreadableFileThrows()
    {
        var missing = Path.Combine(_tempDirectory, "nonexistent", "screenpet", "missing.png");
        var error = Assert.Throws<ImageError>(() => RgbaImage.Load(missing));
        Assert.Equal(ImageErrorKind.Unreadable, error.Kind);
    }

    [Fact]
    public void FixtureLoads()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample-walk.png");
        Assert.True(File.Exists(path), $"missing fixture {path}");
        var img = RgbaImage.Load(path);
        Assert.Equal(2172, img.Width);
        Assert.Equal(724, img.Height);
        Assert.Equal(2172 * 724 * 4, img.Pixels.Length);
    }

    // C#-only (task 2 review I1): RgbaImage is a reference type; Clone() is the Swift value copy.
    [Fact]
    public void CloneIsIndependent()
    {
        var original = new RgbaImage(2, 1, [1, 2, 3, 255, 4, 5, 6, 255]);
        var clone = original.Clone();
        Assert.Equal(original, clone);
        Assert.NotSame(original.Pixels, clone.Pixels);

        clone.SetPixel(0, 0, (9, 9, 9, 9));
        Assert.True(original.Pixel(0, 0) == (1, 2, 3, 255));
        Assert.NotEqual(original, clone);
        Assert.True(original != clone);
    }

    // C#-only (task 2 review M6): any file the codec rejects is Unreadable, as ImageIO's failure is in Swift.
    [Fact]
    public void EmptyFileIsUnreadable()
    {
        File.WriteAllBytes(_tempPath, []);
        var error = Assert.Throws<ImageError>(() => RgbaImage.Load(_tempPath));
        Assert.Equal(ImageErrorKind.Unreadable, error.Kind);
        Assert.Equal(_tempPath, error.Detail);
    }

    [Fact]
    public void TextFileIsUnreadable()
    {
        File.WriteAllText(_tempPath, "not a png, just some text\n");
        var error = Assert.Throws<ImageError>(() => RgbaImage.Load(_tempPath));
        Assert.Equal(ImageErrorKind.Unreadable, error.Kind);
        Assert.Equal(_tempPath, error.Detail);
    }
}

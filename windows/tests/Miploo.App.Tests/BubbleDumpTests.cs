using Miploo.App.Bubbles;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Tests;

public sealed class BubbleDumpTests : IDisposable
{
    private readonly TempDirectory _root = new("miploo-bubbledump");

    public BubbleDumpTests()
    {
        Directory.CreateDirectory(_root.Path);
    }

    public void Dispose() => _root.Dispose();

    [Theory]
    [InlineData(1.0, 2)]
    [InlineData(1.25, 3)]
    [InlineData(1.75, 4)]
    public void WritesWhatTheBubbleWindowShows(double scale, int perPixel)
    {
        var path = Path.Combine(_root.Path, "bubble.png");
        var output = new StringWriter();
        var error = new StringWriter();

        var code = BubbleDump.Write("Selam Boncuk! Nereye?", path, scale, output, error);

        Assert.True(code == 0, error.ToString());
        using var raster = BubbleRaster.LoadBundled();
        var layout = raster.Layout("Selam Boncuk! Nereye?", perPixel);
        var width = raster.WidthFor(layout);
        var key = new BubbleImageKey("Selam Boncuk! Nereye?", width, (width - raster.Art.TailWidth) / 2, false, 21,
            perPixel);
        var expected = key.Render(raster);
        var written = RgbaImage.Load(path);
        Assert.Equal(expected.Width, written.Width);
        Assert.Equal(expected.Height, written.Height);
        Assert.Equal(expected.Pixels, written.Pixels);
        Assert.Contains($"at {perPixel} px each", output.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("日本語")]
    [InlineData("abcdefghijklmnopqrstuvwxyz!")]
    public void ALineTheAppWouldNotShowIsRefused(string text)
    {
        var path = Path.Combine(_root.Path, "bubble.png");
        var error = new StringWriter();

        Assert.Equal(BubbleDump.Failed, BubbleDump.Write(text, path, 1, TextWriter.Null, error));

        Assert.Contains("not shown by the app", error.ToString());
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void AnUnwritablePathOrMissingArtFailsWithoutThrowing()
    {
        var error = new StringWriter();
        Assert.Equal(BubbleDump.Failed,
            BubbleDump.Write("Hi", Path.Combine(_root.Path, "missing", "dir", "b.png"), 1, TextWriter.Null, error));
        Assert.Contains("failed", error.ToString());

        Assert.Equal(BubbleDump.Failed,
            BubbleDump.Write("Hi", Path.Combine(_root.Path, "b.png"), 1, TextWriter.Null, TextWriter.Null,
                () => throw new InvalidDataException("no sprite")));
    }
}

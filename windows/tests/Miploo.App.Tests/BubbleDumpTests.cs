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
    [InlineData(1.0, PetSize.Medium, 2)]
    [InlineData(1.25, PetSize.Medium, 3)]
    [InlineData(1.75, PetSize.Medium, 4)]
    [InlineData(1.0, PetSize.Small, 1)]
    [InlineData(1.0, PetSize.Large, 3)]
    [InlineData(2.0, PetSize.Small, 3)]
    public void WritesWhatTheBubbleWindowShows(double scale, PetSize size, int perPixel)
    {
        var path = Path.Combine(_root.Path, "bubble.png");
        var output = new StringWriter();
        var error = new StringWriter();

        var code = BubbleDump.Write("Selam Boncuk! Nereye?", path, scale, size, output, error);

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

        Assert.Equal(BubbleDump.Failed, BubbleDump.Write(text, path, 1, PetSize.Medium, TextWriter.Null, error));

        Assert.Contains("not shown by the app", error.ToString());
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("--dump-bubble Hi")]
    [InlineData("--dump-bubble Hi --root /r")]
    [InlineData("--dump-bubble")]
    [InlineData("--dump-bubble --scale 2")]
    public void AMalformedDumpIsAUsageErrorAndNeverStartsTheApp(string line)
    {
        var args = line.Split(' ');
        var error = new StringWriter();

        var code = BubbleDump.Run(LaunchOptions.Parse(args), TextWriter.Null, error);

        Assert.Equal(BubbleDump.Failed, code);
        Assert.Equal(BubbleDump.Usage, error.ToString().TrimEnd());
    }

    [Fact]
    public void RunWritesAWellFormedDumpAndIsNullWithoutOne()
    {
        var path = Path.Combine(_root.Path, "run.png");
        Assert.Null(BubbleDump.Run(LaunchOptions.Parse(["--root", "/r"]), TextWriter.Null, TextWriter.Null));

        Assert.Equal(0, BubbleDump.Run(LaunchOptions.Parse(["--dump-bubble", "Hi", path, "--scale", "1.5"]),
            TextWriter.Null, TextWriter.Null));
        Assert.Equal(3 * 26, RgbaImage.Load(path).Height);

        // The pet size comes from --size, medium without it (the app's default).
        Assert.Equal(0, BubbleDump.Run(LaunchOptions.Parse(["--dump-bubble", "Hi", path, "--size", "small"]),
            TextWriter.Null, TextWriter.Null));
        Assert.Equal(1 * 26, RgbaImage.Load(path).Height);
        Assert.Equal(0, BubbleDump.Run(LaunchOptions.Parse(["--dump-bubble", "Hi", path, "--size", "large"]),
            TextWriter.Null, TextWriter.Null));
        Assert.Equal(3 * 26, RgbaImage.Load(path).Height);
        Assert.Equal(0, BubbleDump.Run(LaunchOptions.Parse(["--dump-bubble", "Hi", path]), TextWriter.Null,
            TextWriter.Null));
        Assert.Equal(2 * 26, RgbaImage.Load(path).Height);
    }

    [Fact]
    public void AnUnwritablePathOrMissingArtFailsWithoutThrowing()
    {
        var error = new StringWriter();
        Assert.Equal(BubbleDump.Failed,
            BubbleDump.Write("Hi", Path.Combine(_root.Path, "missing", "dir", "b.png"), 1, PetSize.Medium,
                TextWriter.Null, error));
        Assert.Contains("failed", error.ToString());

        Assert.Equal(BubbleDump.Failed,
            BubbleDump.Write("Hi", Path.Combine(_root.Path, "b.png"), 1, PetSize.Medium, TextWriter.Null, TextWriter.Null,
                () => throw new InvalidDataException("no sprite")));
    }
}

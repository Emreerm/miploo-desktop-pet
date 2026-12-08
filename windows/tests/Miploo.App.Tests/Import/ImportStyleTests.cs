using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Miploo.App.Views.Import;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 3: the import window's tokens are the Mac's (Swift <c>ImportStyle</c>), and the transparency
/// checkerboard draws its cells as the Mac's does, in light and dark.</summary>
public sealed class ImportStyleTests
{
    [Fact]
    public void TheAccentAndCheckerboardAreTheMacsColours()
    {
        // sRGB (0.80, 0.10, 0.47) and (1.00, 0.42, 0.71); whites 1.0 / 0.93 and 0.17 / 0.21.
        Assert.Equal(Color.FromRgb(204, 26, 120), ImportStyle.Light.Accent);
        Assert.Equal(Color.FromRgb(255, 107, 181), ImportStyle.Dark.Accent);
        Assert.Equal(Color.FromRgb(255, 255, 255), ImportStyle.Light.CheckerLight);
        Assert.Equal(Color.FromRgb(237, 237, 237), ImportStyle.Light.CheckerDark);
        Assert.Equal(Color.FromRgb(43, 43, 43), ImportStyle.Dark.CheckerLight);
        Assert.Equal(Color.FromRgb(54, 54, 54), ImportStyle.Dark.CheckerDark);
    }

    [Fact]
    public void TheSizesAreTheMacs()
    {
        Assert.Equal(new Size(720, 819), ImportStyle.WindowSize);
        Assert.Equal(54, ImportStyle.PetStripHeight);
        Assert.Equal(34, ImportStyle.PetChipHeight);
        Assert.Equal(26, ImportStyle.PetThumbnailSize);
        Assert.Equal(480, ImportStyle.MinimumWindowHeight);
        Assert.Equal(10, ImportStyle.CornerRadius);
        Assert.Equal(420, ImportStyle.DropZoneMinimumHeight);
        Assert.Equal(0.08, ImportStyle.DropTargetWash);
        Assert.Equal(2, ImportStyle.DropTargetLineWidth);
        Assert.Equal([6.0, 5.0], ImportStyle.DropDash);
        Assert.Equal(28, ImportStyle.RailWidth);
        Assert.Equal(14, ImportStyle.PawCells.Count);
    }

    [Fact]
    public void DarkAndVariantsBuiltOnItAreDark()
    {
        Assert.Same(ImportStyle.Dark, ImportStyle.For(ThemeVariant.Dark));
        Assert.Same(ImportStyle.Dark, ImportStyle.For(new ThemeVariant("Night", ThemeVariant.Dark)));
        Assert.Same(ImportStyle.Light, ImportStyle.For(ThemeVariant.Light));
        Assert.Same(ImportStyle.Light, ImportStyle.For(ThemeVariant.Default));
        Assert.Same(ImportStyle.Light, ImportStyle.For(null));
    }

    [Fact]
    public void TheDashIsCountedInLineWidths()
    {
        Assert.Equal([3.0, 2.5], ImportStyle.Dash(2));
        Assert.Equal([4.8, 4.0], ImportStyle.Dash(1.25));
        Assert.Equal([6.0, 5.0], ImportStyle.Dash(0));
    }

    [Fact]
    public void OpacityMultipliesTheColoursOwnAlpha()
    {
        Assert.Equal(Color.FromArgb(20, 204, 26, 120), ImportStyle.WithOpacity(ImportStyle.Light.Accent, 0.08));
        Assert.Equal(Color.FromArgb(64, 1, 2, 3), ImportStyle.WithOpacity(Color.FromArgb(128, 1, 2, 3), 0.5));
        Assert.Equal(Color.FromArgb(128, 1, 2, 3), ImportStyle.WithOpacity(Color.FromArgb(128, 1, 2, 3), 7));
    }

    [Fact]
    public void TheDarkCellsStartAtTheTopLeftAndAlternate()
    {
        var cells = Checkerboard.DarkCells(new Size(20, 12), 8);

        // 3 columns (the last cut by the edge) × 2 rows: (0,0), (2,0), (1,1).
        Assert.Equal([new Rect(0, 0, 8, 8), new Rect(16, 0, 8, 8), new Rect(8, 8, 8, 8)], cells);
        Assert.Empty(Checkerboard.DarkCells(new Size(0, 10), 8));
        Assert.Empty(Checkerboard.DarkCells(new Size(10, 10), 0));
        Assert.Empty(Checkerboard.DarkCells(new Size(10, 10), double.NaN));
        Assert.Single(Checkerboard.DarkCells(new Size(8, 8), 8));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCheckerboardDrawsBothColoursInTheirCells(bool dark)
    {
        HeadlessApp.Run(() =>
        {
            var palette = dark ? ImportStyle.Dark : ImportStyle.Light;
            var window = new Window
            {
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
                SizeToContent = SizeToContent.WidthAndHeight,
                Content = new Checkerboard { Cell = 10, Width = 40, Height = 20 },
            };
            window.Show();

            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame");
            var shown = new ReadBack(frame);
            Color At(int x, int y)
            {
                var scale = shown.Width / 40.0;
                var (b, g, r, _) = shown[(int)((x + 0.5) * scale), (int)((y + 0.5) * scale)];
                return Color.FromRgb(r, g, b);
            }

            Assert.Equal(palette.CheckerDark, At(5, 5));
            Assert.Equal(palette.CheckerLight, At(15, 5));
            Assert.Equal(palette.CheckerDark, At(25, 5));
            Assert.Equal(palette.CheckerLight, At(5, 15));
            Assert.Equal(palette.CheckerDark, At(15, 15));
            window.Close();
        });
    }
}

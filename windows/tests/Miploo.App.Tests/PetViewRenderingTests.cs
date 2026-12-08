using System.Text;
using Avalonia;
using Miploo.App.Shell;
using Miploo.App.Views;
using Miploo.Core;

namespace Miploo.App.Tests;

/// <summary>The sampling model <see cref="ScreenSpace.InsetPixels"/> and <see cref="ScreenSpace.DrawnRegion"/> rely on
/// (the whole canvas over the whole window, nearest-neighbour, destination pixel d showing source pixel
/// floor((d + 0.5)·S/D), top-down), checked on Avalonia's Skia renderer: a headless window capture, and the offscreen
/// path <c>--dump-frame</c> uses. Each source pixel carries its row in red and its column in green, so every window
/// pixel tells which source pixel it shows.</summary>
/// <remarks>
/// <para>Measured on macOS (Skia raster, both paths) when Skia does the stretch itself: every pixel follows the model
/// except where the sample lands exactly on a pixel boundary (s = (d + 0.5)·S/D a whole number). There the result
/// depends on floating-point noise: at display scale 1 Skia takes the lower index (s − 1), at other scales either
/// index (16 x 12 drawn 11 x 10 at scale 1.5: window row 2, s = 3.0, shows source row 3; at scale 1 it shows row 2).
/// So no formula can predict ties. The app therefore stretches frames itself (<see cref="FrameBitmaps.Scaled"/>, the
/// model in integers) and has the renderer draw them one to one, which these tests show to be exact at scales 1 to
/// 2.</para>
/// <para>The GPU path used on Windows (ANGLE/Direct3D) is not covered here.</para>
/// </remarks>
public sealed class PetViewRenderingTests
{
    private enum Path
    {
        Window,
        Offscreen,
    }

    private static readonly Path[] BothPaths = [Path.Window, Path.Offscreen];

    /// <summary><paramref name="columns"/> x <paramref name="rows"/>; the bottom <paramref name="inset"/> rows are
    /// transparent, every other pixel is opaque with R = row, G = column.</summary>
    private static RgbaImage Coded(int columns, int rows, int inset)
    {
        var image = new RgbaImage(columns, rows, fill: (0, 0, 0, 0));
        for (var y = 0; y < rows - inset; y++)
        {
            for (var x = 0; x < columns; x++)
            {
                image.SetPixel(x, y, ((byte)y, (byte)x, 9, 255));
            }
        }
        return image;
    }

    private static int Model(int destination, int source, int destinationCount) =>
        (int)((2L * destination + 1) * source / (2L * destinationCount));

    private static bool IsTie(int destination, int source, int destinationCount) =>
        (2L * destination + 1) * source % (2L * destinationCount) == 0;

    /// <summary>Which source row each window row shows (−1 = transparent), read in column 0.</summary>
    private static string RowMap(ReadBack frame)
    {
        var text = new StringBuilder();
        for (var y = 0; y < frame.Height; y++)
        {
            var pixel = frame[0, y];
            text.Append(y).Append("->").Append(pixel.A == 0 ? -1 : pixel.R).Append(' ');
        }
        return text.ToString();
    }

    /// <summary>Draws <paramref name="image"/> (facing left: mirrored) into a window of <paramref name="columns"/> x
    /// <paramref name="rows"/> physical pixels, checks every pixel against the model and returns the transparent rows
    /// under the feet.</summary>
    /// <param name="preScaled">As the app draws: stretched by <see cref="FrameBitmaps.Scaled"/>, then drawn one to
    /// one. Otherwise the renderer stretches, and pixels that sample on a tie are not checked.</param>
    private static int Check(RgbaImage image, int inset, int columns, int rows, double scaling, bool facingLeft,
                             bool preScaled, Path path)
    {
        var result = 0;
        HeadlessApp.Run(() =>
        {
            var shown = facingLeft ? image.FlippedHorizontally() : image;
            using var bitmap = FrameBitmaps.ToBitmap(preScaled ? FrameBitmaps.Scaled(shown, columns, rows) : shown);
            // The app's view never stretches (it draws one to one); Skia's own stretch is measured with a plain
            // stretching control.
            var frame = (path, preScaled) switch
            {
                (Path.Window, true) => Rendering.Capture(bitmap, columns, rows, scaling),
                (Path.Window, false) => Rendering.Capture(bitmap, columns, rows, scaling, new StretchingView(bitmap)),
                (_, true) => Offscreen(bitmap, columns, rows, scaling),
                _ => StretchedOffscreen(bitmap, columns, rows, scaling),
            };
            Assert.Equal(columns, frame.Width);
            Assert.Equal(rows, frame.Height);
            var map = RowMap(frame);
            for (var y = 0; y < rows; y++)
            {
                var sourceRow = Model(y, image.Height, rows);
                for (var x = 0; x < columns; x++)
                {
                    if (!preScaled && (IsTie(y, image.Height, rows) || IsTie(x, image.Width, columns)))
                    {
                        continue;
                    }
                    var sampled = Model(x, image.Width, columns);
                    var column = facingLeft ? image.Width - 1 - sampled : sampled;
                    var pixel = frame[x, y];
                    var where = $"{path} {(preScaled ? "pre-scaled" : "stretched")} {image.Width}x{image.Height} " +
                        $"(inset {inset}) -> {columns}x{rows} at {scaling}, {(facingLeft ? "left" : "right")}: ({x},{y})";
                    if (sourceRow >= image.Height - inset)
                    {
                        Assert.True(pixel.A == 0, $"{where} should be transparent, shows R={pixel.R} G={pixel.G} A={pixel.A}; rows: {map}");
                    }
                    else
                    {
                        Assert.True(pixel.A == 255 && pixel.R == sourceRow && pixel.G == column && pixel.B == 9,
                            $"{where} shows R={pixel.R} G={pixel.G} A={pixel.A}, the model says row {sourceRow} column {column}; rows: {map}");
                    }
                }
            }
            for (var y = rows - 1; y >= 0 && frame[0, y].A == 0; y--)
            {
                result++;
            }
        });
        return result;
    }

    private static ReadBack Offscreen(Avalonia.Media.Imaging.Bitmap bitmap, int columns, int rows, double scaling)
    {
        using var target = PetView.RenderOffscreen(bitmap, new PixelSize(columns, rows), scaling);
        return new ReadBack(target);
    }

    private static ReadBack StretchedOffscreen(Avalonia.Media.Imaging.Bitmap bitmap, int columns, int rows, double scaling)
    {
        var view = new StretchingView(bitmap) { UseLayoutRounding = false };
        var size = new Size(columns / scaling, rows / scaling);
        view.Measure(size);
        view.Arrange(new Rect(size));
        using var target = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(columns, rows),
            new Vector(96 * scaling, 96 * scaling));
        target.Render(view);
        return new ReadBack(target);
    }

    /// <summary>The whole bitmap over the whole control, nearest-neighbour: how the pet view drew before it drew one to
    /// one only, kept to measure Skia's own stretch.</summary>
    private sealed class StretchingView : Avalonia.Controls.Control
    {
        private readonly Avalonia.Media.Imaging.Bitmap _bitmap;

        public StretchingView(Avalonia.Media.Imaging.Bitmap bitmap)
        {
            _bitmap = bitmap;
            Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(this,
                Avalonia.Media.Imaging.BitmapInterpolationMode.None);
            ClipToBounds = true;
        }

        public override void Render(Avalonia.Media.DrawingContext context) =>
            context.DrawImage(_bitmap, new Rect(_bitmap.Size), new Rect(Bounds.Size));
    }

    /// <summary>The review's example: 64 rows, 3 transparent under the feet, drawn 53 rows tall leaves 2 rows under
    /// the feet, as <see cref="ScreenSpace.InsetPixels"/> says. Row map: 0→0, 1→1, 2→3, 3→4, …, 49→59, 50→60, 51 and
    /// 52 transparent; row 26 samples on a tie (s = 32.0) and shows source row 32 (Skia stretching at scale 1 shows
    /// row 31 there).</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void ADownscaledCanvasLeavesTheRowsInsetPixelsSays(double scaling)
    {
        foreach (var path in BothPaths)
        {
            var inset = Check(Coded(8, 64, 3), 3, 7, 53, scaling, facingLeft: false, preScaled: true, path);
            Assert.Equal(2, inset);
            Assert.Equal(ScreenSpace.InsetPixels(3, 64, 53), inset);
        }
    }

    /// <summary>The tie: 2 rows, the lower one transparent, drawn 3 rows tall. Window row 1 samples exactly at source
    /// y 1.0, the transparent row, so 2 rows are transparent, as <see cref="ScreenSpace.InsetPixels"/> says.</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void AtATieTheSampleTakesTheNextRow(double scaling)
    {
        foreach (var path in BothPaths)
        {
            var inset = Check(Coded(2, 2, 1), 1, 3, 3, scaling, facingLeft: false, preScaled: true, path);
            Assert.Equal(2, inset);
            Assert.Equal(ScreenSpace.InsetPixels(1, 2, 3), inset);
        }
    }

    /// <summary>The facing-left frame is the mirror image, sampled the same way (sizes with ties on both axes, and one
    /// unscaled size).</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void AFlippedFrameIsMirroredColumnByColumn(double scaling)
    {
        foreach (var path in BothPaths)
        {
            Check(Coded(5, 6, 1), 1, 13, 9, scaling, facingLeft: true, preScaled: true, path);
            Check(Coded(16, 12, 2), 2, 11, 10, scaling, facingLeft: true, preScaled: true, path);
            Check(Coded(7, 9, 2), 2, 7, 9, scaling, facingLeft: true, preScaled: true, path);
        }
    }

    /// <summary>Up- and downscales at the usual Windows display scales, both facings, both paths: every pixel follows
    /// the model and the rows under the feet are <see cref="ScreenSpace.InsetPixels"/>.</summary>
    [Fact]
    public void PreScaledFramesFollowTheModelAtEveryScale()
    {
        (int Columns, int Rows, int Inset, int WindowColumns, int WindowRows)[] cases =
        [
            (20, 16, 2, 30, 24), (20, 16, 2, 13, 11), (24, 24, 5, 40, 37), (24, 24, 5, 17, 19),
            (10, 7, 3, 21, 22), (32, 48, 7, 25, 35), (6, 6, 1, 6, 6), (12, 9, 4, 47, 31), (64, 64, 3, 53, 53),
            (96, 96, 4, 125, 125), (48, 40, 6, 60, 50),
        ];
        foreach (var scaling in new[] { 1.0, 1.25, 1.5, 1.75, 2.0 })
        {
            foreach (var (columns, rows, inset, windowColumns, windowRows) in cases)
            {
                foreach (var facingLeft in new[] { false, true })
                {
                    foreach (var path in BothPaths)
                    {
                        var measured = Check(Coded(columns, rows, inset), inset, windowColumns, windowRows, scaling,
                            facingLeft, preScaled: true, path);
                        Assert.Equal(ScreenSpace.InsetPixels(inset, rows, windowRows), measured);
                    }
                }
            }
        }
    }

    /// <summary>When Skia stretches the canvas itself, it agrees with the model everywhere except on ties (which this
    /// test leaves out); the reason the app does not let it.</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void SkiasOwnStretchFollowsTheModelAwayFromTies(double scaling)
    {
        foreach (var path in BothPaths)
        {
            Check(Coded(8, 64, 3), 3, 7, 53, scaling, facingLeft: false, preScaled: false, path);
            Check(Coded(16, 12, 2), 2, 11, 10, scaling, facingLeft: true, preScaled: false, path);
            Check(Coded(20, 16, 2), 2, 30, 24, scaling, facingLeft: false, preScaled: false, path);
        }
    }

    /// <summary>The view draws one bitmap pixel per physical pixel: the whole control when the sizes agree, else the
    /// bitmap's own size from the top-left corner (pixels, then DIPs at the scale).</summary>
    [Theory]
    [InlineData(250, 52, 250, 52, 1.25)]
    [InlineData(251, 53, 250, 52, 1.25)]
    [InlineData(252, 52, 250, 52, 1.5)]
    [InlineData(249, 51, 250, 52, 1.75)]
    [InlineData(161, 108, 160, 108, 1.0)]
    public void TheDestinationIsOneToOneFromTheTopLeft(int clientWidth, int clientHeight, int bitmapWidth,
        int bitmapHeight, double scaling)
    {
        var bounds = new Size(clientWidth / scaling, clientHeight / scaling);

        var rect = PetView.Destination(bounds, new PixelSize(bitmapWidth, bitmapHeight), scaling);

        if (clientWidth == bitmapWidth && clientHeight == bitmapHeight)
        {
            Assert.Equal(new Rect(bounds), rect);
            return;
        }
        Assert.Equal(0, rect.X);
        Assert.Equal(0, rect.Y);
        Assert.Equal(bitmapWidth, (int)Math.Round(rect.Width * scaling));
        Assert.Equal(bitmapHeight, (int)Math.Round(rect.Height * scaling));
    }

    /// <summary>A client one pixel wider and taller than its bitmap (or one smaller) shows the bitmap unstretched from
    /// the top-left: every pixel where the bitmap puts it, so the feet row (above <c>inset</c> transparent rows) stays
    /// where <see cref="ScreenSpace"/> placed it, every drawn pixel lies inside the window region
    /// <see cref="ScreenSpace.DrawnRegion"/> gives for the wanted size (which adds a one-pixel margin), and the extra
    /// column and row stay clear.</summary>
    [Theory]
    [InlineData(1.0, 1)]
    [InlineData(1.25, 1)]
    [InlineData(1.75, 1)]
    [InlineData(1.0, -1)]
    [InlineData(1.5, -1)]
    public void AMismatchedClientDrawsFromTheTopLeftAndKeepsTheRegionLinedUp(double scaling, int extra)
    {
        HeadlessApp.Run(() =>
        {
            const int width = 10, height = 8, inset = 2;
            var image = Coded(width, height, inset);
            using var bitmap = FrameBitmaps.ToBitmap(image);
            var columns = width + extra;
            var rows = height + extra;
            var frame = Rendering.Capture(bitmap, columns, rows, scaling);
            var region = ScreenSpace.DrawnRegion(new Miploo.Core.PixelRect(0, 0, width, height - inset), width, height,
                width, height);
            Assert.NotNull(region);
            var drawn = region.Value;
            for (var y = 0; y < rows; y++)
            {
                for (var x = 0; x < columns; x++)
                {
                    var pixel = frame[x, y];
                    var opaqueInBitmap = x < width && y < height - inset;
                    if (!opaqueInBitmap)
                    {
                        Assert.True(pixel.A == 0, $"({x},{y}) at {scaling}, {extra:+0;-0} should be clear, is {pixel.R},{pixel.G},{pixel.A}");
                        continue;
                    }
                    Assert.True(x >= drawn.X && x < drawn.Right && y >= drawn.Y && y < drawn.Bottom,
                        $"({x},{y}) is drawn outside the window region {drawn}");
                    Assert.True(pixel.A == 255 && pixel.R == y && pixel.G == x,
                        $"({x},{y}) at {scaling}, {extra:+0;-0} shows R={pixel.R} G={pixel.G} A={pixel.A}, expected row {y} column {x}");
                }
            }
            // The feet row: the last opaque row is where the bitmap has it, whatever the client size.
            Assert.Equal(height - inset - 1, Enumerable.Range(0, rows).Last(y => frame[0, y].A == 255));
        });
    }
}

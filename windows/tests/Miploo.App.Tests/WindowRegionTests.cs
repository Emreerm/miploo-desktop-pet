using Avalonia;
using Miploo.App.Shell;
using Miploo.Core;
using ScreenRect = Avalonia.PixelRect;
using SpriteRect = Miploo.Core.PixelRect;

namespace Miploo.App.Tests;

/// <summary>The window region for <c>IWindowStyler.SetHitArea</c>: its region mode clips drawing too, so it must
/// cover every drawn pixel (alpha &gt; 0), not only the opaque hit area.</summary>
public sealed class WindowRegionTests
{
    public static TheoryData<double> Scales => [1.0, 1.25, 1.5, 2.0];

    /// <summary>A 20 x 16 canvas: the opaque block of <see cref="ControllerPets"/>, plus faint pixels (alpha 1 and 40)
    /// outside it on the left and at the top, so the drawn bounds are wider than the opaque bounds and not
    /// symmetric (the mirrored frame differs).</summary>
    private static RgbaImage SoftFrame()
    {
        var image = TestFrames.Canvas(ControllerPets.CanvasWidth, ControllerPets.CanvasHeight, ControllerPets.Block);
        image.SetPixel(1, 6, (10, 10, 10, 1));
        image.SetPixel(9, 1, (10, 10, 10, 40));
        return image;
    }

    private static LoadedAction SoftAction(int frames, double fps, bool loops) =>
        new(Enumerable.Range(0, frames).Select(_ => SoftFrame()).ToArray(), new ActionTiming(frames, fps), loops, 1.0);

    private static LoadedPet SoftPet() => ControllerPets.Pet(PetAction.AllCases.ToDictionary(action => action,
        action => SoftAction(2, 5, action.Loops)));

    /// <summary>Every window pixel that the nearest-neighbour stretch (pixel-centre sampling) fills from a source
    /// pixel with alpha &gt; 0.</summary>
    private static IEnumerable<PixelPoint> DrawnWindowPixels(RgbaImage image, int windowWidth, int windowHeight)
    {
        for (var y = 0; y < windowHeight; y++)
        {
            var row = (int)Math.Floor((y + 0.5) * image.Height / windowHeight);
            for (var x = 0; x < windowWidth; x++)
            {
                var column = (int)Math.Floor((x + 0.5) * image.Width / windowWidth);
                if (image.Pixel(column, row).A > 0)
                {
                    yield return new PixelPoint(x, y);
                }
            }
        }
    }

    private static bool Contains(ScreenRect rect, PixelPoint point) =>
        point.X >= rect.X && point.X < rect.Right && point.Y >= rect.Y && point.Y < rect.Bottom;

    [Fact]
    public void LoadedActionsMeasureEverythingDrawnNextToTheOpaqueBounds()
    {
        var action = SoftAction(1, 5, loops: true);

        // Opaque block: columns 4..15, rows 4..13. Faint pixels at (1, 6) and (9, 1).
        Assert.Equal(new SpriteRect(4, 4, 12, 10), action.OpaqueBounds[0]);
        Assert.Equal(new SpriteRect(1, 1, 15, 13), action.DrawnBounds[0]);
        // Mirrored over 20 columns: 1..15 becomes 4..18.
        Assert.Equal(new SpriteRect(4, 1, 15, 13), action.FlippedDrawnBounds[0]);

        var empty = new LoadedAction([TestFrames.Canvas(8, 8, block: null)], new ActionTiming(1, 5), true, 1.0);
        Assert.Null(empty.DrawnBounds[0]);
        Assert.Null(empty.FlippedDrawnBounds[0]);
    }

    [Fact]
    public void ThePetLoaderKeepsTheDrawnBoundsOfEachFrame()
    {
        using var library = new TestLibrary("miploo-region");
        var id = library.AddPet(store => TestFrames.Save(store, PetAction.Walk, [SoftFrame(), SoftFrame()]));

        var pet = Assert.IsType<LoadedPet>(PetLoader.Load(library.Library.Store(id)));

        Assert.Equal([new SpriteRect(1, 1, 15, 13), new SpriteRect(1, 1, 15, 13)],
            pet.Actions[PetAction.Walk].DrawnBounds.ToArray());
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void TheRegionContainsEveryDrawnPixelForBothFacings(double scale)
    {
        var area = new ScreenRect(-1824, 48, 1824, 1032);
        var driver = new ControllerDriver(SoftPet(), new ScreenSpace(area, scale), seed: 5);
        var checkedFacings = new HashSet<bool>();

        driver.Run(120, frame =>
        {
            if (!checkedFacings.Add(frame.FacingLeft) && driver.Now % 7 > 0.1)
            {
                return; // Check each facing once, then a sample of later frames.
            }
            var region = Assert.NotNull(frame.WindowRegion);
            var window = driver.WindowPixels();
            Assert.True(region.Width > 0 && region.Height > 0);
            Assert.True(region.X >= 0 && region.Y >= 0 && region.Right <= window.Width && region.Bottom <= window.Height);
            var loaded = driver.Controller.Pet.Actions[frame.Action];
            var image = (frame.FacingLeft ? loaded.Flipped : loaded.Frames)[frame.FrameIndex];
            var drawn = DrawnWindowPixels(image, window.Width, window.Height).ToList();
            Assert.NotEmpty(drawn);
            Assert.All(drawn, pixel => Assert.True(Contains(region, pixel), $"{pixel} outside {region}"));
            // Wider than the opaque hit area, but not the whole window: the canvas has transparent margins.
            Assert.True(region.Width < window.Width || region.Height < window.Height);
        });

        Assert.Equal(2, checkedFacings.Count);
    }

    [Fact]
    public void TheRegionIsTheWholeWindowWhilePressedOrDragged()
    {
        var driver = new ControllerDriver(SoftPet(), new ScreenSpace(new ScreenRect(0, 0, 2560, 1392), 1.25));
        driver.Tick();
        Assert.NotNull(driver.Frame.WindowRegion);
        var down = driver.OnPet();
        driver.Cursor = down;
        driver.ButtonDown = true;

        Assert.Null(driver.Controller.PointerPressed(down).WindowRegion);
        Assert.Null(driver.Tick().WindowRegion);
        var moved = new PixelPoint(down.X, down.Y - 20);
        driver.Cursor = moved;
        Assert.Null(driver.Controller.PointerMoved(moved).WindowRegion);
        Assert.Null(driver.Tick().WindowRegion);

        driver.ButtonDown = false;
        driver.Controller.PointerReleased(moved);
        Assert.NotNull(driver.Tick().WindowRegion);
    }

    [Fact]
    public void AReleaseWithoutADragShapesTheWindowAgainAtOnce()
    {
        var driver = new ControllerDriver(SoftPet(), new ScreenSpace(new ScreenRect(0, 0, 2560, 1392), 1));
        driver.Tick();
        var down = driver.OnPet();
        driver.Controller.PointerPressed(down);

        var frame = driver.Controller.PointerReleased(down);

        Assert.NotNull(frame.WindowRegion);
    }

    [Fact]
    public void AFullyTransparentFrameGetsTheWholeWindowNotAnEmptyRegion()
    {
        var walk = new LoadedAction(
            [TestFrames.Canvas(20, 16, ControllerPets.Block), TestFrames.Canvas(20, 16, block: null)],
            new ActionTiming(2, 1000), loops: true, 1.0);
        var pet = ControllerPets.Pet(new Dictionary<PetAction, LoadedAction> { [PetAction.Walk] = walk });
        var driver = new ControllerDriver(pet, new ScreenSpace(new ScreenRect(0, 0, 2560, 1392), 1));
        var seen = new HashSet<int>();

        driver.Run(10, frame =>
        {
            seen.Add(frame.FrameIndex);
            if (frame.FrameIndex == 1 && !driver.Snapshot.HoldsFirstFrame)
            {
                Assert.Null(frame.WindowRegion);
            }
            else
            {
                Assert.NotNull(frame.WindowRegion);
            }
        });

        Assert.Contains(1, seen);
    }

    [Fact]
    public void TheRegionCoversTheStretchedPixelsForAnySizesAndIsNeverEmpty()
    {
        foreach (var (columns, rows) in new[] { (20, 16), (7, 5), (64, 48), (3, 200) })
        {
            foreach (var (windowColumns, windowRows) in new[] { (1, 1), (5, 3), (31, 23), (128, 102), (205, 157) })
            {
                for (var x = 0; x < columns; x += Math.Max(1, columns / 5))
                {
                    for (var y = 0; y < rows; y += Math.Max(1, rows / 5))
                    {
                        var drawn = new SpriteRect(x, y, Math.Min(3, columns - x), Math.Min(2, rows - y));
                        var image = TestFrames.Canvas(columns, rows, drawn, alpha: 1);

                        var region = Assert.NotNull(ScreenSpace.DrawnRegion(drawn, columns, rows, windowColumns,
                            windowRows));

                        Assert.True(region.Width > 0 && region.Height > 0);
                        Assert.True(region.X >= 0 && region.Y >= 0 && region.Right <= windowColumns
                            && region.Bottom <= windowRows);
                        Assert.All(DrawnWindowPixels(image, windowColumns, windowRows),
                            pixel => Assert.True(Contains(region, pixel)));
                    }
                }
            }
        }
    }

    [Fact]
    public void TheRegionIsTheStretchedBoundsPlusOnePixel()
    {
        // 20 x 16 canvas over 40 x 32: block columns 4..15 → 8..31, rows 4..13 → 8..27; one more on each side.
        var region = ScreenSpace.DrawnRegion(new SpriteRect(4, 4, 12, 10), 20, 16, 40, 32);

        Assert.Equal(new ScreenRect(7, 7, 26, 22), region);
        Assert.Equal(new ScreenRect(0, 0, 40, 32), ScreenSpace.DrawnRegion(new SpriteRect(0, 0, 20, 16), 20, 16, 40, 32));
        Assert.Null(ScreenSpace.DrawnRegion(new SpriteRect(0, 0, 0, 0), 20, 16, 40, 32));
        Assert.Null(ScreenSpace.DrawnRegion(new SpriteRect(1, 1, 2, 2), 20, 16, 0, 32));
    }
}

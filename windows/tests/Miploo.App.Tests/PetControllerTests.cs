using Avalonia;
using Miploo.App.Shell;
using Miploo.Core;
using Miploo.Core.Tests;
using ScreenRect = Avalonia.PixelRect;

namespace Miploo.App.Tests;

public sealed class PetControllerTests
{
    /// <summary>The usual layout: monitor at 0,0, taskbar at the bottom.</summary>
    private static readonly ScreenRect Usual = new(0, 0, 2560, 1392);

    /// <summary>A work area that does not start at 0,0 (taskbar on the left and at the top, monitor not leftmost).</summary>
    private static readonly ScreenRect Offset = new(-1824, 48, 1824, 1032);

    public static TheoryData<double, ScreenRect> ScalesAndAreas()
    {
        var data = new TheoryData<double, ScreenRect>();
        foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
        {
            data.Add(scale, Offset);
            data.Add(scale, Usual);
        }
        return data;
    }

    public static TheoryData<double> Scales => [1.0, 1.25, 1.5];

    private static ControllerDriver Driver(LoadedPet? pet = null, double scale = 1, ScreenRect? area = null,
                                           double? startX = null, ulong seed = 1) =>
        new(pet ?? ControllerPets.Full(), new ScreenSpace(area ?? Usual, scale), startX, seed);

    /// <summary>Physical pixels between the window's bottom edge and the lowest opaque drawn row.</summary>
    private static int FeetInset(PetFrame frame, double scale) =>
        ScreenSpace.InsetPixels(ControllerPets.CanvasHeight - ControllerPets.Block.Y - ControllerPets.Block.Height,
            ControllerPets.CanvasHeight, ControllerDriver.WindowPixels(frame, scale).Height);

    /// <summary>Puts the pet into a 3–8 s pause where it stands (the engine's own after-drag placement).</summary>
    private static void Stand(ControllerDriver driver)
    {
        driver.Controller.Engine.Place(driver.Snapshot.X);
        driver.Controller.ResetClock();
        driver.Tick();
    }

    /// <summary>Presses on the pet and drags it past the threshold; returns where the cursor went down.</summary>
    private static PixelPoint StartDrag(ControllerDriver driver, bool tickFirst = true)
    {
        var down = driver.OnPet();
        driver.Cursor = down;
        driver.ButtonDown = true;
        if (tickFirst)
        {
            driver.Tick();
        }
        driver.Controller.PointerPressed(down);
        var step = (int)Math.Ceiling(DragRules.DragThreshold * driver.Space.Scale);
        driver.Cursor = new PixelPoint(down.X + step, down.Y);
        driver.Controller.PointerMoved(driver.Cursor);
        Assert.True(driver.Controller.IsDragging);
        return down;
    }

    // Walking

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void APetWalksAndStaysInsideTheWorkAreaForTenMinutes(double scale, ScreenRect area)
    {
        var driver = Driver(scale: scale, area: area, seed: 7);
        var space = driver.Space;
        var xs = new HashSet<double>();

        driver.Run(600, frame =>
        {
            var window = driver.WindowPixels();
            Assert.InRange(window.X, area.X, area.Right - window.Width);
            var snapshot = driver.Snapshot;
            var width = PetMetrics.FrameSize(driver.Controller.Pet, snapshot.Action,
                PetMetrics.PointsPerPixel(PetSize.Small, driver.Controller.Pet)).Width;
            Assert.InRange(snapshot.X, space.MinX(width), space.MaxX(width));
            if (snapshot.Height == 0)
            {
                // Feet exactly on the taskbar edge: the lowest opaque drawn row is the work area's last row.
                Assert.Equal(area.Bottom, window.Bottom - FeetInset(frame, scale));
            }
            xs.Add(Math.Round(snapshot.X));
        });

        Assert.True(xs.Count > 100, $"The pet barely moved: {xs.Count} distinct positions.");
    }

    [Fact]
    public void TheFrameIndexAdvancesByEachActionsFpsAndLoopsOrHolds()
    {
        var driver = Driver(seed: 3);
        var advanced = 0;

        driver.Run(300, frame =>
        {
            var snapshot = driver.Snapshot;
            var loaded = driver.Controller.Pet.Actions[snapshot.Action];
            var expected = snapshot.HoldsFirstFrame
                ? 0
                : ActionTiming.FrameIndex(snapshot.ElapsedInAction, loaded.Timing, loaded.Loops);
            Assert.Equal(snapshot.Action, frame.Action);
            Assert.Equal(expected, frame.FrameIndex);
            Assert.Equal(snapshot.Facing == Facing.Left, frame.FacingLeft);
            if (frame.FrameIndex > 0)
            {
                advanced++;
            }
        });

        Assert.True(advanced > 100);
    }

    [Theory]
    [InlineData(true, 2, 1, 2)]
    [InlineData(false, 2, 2, 2)]
    public void TheHeldPoseAnimatesFromTheDragStartAndLoopsOrHoldsItsLastFrame(bool loops, int at05, int at10,
                                                                             int at1375)
    {
        // Fall: 3 frames at 4 fps. 0.5 s → raw 2; 1.0 s → raw 4; 1.375 s → raw 5.
        var actions = new Dictionary<PetAction, LoadedAction>
        {
            [PetAction.Walk] = ControllerPets.Default(PetAction.Walk),
            [PetAction.Fall] = ControllerPets.Action(3, 4, loops),
        };
        var driver = Driver(ControllerPets.Pet(actions));
        driver.Now = 200;
        driver.Tick(0);
        StartDrag(driver, tickFirst: false);
        Assert.Equal(PetAction.Fall, driver.Frame.Action);
        Assert.Equal(0, driver.Frame.FrameIndex);

        Assert.Equal(at05, driver.Tick(0.5).FrameIndex);
        Assert.Equal(at10, driver.Tick(0.5).FrameIndex);
        Assert.Equal(at1375, driver.Tick(0.375).FrameIndex);
    }

    [Fact]
    public void APetWiderThanTheWorkAreaDoesNotTickItsEngineAndIsCentred()
    {
        // Small: 64 / 10 = 6.4 points per pixel, so the 20 px canvas is 128 points wide.
        var area = new ScreenRect(40, 0, 100, 800);
        var driver = Driver(area: area);
        var before = driver.Snapshot;

        driver.Run(5);

        Assert.Equal(before, driver.Snapshot);
        Assert.Equal(0, driver.Snapshot.ElapsedInAction);
        Assert.Equal(40 + 50 - 64, driver.Frame.WindowPosition.X);
    }

    [Fact]
    public void AFiveSecondStepMovesNoFurtherThanAQuarterSecond()
    {
        var paused = Driver(seed: 11);
        var reference = Driver(seed: 11);
        paused.Tick();
        reference.Tick();

        paused.Tick(5);
        reference.Tick(PetController.MaxStep);

        Assert.Equal(reference.Snapshot, paused.Snapshot);
        Assert.Equal(reference.Frame, paused.Frame);
    }

    [Fact]
    public void ResetClockMakesTheNextTickOnlyLayOut()
    {
        var driver = Driver();
        driver.Run(1);
        var before = driver.Snapshot;

        driver.Controller.ResetClock();
        driver.Tick(0.2);

        Assert.Equal(before, driver.Snapshot);
        driver.Tick();
        Assert.NotEqual(before, driver.Snapshot);
    }

    [Fact]
    public void ATimeGoingBackwardsDoesNotRunTheEngineBackwards()
    {
        var driver = Driver();
        driver.Run(1);
        var before = driver.Snapshot;

        driver.Tick(-3);

        Assert.Equal(before, driver.Snapshot);
    }

    // Screen changes and size

    [Theory]
    [MemberData(nameof(Scales))]
    public void AScreenChangeReLaysOutAndKeepsThePetInsideTheNewRange(double scale)
    {
        var wide = new ScreenSpace(Usual, 1);
        var driver = new ControllerDriver(ControllerPets.Full(), wide, startX: wide.VisibleFrame.MaxX - 70);
        driver.Tick();
        var narrow = new ScreenSpace(new ScreenRect(-900, 48, 1280, 1000), scale);

        var frame = driver.Controller.SetSpace(narrow);

        var window = ControllerDriver.WindowPixels(frame, scale);
        Assert.InRange(window.X, narrow.WorkArea.X, narrow.WorkArea.Right - window.Width);
        Assert.Equal(narrow.WorkArea.Bottom, window.Bottom - FeetInset(frame, scale));
        driver.Tick();
        driver.Tick();
        var width = PetMetrics.FrameSize(driver.Controller.Pet, driver.Snapshot.Action,
            PetMetrics.PointsPerPixel(PetSize.Small, driver.Controller.Pet)).Width;
        Assert.InRange(driver.Snapshot.X, narrow.MinX(width) - 1e-9, narrow.MaxX(width) + 1e-9);
    }

    [Fact]
    public void ASizeChangeResizesAtOnceAndTheNextTickOnlyLaysOut()
    {
        var driver = Driver();
        driver.Run(1);
        var small = driver.Frame.WindowSize;
        var before = driver.Snapshot;

        var frame = driver.Controller.SetSize(PetSize.Large);
        driver.Tick(0.2);

        // 102.4 and 204.8 DIPs, each snapped to whole pixels.
        Assert.InRange(frame.WindowSize.Height, small.Height * 2 - 1, small.Height * 2 + 1);
        Assert.Equal(before, driver.Snapshot);
    }

    // Petting

    /// <summary>p3-5 review I3(a): a cursor the platform cannot read is no cursor, not pixel (0,0): it hovers over
    /// nothing, so petting never starts, and it ends as when the cursor leaves. The pet stands on pixel (0,0) here (a
    /// work area around the origin), so reading "unknown" as (0,0) would pet it.</summary>
    [Fact]
    public void AnUnknownCursorHoversOverNothing()
    {
        var driver = Driver(area: new ScreenRect(-300, -200, 600, 205), startX: 0);
        driver.Tick();
        Stand(driver);
        var origin = new PixelPoint(0, 0);
        Assert.True(PetMetrics.Contains(driver.Controller.HitRect, driver.Space.CursorPoint(origin)),
            "The pet should stand on pixel (0,0).");
        driver.Cursor = origin;
        driver.CursorUnknown = true;
        driver.Run(1);
        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode);
        Assert.True(driver.Frame.ClickThrough);

        driver.CursorUnknown = false;
        driver.Run(15 * ControllerDriver.Step);
        Assert.Equal(BehaviorMode.Petted, driver.Snapshot.Mode);

        driver.CursorUnknown = true;
        driver.Run(19 * ControllerDriver.Step);
        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode);
    }

    [Fact]
    public void HoveringForFourTenthsOfASecondStartsPettingAndItEndsSixTenthsAfterLeaving()
    {
        var driver = Driver();
        driver.Tick();
        Stand(driver);
        var far = driver.Cursor;
        driver.Cursor = driver.OnPet();
        driver.Tick(); // The movement that ends on the pet.

        driver.Run(11 * ControllerDriver.Step);
        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode);
        driver.Run(3 * ControllerDriver.Step);
        Assert.Equal(BehaviorMode.Petted, driver.Snapshot.Mode);
        Assert.Equal(PetAction.Petted, driver.Frame.Action);

        driver.Cursor = far;
        driver.Run(16 * ControllerDriver.Step);
        Assert.Equal(BehaviorMode.Petted, driver.Snapshot.Mode);
        driver.Run(3 * ControllerDriver.Step);
        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode);
    }

    [Fact]
    public void PettingStartsOnlyOnOpaquePixelsButOnceStartedTheWholeWindowCounts()
    {
        var driver = Driver();
        driver.Tick();
        Stand(driver);
        var far = driver.Cursor;
        // The window's top-left pixel is transparent: resting there does not start petting.
        var corner = driver.Frame.WindowPosition;
        driver.Cursor = corner;
        driver.Run(1);
        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode);

        driver.Cursor = far;
        driver.Tick();
        driver.Cursor = driver.OnPet();
        driver.Run(1);
        Assert.Equal(BehaviorMode.Petted, driver.Snapshot.Mode);

        // Stroking onto a transparent part of the window keeps the petting going.
        driver.Cursor = corner;
        driver.Run(1);
        Assert.Equal(BehaviorMode.Petted, driver.Snapshot.Mode);
    }

    [Fact]
    public void ACursorAtRestThatThePetWalksUnderDoesNotPetIt()
    {
        var driver = Driver();
        driver.Tick();
        Stand(driver);
        // The same pet again, with the cursor already parked on it before the first sample: it never came to rest
        // on the pet, so it does not count.
        var fresh = new ControllerDriver(ControllerPets.Full(), driver.Space) { Cursor = driver.OnPet() };
        fresh.Tick();
        Stand(fresh);

        fresh.Run(2);

        Assert.Equal(BehaviorMode.Routine, fresh.Snapshot.Mode);
    }

    [Fact]
    public void HoverWithAButtonHeldDoesNotPet()
    {
        var driver = Driver();
        driver.Tick();
        Stand(driver);
        driver.ButtonDown = true;
        driver.Cursor = driver.OnPet();

        driver.Run(1);

        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode);
    }

    public static TheoryData<PetAction[], PetAction, bool> PettedPoses => new()
    {
        { [PetAction.Petted, PetAction.Sit, PetAction.Idle], PetAction.Petted, false },
        { [PetAction.Sit, PetAction.Idle], PetAction.Sit, false },
        { [PetAction.Idle], PetAction.Idle, false },
        { [], PetAction.Walk, true },
    };

    [Theory]
    [MemberData(nameof(PettedPoses))]
    public void PettingShowsPettedElseSitElseIdleElseTheHeldWalkFrame(PetAction[] actions, PetAction pose,
                                                                    bool holds)
    {
        var driver = Driver(ControllerPets.Pet(actions));
        driver.Tick();
        Stand(driver);
        driver.Cursor = driver.OnPet();
        driver.Tick();

        driver.Run(1);

        Assert.Equal(BehaviorMode.Petted, driver.Snapshot.Mode);
        Assert.Equal(pose, driver.Frame.Action);
        if (holds)
        {
            Assert.Equal(0, driver.Frame.FrameIndex);
        }
    }

    // Pressing, dragging, dropping

    [Fact]
    public void APressWithoutMovementFreezesThePetAndReleasingResumes()
    {
        var driver = Driver();
        driver.Run(1);
        var down = driver.OnPet();
        driver.Cursor = down;
        driver.ButtonDown = true;
        driver.Controller.PointerPressed(down);
        var snapshot = driver.Snapshot;
        var frame = driver.Frame;

        driver.Run(1);
        Assert.Equal(snapshot, driver.Snapshot);
        Assert.Equal(frame, driver.Frame);
        Assert.True(driver.Controller.IsPressed);

        driver.ButtonDown = false;
        driver.Controller.PointerReleased(down);
        Assert.False(driver.Controller.IsPressed);
        driver.Tick(0.2); // Only lays out: no time passed while pressed.
        Assert.Equal(snapshot, driver.Snapshot);
        driver.Tick();
        Assert.NotEqual(snapshot, driver.Snapshot);
        Assert.False(driver.Controller.IsDragging);
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void ADragStartsAfterThreePointsOfTravelAndTheWindowKeepsTheGrabOffset(double scale)
    {
        var driver = Driver(scale: scale, area: scale == 1 ? Usual : Offset);
        driver.Tick();
        var start = driver.Frame.WindowPosition;
        var down = driver.OnPet();
        driver.Cursor = down;
        driver.ButtonDown = true;
        driver.Tick();
        start = driver.Frame.WindowPosition;
        driver.Controller.PointerPressed(down);

        // Just under 3 points: still a press.
        var under = (int)Math.Ceiling(DragRules.DragThreshold * scale) - 1;
        driver.Controller.PointerMoved(new PixelPoint(down.X, down.Y - under));
        Assert.False(driver.Controller.IsDragging);
        Assert.Equal(start, driver.Frame.WindowPosition);

        var over = new PixelPoint(down.X, down.Y - under - 1);
        var frame = driver.Controller.PointerMoved(over);
        Assert.True(driver.Controller.IsDragging);
        Assert.Equal(PetAction.Fall, frame.Action);
        Assert.Equal(start + (over - down), frame.WindowPosition);

        foreach (var cursor in new[] { new PixelPoint(down.X + 137, down.Y - 401), new PixelPoint(down.X - 55, down.Y - 3) })
        {
            driver.Cursor = cursor;
            driver.Controller.PointerMoved(cursor);
            Assert.Equal(start + (cursor - down), driver.Frame.WindowPosition);
            // The next tick re-lays out the held pose around the same feet: no drift.
            driver.Tick();
            Assert.Equal(start + (cursor - down), driver.Frame.WindowPosition);
            Assert.False(driver.Frame.ClickThrough);
            Assert.Null(driver.Frame.WindowRegion);
        }
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void AReleaseAboveTheFloorDropsFromTheFeetHeight(double scale)
    {
        var driver = Driver(scale: scale, area: scale == 1 ? Usual : Offset);
        driver.Tick();
        var down = StartDrag(driver);
        var lifted = new PixelPoint(down.X + 40, down.Y - 300);
        driver.Cursor = lifted;
        driver.Controller.PointerMoved(lifted);
        var frame = driver.Frame;
        var window = driver.WindowPixels();

        driver.ButtonDown = false;
        driver.Controller.PointerReleased(lifted);

        var feetPx = window.Bottom - FeetInset(frame, scale);
        Assert.Equal(BehaviorMode.Falling, driver.Snapshot.Mode);
        Assert.Equal((driver.Space.WorkArea.Bottom - feetPx) / scale, driver.Snapshot.Height, 9);
        Assert.Equal((window.X + window.Width / 2.0) / scale, driver.Snapshot.X, 9);
        Assert.False(driver.Controller.IsDragging);

        driver.Run(2);
        Assert.Equal(0, driver.Snapshot.Height);
        var landed = driver.WindowPixels();
        Assert.Equal(driver.Space.WorkArea.Bottom, landed.Bottom - FeetInset(driver.Frame, scale));
    }

    [Fact]
    public void AReleaseOnTheFloorPlacesThePetWhereItWasLet()
    {
        var driver = Driver();
        driver.Tick();
        var down = StartDrag(driver);
        var along = new PixelPoint(down.X - 250, down.Y);
        driver.Cursor = along;
        driver.Controller.PointerMoved(along);
        var window = driver.WindowPixels();

        driver.ButtonDown = false;
        driver.Controller.PointerReleased(along);

        var x = (window.X + window.Width / 2.0) / driver.Space.Scale;
        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode);
        Assert.Equal(0, driver.Snapshot.Height);
        Assert.Equal(x, driver.Snapshot.X, 9);
        // Placed pets pause 3–8 s before moving on.
        driver.Run(2.9);
        Assert.Equal(x, driver.Snapshot.X, 9);
    }

    [Fact]
    public void ALostMouseUpEndsThePressWhenTheButtonIsFoundReleased()
    {
        var driver = Driver();
        driver.Run(1);
        var far = driver.Cursor;
        var down = driver.OnPet();
        driver.Cursor = down;
        driver.ButtonDown = true;
        driver.Controller.PointerPressed(down);
        driver.Run(0.5);
        var frozen = driver.Snapshot;
        Assert.True(driver.Controller.IsPressed);

        // Released over another window: no PointerReleased reaches the pet.
        driver.Cursor = far;
        driver.ButtonDown = false;
        driver.Tick();

        Assert.False(driver.Controller.IsPressed);
        driver.Run(0.5);
        Assert.NotEqual(frozen, driver.Snapshot);
        // The press is forgotten: a late move does not start a drag, a late release does not drop.
        driver.Controller.PointerMoved(new PixelPoint(down.X + 50, down.Y - 50));
        driver.Controller.PointerReleased(new PixelPoint(down.X + 50, down.Y - 50));
        Assert.False(driver.Controller.IsDragging);
        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode);
    }

    [Fact]
    public void CancelInteractionEndsADragWithoutADrop()
    {
        var driver = Driver();
        driver.Tick();
        var down = StartDrag(driver);
        var before = driver.Snapshot;
        driver.Controller.PointerMoved(new PixelPoint(down.X, down.Y - 300));

        driver.Controller.CancelInteraction();
        driver.ButtonDown = false;
        driver.Tick();

        Assert.False(driver.Controller.IsDragging);
        Assert.Equal(before.X, driver.Snapshot.X);
        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode);
        Assert.Equal(driver.Space.WorkArea.Bottom, driver.WindowPixels().Bottom - FeetInset(driver.Frame, 1));
    }

    public static TheoryData<PetAction[], PetAction> FallPoses => new()
    {
        { [PetAction.Fall, PetAction.Idle], PetAction.Fall },
        { [PetAction.Idle], PetAction.Idle },
        { [], PetAction.Walk },
    };

    [Theory]
    [MemberData(nameof(FallPoses))]
    public void TheHeldPoseIsFallElseIdleElseTheHeldWalkFrame(PetAction[] actions, PetAction pose)
    {
        var driver = Driver(ControllerPets.Pet(actions));
        driver.Tick();
        StartDrag(driver);

        driver.Run(1);

        Assert.Equal(pose, driver.Frame.Action);
        if (pose == PetAction.Walk)
        {
            Assert.Equal(0, driver.Frame.FrameIndex);
        }
    }

    // Click-through

    [Fact]
    public void ClicksPassThroughExceptOnOpaquePixelsOrWhileDragging()
    {
        var driver = Driver();
        driver.Tick();
        Stand(driver);
        Assert.True(driver.Frame.ClickThrough);

        driver.Cursor = driver.OnPet();
        Assert.False(driver.Tick().ClickThrough);

        // The window's top-left pixel is transparent (the opaque block starts 4 rows and columns in).
        driver.Cursor = driver.Frame.WindowPosition;
        Assert.True(driver.Tick().ClickThrough);

        driver.Cursor = driver.OnPet();
        driver.Tick();
        StartDrag(driver);
        driver.Cursor = new PixelPoint(5, 5);
        Assert.False(driver.Tick().ClickThrough);
    }

    [Theory]
    [MemberData(nameof(ScalesAndAreas))]
    public void TheHitAreaIsTheOpaqueBlockInWindowPixels(double scale, ScreenRect area)
    {
        var driver = Driver(scale: scale, area: area);
        driver.Tick();
        var frame = driver.Frame;
        var window = driver.WindowPixels();
        var hit = driver.HitArea();

        // The block covers columns 4..15 of 20 and rows 4..13 of 16 (2 rows below it); mirrored it is the same.
        var columns = window.Width / (double)ControllerPets.CanvasWidth;
        var rows = window.Height / (double)ControllerPets.CanvasHeight;
        Assert.InRange(hit.X, 4 * columns - 1, 4 * columns + 1);
        Assert.InRange(hit.Width, 12 * columns - 2, 12 * columns + 2);
        Assert.InRange(hit.Height, 10 * rows - 2, 10 * rows + 2);
        Assert.InRange(hit.Bottom, window.Height - FeetInset(frame, scale) - 1, window.Height - FeetInset(frame, scale) + 1);
    }

    [Fact]
    public void ThePetStartsAtTheGivenCentreOrTheWorkAreasMiddle()
    {
        var space = new ScreenSpace(Offset, 1.5);

        var given = new PetController(ControllerPets.Full(), PetSize.Small, space, -700, new SplitMix64(1));
        var middle = new PetController(ControllerPets.Full(), PetSize.Small, space, double.NaN, new SplitMix64(1));

        Assert.Equal(-700, given.Snapshot.X);
        Assert.Equal(space.VisibleFrame.MidX, middle.Snapshot.X);
        Assert.NotEqual(default, middle.Frame);
    }
}

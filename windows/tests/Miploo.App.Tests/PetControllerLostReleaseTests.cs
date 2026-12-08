using Avalonia;
using Miploo.App.Shell;
using Miploo.Core;
using ScreenRect = Avalonia.PixelRect;

namespace Miploo.App.Tests;

/// <summary>Windows departures for a lost mouse-up during a drag, and the frame's physical size.</summary>
public sealed class PetControllerLostReleaseTests
{
    private static readonly ScreenRect Usual = new(0, 0, 2560, 1392);
    private static readonly ScreenRect Offset = new(-1824, 48, 1824, 1032);

    public static TheoryData<double> Scales => [1.0, 1.25, 1.5, 2.0];

    private static int FeetInset(PetFrame frame) =>
        ScreenSpace.InsetPixels(ControllerPets.CanvasHeight - ControllerPets.Block.Y - ControllerPets.Block.Height,
            ControllerPets.CanvasHeight, frame.WindowPixelSize.Height);

    /// <summary>Presses on the pet and drags it to <paramref name="offset"/> pixels from the press point.</summary>
    private static PixelPoint DragTo(ControllerDriver driver, PixelPoint offset)
    {
        var down = driver.OnPet();
        driver.Cursor = down;
        driver.ButtonDown = true;
        driver.Tick();
        driver.Controller.PointerPressed(down);
        var target = new PixelPoint(down.X + offset.X, down.Y + offset.Y);
        driver.Cursor = target;
        driver.Controller.PointerMoved(target);
        Assert.True(driver.Controller.IsDragging);
        driver.Tick();
        return target;
    }

    /// <summary>Hiding for a full-screen app ends a drag exactly as a lost release does (the tick above), without a
    /// tick: the button may still be down.</summary>
    [Theory]
    [MemberData(nameof(Scales))]
    public void ReleaseHeldDropsADragAsALostReleaseDoes(double scale)
    {
        var space = new ScreenSpace(scale == 1 ? Usual : Offset, scale);
        var lost = new ControllerDriver(ControllerPets.Full(), space);
        var released = new ControllerDriver(ControllerPets.Full(), space);
        lost.Tick();
        released.Tick();
        DragTo(lost, new PixelPoint(30, -240));
        DragTo(released, new PixelPoint(30, -240));

        lost.ButtonDown = false;
        lost.Tick(0);
        var frame = released.Controller.ReleaseHeld();

        Assert.False(released.Controller.IsDragging);
        Assert.False(released.Controller.IsPressed);
        Assert.Equal(lost.Snapshot, released.Snapshot);
        Assert.Equal(lost.Frame, frame);
        Assert.Equal(BehaviorMode.Falling, released.Snapshot.Mode);
    }

    [Fact]
    public void ReleaseHeldEndsAPressAndDoesNothingWithoutOne()
    {
        var driver = new ControllerDriver(ControllerPets.Full(), new ScreenSpace(Usual, 1));
        driver.Tick();
        var before = driver.Snapshot;
        Assert.Equal(driver.Frame, driver.Controller.ReleaseHeld());
        Assert.Equal(before, driver.Snapshot);

        var down = driver.OnPet();
        driver.Cursor = down;
        driver.ButtonDown = true;
        driver.Controller.PointerPressed(down);
        Assert.True(driver.Controller.IsPressed);
        Assert.Null(driver.Frame.WindowRegion);

        var frame = driver.Controller.ReleaseHeld();

        Assert.False(driver.Controller.IsPressed);
        Assert.Equal(before, driver.Snapshot);
        Assert.NotNull(frame.WindowRegion);
        // The next tick only lays out, as after a release.
        driver.ButtonDown = false;
        driver.Tick(5);
        Assert.Equal(before, driver.Snapshot);
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void AButtonFoundUpMidDragDropsFromTheHeldHeightOnTheNextTick(double scale)
    {
        var driver = new ControllerDriver(ControllerPets.Full(), new ScreenSpace(scale == 1 ? Usual : Offset, scale));
        driver.Tick();
        var target = DragTo(driver, new PixelPoint(30, -240));
        var held = driver.Frame;
        var window = driver.WindowPixels();

        driver.ButtonDown = false; // Capture lost: no PointerReleased.
        driver.Tick();

        Assert.False(driver.Controller.IsDragging);
        Assert.False(driver.Controller.IsPressed);
        Assert.Equal(BehaviorMode.Falling, driver.Snapshot.Mode);
        var feetPx = window.Bottom - FeetInset(held);
        Assert.Equal((driver.Space.WorkArea.Bottom - feetPx) / scale, driver.Snapshot.Height, 9);
        Assert.Equal((window.X + window.Width / 2.0) / scale, driver.Snapshot.X, 9);

        // The queued release arrives late: nothing more happens.
        var snapshot = driver.Snapshot;
        driver.Controller.PointerReleased(target);
        Assert.Equal(snapshot, driver.Snapshot);
        driver.Run(2);
        Assert.Equal(0, driver.Snapshot.Height);
    }

    [Fact]
    public void AButtonFoundUpWhileHeldOnTheFloorPlacesThePet()
    {
        var driver = new ControllerDriver(ControllerPets.Full(), new ScreenSpace(Usual, 1));
        driver.Tick();
        DragTo(driver, new PixelPoint(-200, 0));
        var window = driver.WindowPixels();

        driver.ButtonDown = false;
        driver.Tick();

        Assert.False(driver.Controller.IsDragging);
        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode);
        Assert.Equal(0, driver.Snapshot.Height);
        Assert.Equal(window.X + window.Width / 2.0, driver.Snapshot.X, 9);
    }

    [Fact]
    public void APressAfterAStaleDragEndsItAndStartsACleanPress()
    {
        var driver = new ControllerDriver(ControllerPets.Full(), new ScreenSpace(Usual, 1));
        driver.Tick();
        DragTo(driver, new PixelPoint(10, -200));
        var window = driver.WindowPixels();

        // The mouse-up was lost and no tick has run since: the next press must not inherit the drag.
        var press = new PixelPoint(window.X + window.Width / 2, window.Bottom - 20);
        driver.Controller.PointerPressed(press);

        Assert.False(driver.Controller.IsDragging);
        Assert.True(driver.Controller.IsPressed);
        Assert.Equal(BehaviorMode.Falling, driver.Snapshot.Mode); // The stale drag dropped where it was.

        driver.Controller.PointerReleased(press);
        Assert.False(driver.Controller.IsDragging);
        Assert.False(driver.Controller.IsPressed);
        driver.ButtonDown = false;
        driver.Run(2);
        Assert.Equal(0, driver.Snapshot.Height);
        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode);
    }

    [Fact]
    public void APressWithoutATickInBetweenStillStartsADrag()
    {
        // The last tick saw no button; the press itself says a button is down until the next tick polls.
        var driver = new ControllerDriver(ControllerPets.Full(), new ScreenSpace(Usual, 1));
        driver.Tick();
        var down = driver.OnPet();

        driver.Controller.PointerPressed(down);
        driver.Controller.PointerMoved(new PixelPoint(down.X, down.Y - 10));
        driver.Controller.SetSize(PetSize.Small);

        Assert.True(driver.Controller.IsDragging);
    }

    [Fact]
    public void AReleaseOrMoveWithoutAPressIsIgnored()
    {
        var driver = new ControllerDriver(ControllerPets.Full(), new ScreenSpace(Usual, 1));
        driver.Run(1);
        var snapshot = driver.Snapshot;
        var frame = driver.Frame;
        var point = driver.OnPet();

        Assert.Equal(frame, driver.Controller.PointerMoved(new PixelPoint(point.X + 40, point.Y - 40)));
        Assert.Equal(frame, driver.Controller.PointerReleased(point));

        Assert.Equal(snapshot, driver.Snapshot);
        Assert.False(driver.Controller.IsPressed);
        Assert.False(driver.Controller.IsDragging);
    }

    [Fact]
    public void CancelInteractionWorksInEveryState()
    {
        var driver = new ControllerDriver(ControllerPets.Full(), new ScreenSpace(Usual, 1));
        driver.Tick();

        driver.Controller.CancelInteraction(); // Idle: nothing to cancel.
        Assert.False(driver.Controller.IsPressed || driver.Controller.IsDragging);

        var down = driver.OnPet();
        driver.Controller.PointerPressed(down);
        driver.Controller.CancelInteraction();
        Assert.False(driver.Controller.IsPressed);

        driver.ButtonDown = true;
        DragTo(driver, new PixelPoint(0, -100));
        driver.Controller.CancelInteraction();
        Assert.False(driver.Controller.IsDragging);
        driver.ButtonDown = false;
        driver.Tick();
        Assert.Equal(BehaviorMode.Routine, driver.Snapshot.Mode); // Cancelled, not dropped.
    }

    [Theory]
    [MemberData(nameof(Scales))]
    public void TheFramesPixelSizeIsScreenSpacesAndTheRegionLiesInsideIt(double scale)
    {
        var driver = new ControllerDriver(ControllerPets.Full(), new ScreenSpace(Offset, scale), seed: 4);

        driver.Run(20, frame =>
        {
            Assert.Equal(driver.Controller.Window.PixelSize, frame.WindowPixelSize);
            Assert.Equal(frame.WindowPixelSize.Width / scale, frame.WindowSize.Width, 9);
            var region = Assert.NotNull(frame.WindowRegion);
            Assert.True(region.X >= 0 && region.Y >= 0 && region.Right <= frame.WindowPixelSize.Width
                && region.Bottom <= frame.WindowPixelSize.Height);
        });

        // While dragged the pixel size follows the held window too.
        DragTo(driver, new PixelPoint(15, -120));
        Assert.Equal(driver.Controller.Window.PixelSize, driver.Frame.WindowPixelSize);
        driver.Controller.PointerMoved(new PixelPoint(driver.Cursor.X + 33, driver.Cursor.Y + 7));
        Assert.Equal(driver.Controller.Window.PixelSize, driver.Frame.WindowPixelSize);
    }
}

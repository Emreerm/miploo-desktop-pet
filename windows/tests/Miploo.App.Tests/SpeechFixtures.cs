using Avalonia;
using Miploo.App.Bubbles;
using Miploo.App.Shell;
using Miploo.Core;
using ScreenRect = Avalonia.PixelRect;

namespace Miploo.App.Tests;

/// <summary>A random source that always draws the lowest value: every probability roll passes, the first fresh line
/// is picked and the next ambient line is due <see cref="SpeechRules.AmbientRange"/>'s lower bound after the last.</summary>
internal sealed class LowestRandom : IRandomSource
{
    public ulong NextUInt64() => 0;

    public double NextDouble(double min, double max) => min;

    public double NextDoubleBelow(double total) => 0;

    public bool NextBool() => false;

    public int NextIndex(int count) => 0;
}

/// <summary>A random source whose every roll fails a probability below one (fellAsleep, woke).</summary>
internal sealed class HighestRandom : IRandomSource
{
    public ulong NextUInt64() => ulong.MaxValue;

    public double NextDouble(double min, double max) => max;

    public double NextDoubleBelow(double total) => Math.BitDecrement(total);

    public bool NextBool() => true;

    public int NextIndex(int count) => count - 1;
}

/// <summary>One pet with its controller and speech on scripted time, cursor and buttons.</summary>
internal sealed class SpeechDriver
{
    /// <summary>The usual layout: monitor at 0,0, taskbar at the bottom.</summary>
    public static readonly ScreenRect Usual = new(0, 0, 2560, 1392);

    public SpeechDriver(BubbleResources bubbles, SpeechFloor? floor = null, string id = "pet-1", double scale = 1,
                        ScreenRect? area = null, IRandomSource? rules = null, LoadedPet? pet = null,
                        double? startX = null, ulong seed = 1, PetSize size = PetSize.Medium)
    {
        var shown = pet ?? ControllerPets.Full();
        shown = new LoadedPet(id, shown.Actions, shown.WalkContentHeight);
        Driver = new ControllerDriver(shown, new ScreenSpace(area ?? Usual, scale), startX, seed, size);
        Floor = floor ?? new SpeechFloor();
        Rules = new SpeechRules(Driver.Now, rules ?? new LowestRandom());
        Speech = new PetSpeech(Driver.Controller, Floor, Rules, bubbles);
        Context = new SpeechContext(IsShown: true, BubblesOn: true, UserAway: false, Hour: 15, Language: "en");
    }

    public ControllerDriver Driver { get; }

    public PetController Controller => Driver.Controller;

    public SpeechFloor Floor { get; }

    public SpeechRules Rules { get; }

    public PetSpeech Speech { get; }

    public SpeechContext Context { get; set; }

    public double Now => Driver.Now;

    /// <summary>One controller tick, then the speech tick at the same time.</summary>
    public BubbleFrame? Tick(double dt = ControllerDriver.Step)
    {
        Driver.Tick(dt);
        return Speech.Tick(Driver.Now, Context);
    }

    /// <summary>Ticks for <paramref name="seconds"/>; returns every session that started on the way.</summary>
    public List<SpeechSession> Run(double seconds, Action<BubbleFrame?>? each = null)
    {
        var started = new List<SpeechSession>();
        SpeechSession? last = Speech.Session;
        var ticks = (int)Math.Round(seconds / ControllerDriver.Step);
        for (var index = 0; index < ticks; index++)
        {
            var frame = Tick();
            if (Speech.Session is { } session && session != last)
            {
                started.Add(session);
            }
            last = Speech.Session;
            each?.Invoke(frame);
        }
        return started;
    }

    /// <summary>Puts the pet into a 3–8 s pause where it stands (idle in routine mode).</summary>
    public void Stand()
    {
        Driver.Tick();
        Controller.Engine.Place(Controller.Snapshot.X);
        Controller.ResetClock();
        Tick();
    }

    /// <summary>Rests the cursor on the standing pet until it is petted.</summary>
    public void Pet()
    {
        Driver.Cursor = Driver.OnPet();
        for (var index = 0; index < 60 && Controller.Snapshot.Mode != BehaviorMode.Petted; index++)
        {
            Tick();
        }
        Assert.Equal(BehaviorMode.Petted, Controller.Snapshot.Mode);
    }

    /// <summary>Takes the cursor far away from the pet.</summary>
    public void Leave() => Driver.Cursor = new PixelPoint(Driver.Space.WorkArea.X + 2, Driver.Space.WorkArea.Y + 2);

    /// <summary>Presses on the pet and drags it past the threshold, then ticks once.</summary>
    public BubbleFrame? StartDrag()
    {
        var down = Driver.OnPet();
        Driver.Cursor = down;
        Driver.ButtonDown = true;
        Driver.Tick();
        Controller.PointerPressed(down);
        var step = (int)Math.Ceiling(DragRules.DragThreshold * Driver.Space.Scale);
        Driver.Cursor = new PixelPoint(down.X + step, down.Y);
        Controller.PointerMoved(Driver.Cursor);
        Assert.True(Controller.IsDragging);
        return Speech.Tick(Driver.Now, Context);
    }
}

/// <summary>The bundled raster, loaded once per test class instance (it is not thread-safe).</summary>
internal static class SpeechBubbles
{
    public static BubbleResources Bundled() => new(BubbleRaster.LoadBundled);
}

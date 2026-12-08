using Avalonia;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;
using Miploo.Core.Tests;
using ScreenRect = Avalonia.PixelRect;
using SpriteRect = Miploo.Core.PixelRect;

namespace Miploo.App.Tests;

/// <summary>Pets built in memory for the controller tests: every action a 20 x 16 canvas with one opaque block at
/// (4, 4) sized 12 x 10, so all poses share one hit area and stand 2 transparent rows above the canvas bottom.</summary>
internal static class ControllerPets
{
    public const int CanvasWidth = 20;
    public const int CanvasHeight = 16;
    public static readonly SpriteRect Block = new(4, 4, 12, 10);

    /// <summary>Frame counts and fps per action (fps differ, so a wrong timing shows).</summary>
    private static readonly Dictionary<PetAction, (int Frames, double Fps)> Timings = new()
    {
        [PetAction.Walk] = (4, 8),
        [PetAction.Idle] = (2, 4),
        [PetAction.Sit] = (2, 3),
        [PetAction.Run] = (4, 12),
        [PetAction.Stretch] = (3, 6),
        [PetAction.Sleep] = (2, 2),
        [PetAction.Fall] = (3, 4),
        [PetAction.Petted] = (2, 6),
    };

    public static LoadedAction Action(int frames, double fps, bool loops = true, double scale = 1.0,
                                      int width = CanvasWidth, int height = CanvasHeight)
    {
        var block = new SpriteRect(Block.X * width / CanvasWidth, Block.Y, Block.Width * width / CanvasWidth,
            Block.Height);
        var images = Enumerable.Range(0, frames).Select(_ => TestFrames.Canvas(width, height, block)).ToArray();
        return new LoadedAction(images, new ActionTiming(frames, fps), loops, scale);
    }

    /// <summary>A pet with walk and <paramref name="others"/>, each action looping as <see cref="PetAction"/> says.</summary>
    public static LoadedPet Pet(params PetAction[] others) =>
        Pet(others.Append(PetAction.Walk).Distinct().ToDictionary(action => action, Default));

    /// <summary>A pet with every action.</summary>
    public static LoadedPet Full() => Pet(PetAction.AllCases.ToArray());

    public static LoadedPet Pet(IReadOnlyDictionary<PetAction, LoadedAction> actions) =>
        new("pet-1", actions, walkContentHeight: Block.Height);

    public static LoadedAction Default(PetAction action) =>
        Action(Timings[action].Frames, Timings[action].Fps, action.Loops);
}

/// <summary>Scripted time, cursor and buttons around one <see cref="PetController"/>.</summary>
internal sealed class ControllerDriver
{
    public const double Step = 1.0 / 30.0;

    public ControllerDriver(LoadedPet pet, ScreenSpace space, double? startX = null, ulong seed = 1,
                            PetSize size = PetSize.Small)
    {
        Space = space;
        Controller = new PetController(pet, size, space, startX ?? space.VisibleFrame.MidX, new SplitMix64(seed));
        // Far from the pet, which stands on the floor: the work area's top-left corner.
        Cursor = new PixelPoint(space.WorkArea.X + 2, space.WorkArea.Y + 2);
    }

    public PetController Controller { get; }

    public ScreenSpace Space { get; }

    public double Now { get; set; } = 100;

    public PixelPoint Cursor { get; set; }

    public bool ButtonDown { get; set; }

    /// <summary>The platform cannot tell where the cursor is (Windows: <c>GetCursorPos</c> fails on the secure
    /// desktop): ticks pass no cursor.</summary>
    public bool CursorUnknown { get; set; }

    public PetFrame Frame => Controller.Frame;

    public BehaviorSnapshot Snapshot => Controller.Snapshot;

    public PetFrame Tick(double dt = Step)
    {
        Now += dt;
        return Controller.Tick(Now, CursorUnknown ? null : Cursor, ButtonDown);
    }

    /// <summary>Ticks for <paramref name="seconds"/> of simulated time.</summary>
    public void Run(double seconds, Action<PetFrame>? each = null)
    {
        var ticks = (int)Math.Round(seconds / Step);
        for (var index = 0; index < ticks; index++)
        {
            var frame = Tick();
            each?.Invoke(frame);
        }
    }

    /// <summary>The middle pixel of the current frame's hit area, in screen pixels.</summary>
    public PixelPoint OnPet()
    {
        var area = HitArea();
        Assert.True(area.Width > 0 && area.Height > 0, "The frame has no opaque pixel.");
        return new PixelPoint(Frame.WindowPosition.X + area.X + area.Width / 2,
            Frame.WindowPosition.Y + area.Y + area.Height / 2);
    }

    /// <summary>The opaque hit rect in window-relative physical pixels.</summary>
    public ScreenRect HitArea() => Space.ToWindowPixels(Controller.HitRect, Controller.Window);

    /// <summary>The window in physical pixels.</summary>
    public ScreenRect WindowPixels() => WindowPixels(Frame, Space.Scale);

    public static ScreenRect WindowPixels(PetFrame frame, double scale) =>
        new(frame.WindowPosition.X, frame.WindowPosition.Y,
            (int)Math.Round(frame.WindowSize.Width * scale), (int)Math.Round(frame.WindowSize.Height * scale));
}

internal sealed class ManualClock : IMonotonicClock
{
    public double Seconds { get; set; }
}

internal sealed class ManualTickSource : ITickSource
{
    private Action? _fire;

    public bool IsRunning => _fire is not null;

    public TimeSpan? Interval { get; private set; }

    public int Starts { get; private set; }

    public int Stops { get; private set; }

    public void Start(TimeSpan interval, Action fire)
    {
        Assert.Null(_fire);
        Interval = interval;
        _fire = fire;
        Starts++;
    }

    public void Stop()
    {
        Assert.NotNull(_fire);
        _fire = null;
        Stops++;
    }

    public void Fire() => (_fire ?? throw new InvalidOperationException("The timer is not running."))();
}

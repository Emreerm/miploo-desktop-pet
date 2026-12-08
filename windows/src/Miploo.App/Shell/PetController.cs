using Miploo.Core;
using ScreenPixelPoint = Avalonia.PixelPoint;

namespace Miploo.App.Shell;

/// <summary>One shown pet without its window (Swift <c>PetController</c> and <c>PetController+Reactions</c>, plus the
/// press and drag tracking of <c>PetView</c>): drives <see cref="BehaviorEngine"/>, lays the window out above the
/// floor, and handles petting, pressing, dragging and dropping. Every tick yields a <see cref="PetFrame"/> that the
/// view applies as it is.</summary>
/// <remarks>
/// <para>Pure logic: time, cursor and button state come in as arguments (the cursor in physical screen pixels, time
/// as monotonic seconds), geometry goes through <see cref="ScreenSpace"/> and <see cref="PetMetrics"/>, rules come
/// from the core. Loading, hiding, speech, encounters, presence and the tour are the caller's; <see cref="Engine"/>
/// and <see cref="Snapshot"/> are the seams for them.</para>
/// <para>Not thread-safe: use it on the UI thread only, like the Swift <c>@MainActor</c> class.</para>
/// </remarks>
public sealed class PetController
{
    /// <summary>Longest step fed to the engine (Swift <c>PetController.maxStep</c>), so a stalled UI thread (sleep,
    /// debugger) does not teleport the pet.</summary>
    public const double MaxStep = 0.25;

    private readonly IReadOnlySet<PetAction> _available;
    private readonly HoverRules _hover = new();
    private double? _lastTickTime;
    /// <summary>The latest time passed to <see cref="Tick"/>: the controller's clock for the dragged pose.</summary>
    private double _now;
    private PetSize _size;
    private ScreenSpace _space;
    /// <summary>The cursor as of the last tick (physical pixels); null before the first.</summary>
    private ScreenPixelPoint? _cursor;
    private bool _anyButtonDown;
    /// <summary>When the current drag began, for animating the held pose (Swift <c>dragStartTime</c>).</summary>
    private double _dragStartTime;
    /// <summary>Cursor at mouse-down in core points (Swift <c>PetView.downPoint</c>).</summary>
    private PointD? _downPoint;
    /// <summary>Mouse-down point relative to the window's bottom centre once the drag began (Swift
    /// <c>PetView.grabOffset</c>).</summary>
    private PointD? _grabOffset;
    private WindowPlacement _window;
    /// <summary>Opaque area of the drawn frame in core points (Swift <c>hitRect</c>).</summary>
    private RectD _hitRect;
    private (PetAction Action, LoadedAction? Loaded, int Index, Facing Facing) _shown;
    /// <summary>The window frame the shown frame was presented in (Swift <c>shownPose.frame</c>), core points.</summary>
    private RectD _poseFrame;

    /// <param name="pet">The loaded pet; it must have walk (<see cref="PetLoader"/> guarantees it).</param>
    /// <param name="size">The Pet Size setting.</param>
    /// <param name="space">The primary monitor's work area and scale.</param>
    /// <param name="startX">The pet's starting centre in core x (a <see cref="SpawnLayout"/> position, or where it
    /// was last); the work area's middle when not finite (Swift <c>startX ?? visible.midX</c>).</param>
    /// <param name="rng">The engine's random source.</param>
    /// <exception cref="ArgumentException"><paramref name="pet"/> has no walk action.</exception>
    public PetController(LoadedPet pet, PetSize size, ScreenSpace space, double startX, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(pet);
        ArgumentNullException.ThrowIfNull(space);
        ArgumentNullException.ThrowIfNull(rng);
        _ = size.WalkHeightPoints; // Rejects an unknown size now rather than on the first tick.
        Pet = pet;
        _size = size;
        _space = space;
        _available = new HashSet<PetAction>(pet.Actions.Keys);
        var x = double.IsFinite(startX) ? startX : space.VisibleFrame.MidX;
        Engine = new BehaviorEngine(pet.Timings, x, rng);
        Update(0);
    }

    public LoadedPet Pet { get; }

    /// <summary>The pet's behaviour, for the later seams (speech, encounters, presence, tour). After changing it
    /// from outside, call <see cref="ResetClock"/> so the next tick only lays out (Swift sets
    /// <c>lastTickTime = nil</c> after <c>startDemoMeet</c> and <c>--demo-drop</c>).</summary>
    public BehaviorEngine Engine { get; }

    /// <summary>What the pet is doing now (<c>X</c> is its centre, <c>Height</c> its feet above the floor).</summary>
    public BehaviorSnapshot Snapshot => Engine.Snapshot;

    /// <summary>What the view shows now; updated by every tick and pointer event.</summary>
    public PetFrame Frame { get; private set; }

    /// <summary>The window as last laid out, in pixels, DIPs and core points (for the speech bubble later).</summary>
    public WindowPlacement Window => _window;

    /// <summary>The drawn frame's opaque area in core points.</summary>
    public RectD HitRect => _hitRect;

    /// <summary>The opaque area of every frame of the shown action (shown facing) in the window it was last presented
    /// in, core points: where the speech bubble goes, so it does not bob with each frame (Swift <c>poseRect</c>,
    /// PetController+Speech.swift:271-276). Empty frames are left out; <see cref="HitRect"/> when none is opaque or
    /// nothing is shown yet.</summary>
    public RectD PoseRect
    {
        get
        {
            if (_shown.Loaded is not { } loaded)
            {
                return _hitRect;
            }
            var count = (_shown.Facing == Facing.Left ? loaded.Flipped : loaded.Frames).Count;
            RectD? union = null;
            for (var index = 0; index < count; index++)
            {
                var rect = PetMetrics.HitRect(loaded, index, _shown.Facing, _poseFrame);
                if (!(rect.Width > 0) || !(rect.Height > 0))
                {
                    continue;
                }
                if (union is not { } current)
                {
                    union = rect;
                    continue;
                }
                var minX = Math.Min(current.MinX, rect.MinX);
                var minY = Math.Min(current.MinY, rect.MinY);
                union = new RectD(minX, minY, Math.Max(current.MaxX, rect.MaxX) - minX,
                    Math.Max(current.MaxY, rect.MaxY) - minY);
            }
            return union ?? _hitRect;
        }
    }

    public PetSize Size => _size;

    public ScreenSpace Space => _space;

    /// <summary>A button went down on the pet and the press has not ended or become a drag: the pet is frozen.</summary>
    public bool IsPressed { get; private set; }

    /// <summary>The pet is held by the cursor.</summary>
    public bool IsDragging { get; private set; }

    /// <summary>The local hour as last given by <see cref="SetPresence"/> (Swift <c>hour</c>, 12 until then).</summary>
    public int Hour { get; private set; } = 12;

    /// <summary>The user is away, as last given by <see cref="SetPresence"/>.</summary>
    public bool IsUserAway { get; private set; }

    /// <summary>Swift <c>setPresence(hour:isUserAway:)</c> (PetController.swift:153-162): a change of day part or of
    /// presence reaches the engine; the same values again change nothing.</summary>
    public void SetPresence(int hour, bool isUserAway)
    {
        if (DayPart.FromHour(hour) != DayPart.FromHour(Hour))
        {
            Engine.SetDayPart(DayPart.FromHour(hour));
        }
        if (isUserAway != IsUserAway)
        {
            Engine.SetUserAway(isUserAway);
        }
        Hour = hour;
        IsUserAway = isUserAway;
    }

    /// <summary>Swift <c>settings.petSize.walkHeightPoints / pet.walkContentHeight</c>.</summary>
    private double PointsPerPixel => PetMetrics.PointsPerPixel(_size, Pet);

    // MARK: - Ticking

    /// <summary>One tick (Swift <c>step</c>): advances the engine by the time since the last tick, clamped to
    /// [0, <see cref="MaxStep"/>], and lays out. The first tick, and the first after <see cref="ResetClock"/>, a
    /// press, a drop or a size change, only lays out.</summary>
    /// <param name="now">Monotonic seconds (<see cref="PetTick.Now"/>).</param>
    /// <param name="cursorPx">The cursor in physical screen pixels (<c>IPointer.Position</c>); null when the platform
    /// cannot tell.</param>
    /// <param name="anyButtonDown">A mouse button is down (<c>IPointer.AnyButtonDown</c>); polled so a mouse-up
    /// lost to another window still ends a press.</param>
    public PetFrame Tick(double now, ScreenPixelPoint? cursorPx, bool anyButtonDown)
    {
        // An unknown cursor is no cursor: it hovers over nothing (no petting) and the window lets clicks through.
        _cursor = cursorPx;
        _anyButtonDown = anyButtonDown;
        if (!double.IsFinite(now))
        {
            Update(0);
            return Frame;
        }
        var dt = _lastTickTime is { } last ? Math.Min(Math.Max(now - last, 0), MaxStep) : 0;
        _now = now;
        Update(double.IsFinite(dt) ? dt : 0);
        // Swift `defer { lastTickTime = now }`: set after the update, even when the update reset it.
        _lastTickTime = now;
        return Frame;
    }

    /// <summary><c>--demo-meet</c> (Swift <c>startDemoMeet</c>, PetController+Reactions.swift:123-131): the pet stands
    /// facing <paramref name="facing"/>, pauses 1–2 s, and its first move heads that way. An encounter hold begun and
    /// ended at once is the engine's own way to set where a pet goes next. Does nothing when the engine cannot
    /// encounter now.</summary>
    public PetFrame StartDemoMeet(Facing facing)
    {
        if (!Engine.BeginEncounter(facing, maxHold: 0))
        {
            return Frame;
        }
        Engine.EndEncounter(facing);
        _lastTickTime = null;
        Update(0);
        return Frame;
    }

    /// <summary>The next tick only lays out (Swift <c>lastTickTime = nil</c>), for a pause the controller cannot
    /// see: the shared ticker restarted or was reset (<see cref="PetTick.IsFirst"/>), the pet was shown again.</summary>
    public void ResetClock() => _lastTickTime = null;

    /// <summary>The work area or its scale changed (resolution, display scale, taskbar moved): re-lays out at once
    /// (Swift <c>didChangeScreenParametersNotification</c> → <c>update(dt: 0)</c>). The window is kept inside the new
    /// work area now and the engine's x on its next tick.</summary>
    public PetFrame SetSpace(ScreenSpace space)
    {
        ArgumentNullException.ThrowIfNull(space);
        _space = space;
        Update(0);
        return Frame;
    }

    /// <summary>The Pet Size setting changed (Swift <c>settingsChanged</c>: <c>lastTickTime = nil; update(dt:
    /// 0)</c>).</summary>
    public PetFrame SetSize(PetSize size)
    {
        _ = size.WalkHeightPoints;
        _size = size;
        _lastTickTime = null;
        Update(0);
        return Frame;
    }

    /// <summary>Ends a press or drag the user did not finish (pet hidden or reloaded, pointer capture lost): a drag
    /// ends without a drop and the pet resumes from the engine's own position (Swift <c>cancelInteraction</c>). The
    /// next tick only lays out.</summary>
    public void CancelInteraction()
    {
        if (!IsPressed && !IsDragging)
        {
            return;
        }
        CancelPress();
        IsPressed = false;
        IsDragging = false;
        _lastTickTime = null;
        Frame = MakeFrame();
    }

    /// <summary>Ends a press or drag as if the button went up where the pet is (Windows: the pet hides for a
    /// full-screen app, so no release can reach its window): a drag drops the pet from where it is held, exactly as a
    /// mouse-up lost to another window does on the next tick (<see cref="Update"/>), and a press resumes. The button
    /// counts as up until the next tick polls it. Does nothing without a press or drag.</summary>
    public PetFrame ReleaseHeld()
    {
        _anyButtonDown = false;
        if (IsDragging)
        {
            CancelPress();
            DragEnded();
        }
        else if (IsPressed)
        {
            CancelPress();
            EndPress();
            Frame = MakeFrame();
        }
        return Frame;
    }


    /// <summary>Swift <c>update(dt:)</c>: advances the engine by <paramref name="dt"/> (0 only re-lays out) and
    /// places the window <c>snapshot.Height</c> above the floor. While dragging the engine is paused and the window
    /// follows the cursor instead.</summary>
    private void Update(double dt)
    {
        if (IsDragging)
        {
            if (!_anyButtonDown)
            {
                // Windows departure from the Mac (which returns here before polling, PetController.swift:196): on
                // Windows the mouse-up of a drag can be lost (pointer capture taken by Alt-Tab, a UAC prompt, another
                // app). The button found up ends the drag exactly like a release: drop from where the pet is held,
                // or place it when held on the floor. A late PointerReleased is then a no-op.
                CancelPress();
                DragEnded();
                return;
            }
            LayoutDragged();
            return;
        }
        if (IsPressed && !_anyButtonDown)
        {
            // The mouse-up never reached the window (for example it was eaten by another window); resume.
            CancelPress();
            EndPress();
        }
        // Frozen while the button is held: no engine time passes and the shown frame stays.
        if (IsPressed)
        {
            return;
        }
        var pointsPerPixel = PointsPerPixel;
        Engine.SetHovered(IsHovered(Engine.Snapshot.Mode));
        // The engine tracks the pet's horizontal centre, so frames of different widths stay anchored.
        var width = PetMetrics.FrameSize(Pet, Engine.Snapshot.Action, pointsPerPixel).Width;
        if (_space.FitsWidth(width))
        {
            Engine.Tick(dt, _space.MinX(width), _space.MaxX(width));
        }

        var snapshot = Engine.Snapshot;
        if (!Pet.Actions.TryGetValue(snapshot.Action, out var loaded))
        {
            return;
        }
        var placement = _space.ToWindow(snapshot.X, snapshot.Height, PetMetrics.FrameSize(loaded, pointsPerPixel),
            loaded.BottomInset, loaded.PixelHeight);
        var index = snapshot.HoldsFirstFrame
            ? 0
            : ActionTiming.FrameIndex(snapshot.ElapsedInAction, loaded.Timing, loaded.Loops);
        Present(snapshot.Action, loaded, index, snapshot.Facing, placement);
    }

    /// <summary>Swift <c>present</c>: shows frame <paramref name="index"/> in <paramref name="placement"/> and updates
    /// the hit rect and click-through. An index the action does not have changes nothing.</summary>
    private void Present(PetAction action, LoadedAction loaded, int index, Facing facing, WindowPlacement placement)
    {
        var frames = facing == Facing.Left ? loaded.Flipped : loaded.Frames;
        if (index < 0 || index >= frames.Count)
        {
            return;
        }
        _window = placement;
        _poseFrame = placement.Frame;
        _hitRect = PetMetrics.HitRect(loaded, index, facing, placement.Frame);
        _shown = (action, loaded, index, facing);
        Frame = MakeFrame();
    }

    /// <summary>The frame as shown, with Swift <c>updateClickThrough</c>: <c>ignores = !isDragging &amp;&amp;
    /// !hitRect.contains(mouseLocation)</c>.</summary>
    private PetFrame MakeFrame()
    {
        var onHit = _cursor is { } cursor && PetMetrics.Contains(_hitRect, _space.CursorPoint(cursor));
        return new PetFrame(_shown.Action, _shown.Index, _shown.Facing == Facing.Left, _window.Position, _window.Size,
            ClickThrough: !IsDragging && !onHit,
            WindowRegion: DrawnRegion(),
            WindowPixelSize: _window.PixelSize);
    }

    /// <summary>The window region that shows everything the frame draws; null (the whole window) while pressed or
    /// dragged, as the window must take every click then, and for a frame that draws nothing.</summary>
    private Avalonia.PixelRect? DrawnRegion()
    {
        if (IsPressed || IsDragging || _shown.Loaded is not { } loaded)
        {
            return null;
        }
        var left = _shown.Facing == Facing.Left;
        var bounds = left ? loaded.FlippedDrawnBounds : loaded.DrawnBounds;
        if (_shown.Index < 0 || _shown.Index >= bounds.Count || bounds[_shown.Index] is not { } drawn)
        {
            return null;
        }
        var image = loaded.Frames[_shown.Index];
        return ScreenSpace.DrawnRegion(drawn, image.Width, image.Height, _window.PixelSize.Width,
            _window.PixelSize.Height);
    }

    // MARK: - Petting

    /// <summary>Swift <c>isHovered(mode:)</c>: the user brought the cursor to rest on the pet with no button held
    /// (<see cref="HoverRules"/>). Petting starts only over visible pixels; once petted the whole window counts, so a
    /// sprite with gaps under the cursor cannot make petting flicker.</summary>
    private bool IsHovered(BehaviorMode mode)
    {
        if (_cursor is not { } pixel)
        {
            return false;
        }
        var cursor = _space.CursorPoint(pixel);
        var area = mode == BehaviorMode.Petted ? _window.Frame : _hitRect;
        var onPet = !IsDragging && !_anyButtonDown && PetMetrics.Contains(area, cursor);
        return _hover.Update(cursor.X, cursor.Y, onPet, isPetted: mode == BehaviorMode.Petted);
    }

    // MARK: - Pressing and dragging

    /// <summary>A button went down on the pet (Swift <c>PetView.mouseDown</c> → <c>pressBegan</c>): the pet freezes
    /// where it is until the press ends or becomes a drag. The window forwards only presses that reach it, which
    /// click-through limits to the pet's visible pixels.</summary>
    /// <remarks>Windows departure from the Mac: a drag left over from a lost mouse-up (one no tick has ended yet) is
    /// ended first, as a release where the pet is, so the new press starts clean. The press also counts as a button
    /// being down until the next tick polls, so a layout before that tick cannot take the press for a lost
    /// mouse-up.</remarks>
    public PetFrame PointerPressed(ScreenPixelPoint cursorPx)
    {
        if (IsDragging)
        {
            CancelPress();
            DragEnded();
        }
        _anyButtonDown = true;
        _downPoint = _space.FromPixels(cursorPx);
        _grabOffset = null;
        IsPressed = true;
        Frame = MakeFrame(); // The whole window takes input while pressed.
        return Frame;
    }

    /// <summary>The cursor moved while the window has the pointer (Swift <c>PetView.mouseDragged</c>): a drag begins
    /// once it travelled <see cref="DragRules.DragThreshold"/> points from the press, then the window follows the
    /// cursor keeping the grab point.</summary>
    public PetFrame PointerMoved(ScreenPixelPoint cursorPx)
    {
        if (_downPoint is not { } down)
        {
            return Frame;
        }
        var mouse = _space.FromPixels(cursorPx);
        if (_grabOffset is null)
        {
            if (!DragRules.PassesThreshold(mouse.X - down.X, mouse.Y - down.Y))
            {
                return Frame;
            }
            // Swaps to the held pose here, so the grab point is measured on the frame the user drags.
            DragBegan();
            _grabOffset = new PointD(down.X - _window.Frame.MidX, down.Y - _window.Frame.MinY);
        }
        if (_grabOffset is not { } grab)
        {
            return Frame;
        }
        _window = _space.MoveTo(_window, new PointD(mouse.X - grab.X, mouse.Y - grab.Y));
        // Swift moves only the window here; the hit rect follows on the next tick's present.
        Frame = Frame with
        {
            WindowPosition = _window.Position,
            WindowSize = _window.Size,
            WindowPixelSize = _window.PixelSize,
        };
        return Frame;
    }

    /// <summary>The button went up (Swift <c>PetView.mouseUp</c>): a drag drops the pet, a plain press resumes.</summary>
    public PetFrame PointerReleased(ScreenPixelPoint cursorPx)
    {
        var wasPressed = _downPoint is not null;
        var wasDragging = _grabOffset is not null;
        CancelPress();
        if (wasDragging)
        {
            DragEnded();
        }
        else if (wasPressed)
        {
            EndPress();
            Frame = MakeFrame();
        }
        return Frame;
    }

    /// <summary>Swift <c>PetView.cancelPress</c>: forgets the press or drag without calling back.</summary>
    private void CancelPress()
    {
        _downPoint = null;
        _grabOffset = null;
    }

    /// <summary>Swift <c>endPress</c>: mouse-up without a drag, carry on as if no time had passed.</summary>
    private void EndPress()
    {
        if (!IsPressed)
        {
            return;
        }
        IsPressed = false;
        _lastTickTime = null;
    }

    /// <summary>Swift <c>dragBegan</c>: switches to the held pose at once.</summary>
    private void DragBegan()
    {
        IsPressed = false;
        IsDragging = true;
        _dragStartTime = _now;
        Update(0);
    }

    /// <summary>Swift <c>dragEnded</c>: drops the pet from where it was released; the engine makes it fall to the
    /// floor, or places it when released on the floor.</summary>
    private void DragEnded()
    {
        IsDragging = false;
        var feet = _space.FeetOf(_window);
        if (double.IsFinite(feet.X))
        {
            Engine.Drop(feet.X, DragRules.DropHeight(feet.Y, _space.FloorY));
        }
        _lastTickTime = null;
        Update(0);
    }

    /// <summary>Swift <c>layoutDragged</c>: animates the falling pose (fall, else idle, else the held walk frame)
    /// where the cursor holds the pet. The feet and horizontal centre stay put when the pose has another frame size,
    /// so it does not jump under the cursor.</summary>
    private void LayoutDragged()
    {
        var pose = BehaviorMode.Falling.ReactionAction(_available);
        if (!Pet.Actions.TryGetValue(pose.Action, out var loaded))
        {
            return;
        }
        var size = PetMetrics.FrameSize(loaded, PointsPerPixel);
        var placement = _space.PlaceFeet(_space.FeetOf(_window), size, loaded.BottomInset, loaded.PixelHeight);
        var elapsed = _now - _dragStartTime;
        var index = pose.HoldsFirstFrame
            ? 0
            : ActionTiming.FrameIndex(elapsed, loaded.Timing, loaded.Loops);
        Present(pose.Action, loaded, index, Engine.Snapshot.Facing, placement);
    }
}

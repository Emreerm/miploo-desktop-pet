namespace Miploo.Core;

/// <summary>Pure state machine playing routines of actions, moving the pet and reacting to drops and petting.
/// No timers, no UI. Positions are 1-D: <see cref="BehaviorSnapshot.X"/> is the pet's centre and heights are
/// above the floor (y up), in points (DIPs on Windows).
/// A class (Swift: a generic mutating struct); the random source is part of its state, so draws happen in the
/// Swift order and count.
/// <para>Not thread-safe: mutable state and no locking (the Swift value type was never shared). Create, step and
/// read it on one thread, the UI thread in the app; its random source is drawn from on that thread too.</para></summary>
public sealed partial class BehaviorEngine
{
    /// <summary>Seconds of ticked time after a nap ends before another nap can begin (outside the night).</summary>
    public static double NapCooldown => Routine.NapCooldown(DayPart.Day);

    /// <summary>Downward acceleration while falling, in points per second squared.</summary>
    public static double Gravity => 2000;

    /// <summary>Seconds of continuous hover before petting starts.</summary>
    public static double HoverDwell => 0.4;

    /// <summary>Seconds petting lasts after the hover ends.</summary>
    public static double HoverLinger => 0.6;

    private static double WalkSpeed => 40;

    private static double RunSpeed => 110;

    /// <summary>Length of the pause after the user places the pet.</summary>
    private static ClosedRange PlacePause => new(3, 8);

    /// <summary>Length of the pause after landing or after petting ends.</summary>
    internal static ClosedRange ReactionPause => new(1, 2);

    /// <summary>Closer than this to the edge it would head for, a pet starting to move turns away from it.</summary>
    internal static double EdgeMargin => 160;

    /// <summary>Chance that a pet with room on both sides turns around when it starts to move.</summary>
    private static double TurnChance => 0.2;

    /// <summary>Closer than this to the edge ahead, a moving pet has arrived (it brakes to it, so it never
    /// crawls).</summary>
    internal static double EdgeTolerance => 0.05;

    private BehaviorSnapshot _snapshot;
    private readonly Dictionary<PetAction, ActionTiming> _actions;
    private readonly HashSet<PetAction> _available;
    private readonly IRandomSource _rng;

    /// <summary>Speed envelope of the playing step.</summary>
    private SpeedRamp _ramp = new(0);

    private bool _isHovered;
    private double _hoverTime;
    private double _unhoveredTime;

    /// <summary>Downward speed while falling, in points per second.</summary>
    private double _fallSpeed;

    /// <summary>False until the first moving step has picked a random facing.</summary>
    private bool _hasChosenFacing;

    /// <summary>Throws <see cref="ArgumentException"/> when <paramref name="actions"/> has no walk (Swift
    /// precondition).</summary>
    public BehaviorEngine(IReadOnlyDictionary<PetAction, ActionTiming> actions, double startX, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(rng);
        if (!actions.ContainsKey(PetAction.Walk))
        {
            throw new ArgumentException("BehaviorEngine requires a walk action", nameof(actions));
        }
        _actions = new Dictionary<PetAction, ActionTiming>(actions);
        _available = [.. _actions.Keys];
        _rng = rng;
        _snapshot = new BehaviorSnapshot(PetAction.Walk, Facing.Right, startX, 0);
        Begin(Routine.Stroll);
    }

    /// <summary>Copy constructor for <see cref="Clone"/>.</summary>
    private BehaviorEngine(BehaviorEngine other, IRandomSource rng)
    {
        _snapshot = other._snapshot;
        _actions = other._actions;
        _available = other._available;
        _rng = rng;
        Plan = [.. other.Plan];
        StepIndex = other.StepIndex;
        Duration = other.Duration;
        _ramp = other._ramp;
        IsPausing = other.IsPausing;
        NapSleepStarted = other.NapSleepStarted;
        TimeSinceNap = other.TimeSinceNap;
        _isHovered = other._isHovered;
        _hoverTime = other._hoverTime;
        _unhoveredTime = other._unhoveredTime;
        _fallSpeed = other._fallSpeed;
        LastRange = other.LastRange;
        _hasChosenFacing = other._hasChosenFacing;
        Presence = other.Presence;
        EncounterState = other.EncounterState;
        LeaveFacing = other.LeaveFacing;
        MovedOnLastTick = other.MovedOnLastTick;
    }

    public BehaviorSnapshot Snapshot
    {
        get => _snapshot;
        internal set => _snapshot = value;
    }

    /// <summary>The random source; tests read it to clone its state.</summary>
    internal IRandomSource Random => _rng;

    /// <summary>Steps of the current routine (or pause) that can play with the imported actions.</summary>
    internal List<RoutineStep> Plan { get; set; } = [];

    /// <summary>Index into <see cref="Plan"/> of the playing step. Internal so tests can see routine starts.</summary>
    internal int StepIndex { get; private set; }

    /// <summary>Length of the playing step. Internal so tests can check it.</summary>
    internal double Duration { get; set; }

    /// <summary>True while <see cref="Plan"/> is a pause rather than a routine; the snapshot's routine keeps the
    /// last real routine.</summary>
    internal bool IsPausing { get; set; }

    /// <summary>True once the current nap reached its sleep step; only then does ending it start the
    /// cooldown.</summary>
    internal bool NapSleepStarted { get; set; }

    /// <summary>Internal so tests can check the nap cooldown.</summary>
    internal double TimeSinceNap { get; private set; } = double.PositiveInfinity;

    /// <summary>The range of the last tick; before the first tick, moving steps keep their facing.</summary>
    internal ClosedRange? LastRange { get; private set; }

    /// <summary>Whether x changed during the last tick; a pet turns only after a tick standing still.</summary>
    internal bool MovedOnLastTick { get; private set; }

    /// <summary>A copy at the same state, drawing from <paramref name="rng"/> (the caller passes a copy of
    /// <see cref="Random"/> at the same point of its sequence). Stands in for copying the Swift struct.</summary>
    internal BehaviorEngine Clone(IRandomSource rng) => new(this, rng);

    /// <summary>Advances by <paramref name="dt"/> seconds inside the horizontal range
    /// <paramref name="minX"/>...<paramref name="maxX"/>.</summary>
    public void Tick(double dt, double minX, double maxX)
    {
        if (!double.IsFinite(dt) || !(dt > 0))
        {
            return;
        }
        TimeSinceNap += dt;
        var upper = SwiftMath.Max(minX, maxX);
        _snapshot = _snapshot with { X = SwiftMath.Min(SwiftMath.Max(_snapshot.X, minX), upper) };
        var startX = _snapshot.X;
        if (double.IsFinite(minX) && double.IsFinite(upper))
        {
            var isFirstRange = LastRange is null;
            LastRange = new ClosedRange(minX, upper);
            // The first step chose its facing without a range: near an edge, turn away before moving.
            if (isFirstRange && _snapshot.Mode == BehaviorMode.Routine && _snapshot.Encounter is null
                && CurrentSpeed() is not null)
            {
                FaceAwayFromNearEdge();
            }
        }

        switch (_snapshot.Mode)
        {
            case BehaviorMode.Falling:
                TickFalling(dt);
                break;
            case BehaviorMode.Petted:
                TickPetted(dt);
                break;
            case BehaviorMode.Routine when _snapshot.Encounter is not null:
                TickEncounter(dt, minX, upper);
                break;
            default:
                TickRoutine(dt, minX, upper);
                break;
        }
        MovedOnLastTick = _snapshot.X != startX;
    }

    /// <summary>Whether the mouse rests on the pet. Call before each <see cref="Tick"/>.</summary>
    public void SetHovered(bool hovered) => _isHovered = hovered;

    /// <summary>After a drag: keep x, drop the current routine and pause before picking a new one.</summary>
    public void Place(double x)
    {
        if (double.IsFinite(x))
        {
            _snapshot = _snapshot with { X = x };
        }
        CancelEncounter();
        ResetReaction();
        _snapshot = _snapshot with { Mode = BehaviorMode.Routine };
        BeginPause(PlacePause);
    }

    /// <summary>After a drag released <paramref name="height"/> points above the floor: fall straight down, then
    /// pause. A height that is not above 0 behaves as <see cref="Place"/>.</summary>
    public void Drop(double x, double height)
    {
        if (!double.IsFinite(height) || !(height > 0))
        {
            Place(x);
            return;
        }
        if (double.IsFinite(x))
        {
            _snapshot = _snapshot with { X = x };
        }
        ResetReaction();
        _snapshot = _snapshot with { Height = height };
        BeginReaction(BehaviorMode.Falling);
    }

    // MARK: - Ticking

    private void TickRoutine(double dt, double minX, double maxX)
    {
        if (StartsPetting(dt))
        {
            return;
        }

        if (Move(_snapshot.ElapsedInAction, dt, minX, maxX))
        {
            // Stopped at the edge, still facing it: the next step stands; a later move turns.
            Advance();
            return;
        }
        _snapshot = _snapshot with { ElapsedInAction = _snapshot.ElapsedInAction + dt };
        if (!(_snapshot.ElapsedInAction >= Duration))
        {
            return;
        }
        var leftover = _snapshot.ElapsedInAction - Duration;
        Advance();
        // A slow-down step goes on from where the previous one ended, so the handover tick keeps its speed.
        if (!(leftover > 0) || StepIndex <= 0 || !IsSlowDown(StepIndex) || CurrentSpeed() is null)
        {
            return;
        }
        if (Move(0, leftover, minX, maxX))
        {
            Advance();
            return;
        }
        _snapshot = _snapshot with { ElapsedInAction = leftover };
    }

    /// <summary>Exact constant-acceleration step, so the landing time does not depend on the tick rate.</summary>
    private void TickFalling(double dt)
    {
        _snapshot = _snapshot with { ElapsedInAction = _snapshot.ElapsedInAction + dt };
        var distance = _fallSpeed * dt + 0.5 * Gravity * dt * dt;
        if (!(distance < _snapshot.Height))
        {
            ResetReaction();
            EndReaction();
            return;
        }
        _snapshot = _snapshot with { Height = _snapshot.Height - distance };
        _fallSpeed += Gravity * dt;
    }

    private void TickPetted(double dt)
    {
        _snapshot = _snapshot with { ElapsedInAction = _snapshot.ElapsedInAction + dt };
        if (_isHovered)
        {
            _unhoveredTime = 0;
            return;
        }
        _unhoveredTime += dt;
        if (_unhoveredTime >= HoverLinger)
        {
            ResetReaction();
            EndReaction();
        }
    }

    // MARK: - Reactions

    /// <summary>Counts hover toward petting and starts petting after the dwell; returns true when it started.
    /// Hover during sleep (or the away rest) does not count, so petting needs a fresh dwell after waking.</summary>
    internal bool StartsPetting(double dt)
    {
        var resting = _snapshot.Action == PetAction.Sleep || _snapshot.IsAwaySleeping;
        _hoverTime = _isHovered && !resting ? _hoverTime + dt : 0;
        if (!(_hoverTime >= HoverDwell))
        {
            return false;
        }
        BeginReaction(BehaviorMode.Petted);
        return true;
    }

    private void BeginReaction(BehaviorMode mode)
    {
        CancelEncounter();
        FinishRoutine();
        var pose = mode.ReactionAction(_available);
        _snapshot = _snapshot with
        {
            Mode = mode,
            Action = pose.Action,
            HoldsFirstFrame = pose.HoldsFirstFrame,
            ElapsedInAction = 0,
        };
        _unhoveredTime = 0;
    }

    /// <summary>Back on the floor with the routines, after a short pause.</summary>
    private void EndReaction()
    {
        _snapshot = _snapshot with { Mode = BehaviorMode.Routine };
        BeginPause(ReactionPause);
    }

    /// <summary>Clears fall and hover progress, so petting needs a fresh dwell.</summary>
    private void ResetReaction()
    {
        _snapshot = _snapshot with { Height = 0 };
        _fallSpeed = 0;
        _hoverTime = 0;
        _unhoveredTime = 0;
    }

    // MARK: - Routines

    /// <summary>Starts <paramref name="routine"/> from its first playable step. Internal so tests can force a
    /// routine.</summary>
    internal void Begin(Routine routine) => Begin(routine, routine.Steps);

    /// <summary>Starts <paramref name="routine"/> playing the imported ones of <paramref name="steps"/>. A plan is
    /// never empty: with no playable step the pet strolls, whose walk step always plays. Internal so tests can force
    /// an empty plan.</summary>
    internal void Begin(Routine routine, IReadOnlyList<RoutineStep> steps)
    {
        IsPausing = false;
        NapSleepStarted = false;
        var playable = PlayableSteps(steps);
        if (playable.Count == 0)
        {
            _snapshot = _snapshot with { Routine = Routine.Stroll };
            Plan = PlayableSteps(Routine.Stroll.Steps);
        }
        else
        {
            _snapshot = _snapshot with { Routine = routine };
            Plan = playable;
        }
        StartStep(0);
    }

    /// <summary>Steps that can play: imported actions, and idle (held walk frame without an idle sprite).</summary>
    private List<RoutineStep> PlayableSteps(IReadOnlyList<RoutineStep> steps) =>
        steps.Where(step => step.Action == PetAction.Idle || _actions.ContainsKey(step.Action)).ToList();

    /// <summary>Discards the current routine and pauses for a random duration in <paramref name="range"/>; a fresh
    /// routine follows. The pause is not a routine: the snapshot's routine keeps the last real one for the no-repeat
    /// rule.</summary>
    internal void BeginPause(ClosedRange range)
    {
        FinishRoutine();
        IsPausing = true;
        Plan = [new RoutineStep(PetAction.Idle, StepLength.Seconds(range))];
        StartStep(0);
    }

    private void Advance()
    {
        if (BeginsAwayRest())
        {
            return;
        }
        if (StepIndex + 1 < Plan.Count)
        {
            StartStep(StepIndex + 1);
        }
        else
        {
            FinishRoutine();
            Begin(PickRoutine());
        }
    }

    /// <summary>Ends the current routine; a nap that reached sleep starts the cooldown. Safe to call twice.</summary>
    internal void FinishRoutine()
    {
        if (NapSleepStarted)
        {
            TimeSinceNap = 0;
        }
        NapSleepStarted = false;
        Presence = Presence with { IsInAwayPlan = false };
        _snapshot = _snapshot with { IsAwaySleeping = false };
    }

    internal void StartStep(int index)
    {
        if (index < 0 || index >= Plan.Count)
        {
            return;
        }
        StepIndex = index;
        var step = ForDayPart(Plan[index]);
        var pose = step.Action == PetAction.Idle
            ? BehaviorMode.Routine.ReactionAction(_available)
            : (Action: step.Action, HoldsFirstFrame: false);
        var holds = pose.HoldsFirstFrame;
        _snapshot = _snapshot with { Action = pose.Action, HoldsFirstFrame = holds, ElapsedInAction = 0 };
        if (!IsPausing && _snapshot.Routine == Routine.Nap && step.Action == PetAction.Sleep)
        {
            NapSleepStarted = true;
        }
        if (!holds && Moves(step.Action))
        {
            if (!IsSlowDown(index))
            {
                ChooseFacing();
            }
            else if (RoomAhead() is { } room && room < EdgeTolerance)
            {
                // A slow-down walk keeps the facing; at the edge there is nowhere to walk, so skip it.
                Advance();
                return;
            }
        }
        // The last step of the away plan lasts until the user is back.
        _snapshot = _snapshot with { IsAwaySleeping = Presence.IsInAwayPlan && index == Plan.Count - 1 };
        Duration = _snapshot.IsAwaySleeping ? double.PositiveInfinity : Length(step, pose);
        _ramp = new SpeedRamp(Duration, startLevel: IsSlowDown(index) ? 1 : 0, endLevel: EndLevel(index));
    }

    /// <summary>A moving step followed by a moving step eases out to the next one's full speed (which then starts
    /// without easing in); any other step eases out to a stop.</summary>
    internal double EndLevel(int index)
    {
        if (index + 1 < 0 || index + 1 >= Plan.Count
            || FullSpeed(Plan[index].Action) is not { } speed
            || FullSpeed(Plan[index + 1].Action) is not { } next)
        {
            return 0;
        }
        return SwiftMath.Min(next / speed, 1);
    }

    /// <summary>The drawn length; a looping action that animates lasts whole cycles, so it never stops mid-cycle.
    /// Held first frames and pauses keep the drawn length.</summary>
    private double Length(RoutineStep step, (PetAction Action, bool HoldsFirstFrame) pose)
    {
        if (step.Length.Kind == StepLengthKind.Playthrough)
        {
            return Playthrough(step.Action);
        }
        var range = step.Length.Range;
        var drawn = _rng.NextDouble(range.Lower, range.Upper);
        if (IsPausing || pose.HoldsFirstFrame || !pose.Action.Loops)
        {
            return drawn;
        }
        return ActionTiming.WholeCycleLength(drawn, Playthrough(pose.Action), range.Upper);
    }

    /// <summary>A moving step right after a moving step: the walk a sprint slows through.</summary>
    private bool IsSlowDown(int index) => index > 0 && Moves(Plan[index - 1].Action);

    /// <summary>One full playthrough of the imported timing; falls back to the action's defaults if invalid.</summary>
    private double Playthrough(PetAction action)
    {
        if (_actions.TryGetValue(action, out var timing) && timing.FrameCount > 0 && timing.Fps > 0
            && double.IsFinite(timing.Fps))
        {
            return timing.FrameCount / timing.Fps;
        }
        return action.ExpectedFrameCount / action.DefaultFps;
    }

    private bool IsEligible(Routine routine) => routine switch
    {
        Routine.Stroll => true,
        Routine.Nap => _actions.ContainsKey(routine.KeyAction)
            && TimeSinceNap >= Routine.NapCooldown(Presence.DayPart),
        _ => _actions.ContainsKey(routine.KeyAction),
    };

    /// <summary>Weighted pick among eligible routines, avoiding the last real routine when another is
    /// eligible.</summary>
    private Routine PickRoutine()
    {
        var eligible = Routine.AllCases.Where(IsEligible).ToList();
        var others = eligible.Where(routine => routine != _snapshot.Routine).ToList();
        var pool = others.Count == 0 ? eligible : others;
        var total = pool.Aggregate(0.0, (sum, routine) => sum + routine.WeightFor(Presence.DayPart));
        if (!(total > 0))
        {
            return Routine.Stroll;
        }

        var roll = _rng.NextDoubleBelow(total);
        foreach (var routine in pool)
        {
            var weight = routine.WeightFor(Presence.DayPart);
            if (roll < weight)
            {
                return routine;
            }
            roll -= weight;
        }
        return pool.Count > 0 ? pool[^1] : Routine.Stroll;
    }

    // MARK: - Movement

    /// <summary>Fraction of full speed the pet moves at right now. Internal so tests can check the easing.</summary>
    internal double SpeedFactor => CurrentSpeed() is null ? 0 : _ramp.Factor(_snapshot.ElapsedInAction);

    private static bool Moves(PetAction action) => FullSpeed(action) is not null;

    private static double? FullSpeed(PetAction action) => action switch
    {
        PetAction.Walk => WalkSpeed,
        PetAction.Run => RunSpeed,
        _ => null,
    };

    /// <summary>Full speed of the playing step, or null when it does not move.</summary>
    internal double? CurrentSpeed()
    {
        if (_snapshot.Mode != BehaviorMode.Routine || _snapshot.HoldsFirstFrame)
        {
            return null;
        }
        return FullSpeed(_snapshot.Action);
    }

    /// <summary>Points between the pet and the edge it faces, or null before the first tick.</summary>
    private double? RoomAhead()
    {
        if (LastRange is not { } range)
        {
            return null;
        }
        return _snapshot.Facing == Facing.Right ? range.Upper - _snapshot.X : _snapshot.X - range.Lower;
    }

    /// <summary>Facing for a moving step that starts from standing. The first step picks at random; then the pet
    /// heads away from an edge closer than <see cref="EdgeMargin"/> (toward the roomier side if both are), and
    /// otherwise keeps its facing, turning with <see cref="TurnChance"/>. Without a known range it keeps its
    /// facing.</summary>
    private void ChooseFacing()
    {
        if (!_hasChosenFacing)
        {
            _hasChosenFacing = true;
            _snapshot = _snapshot with { Facing = _rng.NextBool() ? Facing.Right : Facing.Left };
            return;
        }
        if (HeadsLeaveFacing() || LastRange is null || FaceAwayFromNearEdge())
        {
            return;
        }
        if (_rng.NextDoubleBelow(1) < TurnChance)
        {
            _snapshot = _snapshot with { Facing = _snapshot.Facing == Facing.Right ? Facing.Left : Facing.Right };
        }
    }

    /// <summary>With an edge closer than <see cref="EdgeMargin"/> on either side, faces the roomier side and returns
    /// true. Returns false (facing unchanged) with room on both sides or before the first tick.</summary>
    private bool FaceAwayFromNearEdge()
    {
        if (LastRange is not { } range)
        {
            return false;
        }
        var right = range.Upper - _snapshot.X;
        var left = _snapshot.X - range.Lower;
        if (!(SwiftMath.Min(left, right) < EdgeMargin))
        {
            return false;
        }
        if (right != left)
        {
            _snapshot = _snapshot with { Facing = right > left ? Facing.Right : Facing.Left };
        }
        return true;
    }

    /// <summary>Moves the pet the way it faces for <paramref name="dt"/> seconds from <paramref name="start"/>
    /// seconds into the step, along the ramp but never faster than it can brake to a stop at the edge ahead. Returns
    /// true when it reached that edge, where it stops, still facing it. Does nothing for a step that does not
    /// move.</summary>
    private bool Move(double start, double dt, double minX, double maxX)
    {
        if (CurrentSpeed() is not { } speed)
        {
            return false;
        }
        var facingRight = _snapshot.Facing == Facing.Right;
        var room = SwiftMath.Max(facingRight ? maxX - _snapshot.X : _snapshot.X - minX, 0);
        var eased = speed * _ramp.Distance(start, start + dt);
        var distance = SwiftMath.Min(eased, SpeedRamp.BrakingDistance(room, speed, dt));
        if (!(room - distance >= EdgeTolerance))
        {
            _snapshot = _snapshot with { X = facingRight ? maxX : minX };
            return true;
        }
        _snapshot = _snapshot with { X = _snapshot.X + (facingRight ? distance : -distance) };
        return false;
    }
}

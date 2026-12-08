namespace Miploo.Core;

/// <summary>An encounter in progress, as the engine keeps it. A mutable struct copied in and written back, as in
/// Swift.</summary>
internal struct EncounterState
{
    /// <summary>The facing to take once standing still.</summary>
    public Facing Target;

    /// <summary>The facing before the encounter; the pet leaves that way when <see cref="MaxHold"/> runs out.</summary>
    public Facing FacingBefore;

    public double MaxHold;

    /// <summary>Ticked seconds since <see cref="BehaviorEngine.BeginEncounter"/>.</summary>
    public double Elapsed;

    /// <summary>Points per second while braking; 0 once stopped.</summary>
    public double Speed;

    /// <summary>Points per second lost while braking: the ramp's deceleration for the step's full speed.</summary>
    public double Deceleration;

    /// <summary>Set when the encounter ended while the pet still braked: it leaves that way once stopped.</summary>
    public Facing? Leave;
}

public sealed partial class BehaviorEngine
{
    /// <summary>The encounter in progress.</summary>
    internal EncounterState? EncounterState { get; private set; }

    /// <summary>Where the first moving step after an encounter heads, when there is room.</summary>
    internal Facing? LeaveFacing { get; set; }

    /// <summary>Routine mode, user not away, standing idle or walking/running, not already in an encounter.</summary>
    public bool CanEncounter
    {
        get
        {
            if (_snapshot.Mode != BehaviorMode.Routine || _snapshot.Encounter is not null
                || Presence.IsUserAway || Presence.IsInAwayPlan)
            {
                return false;
            }
            return _snapshot.Action is PetAction.Idle or PetAction.Walk or PetAction.Run;
        }
    }

    /// <summary>Asks the pet to greet: brake to a stop, then stand facing <paramref name="facing"/> until
    /// <see cref="EndEncounter"/> or <paramref name="maxHold"/>. Returns false (and changes nothing) unless
    /// <see cref="CanEncounter"/>, or when <paramref name="maxHold"/> is negative or not finite.</summary>
    public bool BeginEncounter(Facing facing, double maxHold)
    {
        if (!CanEncounter || !double.IsFinite(maxHold) || !(maxHold >= 0))
        {
            return false;
        }
        var fullSpeed = CurrentSpeed() ?? 0;
        EncounterState = new EncounterState
        {
            Target = facing,
            FacingBefore = _snapshot.Facing,
            MaxHold = maxHold,
            Speed = fullSpeed * SpeedFactor,
            Deceleration = fullSpeed / SpeedRamp.RampTime,
        };
        LeaveFacing = null;
        _snapshot = _snapshot with { Encounter = EncounterPhase.Braking };
        if (EncounterState?.Speed == 0)
        {
            Settle(movedThisTick: false);
        }
        return true;
    }

    /// <summary>Ends the hold: pause 1–2 s, then a new routine whose first moving step heads <paramref name="leave"/>
    /// when there is room. A pet still braking stops first. Outside an encounter it does nothing.</summary>
    public void EndEncounter(Facing leave)
    {
        if (EncounterState is not { } state)
        {
            return;
        }
        if (state.Speed != 0)
        {
            state.Leave = leave;
            EncounterState = state;
            return;
        }
        FinishEncounter(leave);
    }

    /// <summary>Brakes, then stands and holds; ends with the max hold (leaving the way the pet faced before).</summary>
    internal void TickEncounter(double dt, double minX, double maxX)
    {
        if (StartsPetting(dt))
        {
            return;
        }
        if (EncounterState is not { } state)
        {
            _snapshot = _snapshot with { Encounter = null };
            return;
        }
        state.Elapsed += dt;
        _snapshot = _snapshot with { ElapsedInAction = _snapshot.ElapsedInAction + dt };
        if (state.Elapsed >= state.MaxHold && state.Leave is null)
        {
            state.Leave = state.FacingBefore;
        }
        var startX = _snapshot.X;
        if (state.Speed > 0)
        {
            Brake(ref state, dt, minX, maxX);
        }
        EncounterState = state;
        if (state.Speed != 0)
        {
            return;
        }
        if (state.Leave is { } leave)
        {
            FinishEncounter(leave);
        }
        else
        {
            Settle(movedThisTick: _snapshot.X != startX);
        }
    }

    /// <summary>Slows down at the ramp's deceleration, never past the edge ahead (braking into it as a step
    /// does).</summary>
    private void Brake(ref EncounterState state, double dt, double minX, double maxX)
    {
        var facingRight = _snapshot.Facing == Facing.Right;
        var room = SwiftMath.Max(facingRight ? maxX - _snapshot.X : _snapshot.X - minX, 0);
        var time = SwiftMath.Min(dt, state.Speed / state.Deceleration);
        var free = state.Speed * time - state.Deceleration * time * time / 2;
        var fullSpeed = state.Deceleration * SpeedRamp.RampTime;
        var distance = SwiftMath.Min(free, SpeedRamp.BrakingDistance(room, fullSpeed, dt));
        if (!(room - distance >= EdgeTolerance))
        {
            _snapshot = _snapshot with { X = facingRight ? maxX : minX };
            state.Speed = 0;
            return;
        }
        _snapshot = _snapshot with { X = _snapshot.X + (facingRight ? distance : -distance) };
        var edgeCap = Math.Sqrt(2 * state.Deceleration * (room - distance));
        state.Speed = SwiftMath.Min(SwiftMath.Max(state.Speed - state.Deceleration * dt, 0), edgeCap);
    }

    /// <summary>Once stopped: show the standing pose, and after a whole tick without moving, face the partner.</summary>
    private void Settle(bool movedThisTick)
    {
        if (CurrentSpeed() is not null)
        {
            var pose = BehaviorMode.Routine.ReactionAction(_available);
            _snapshot = _snapshot with
            {
                Action = pose.Action,
                HoldsFirstFrame = pose.HoldsFirstFrame,
                ElapsedInAction = 0,
            };
        }
        if (_snapshot.Encounter != EncounterPhase.Braking || movedThisTick || MovedOnLastTick
            || EncounterState is not { } state)
        {
            return;
        }
        _snapshot = _snapshot with { Facing = state.Target, Encounter = EncounterPhase.Facing };
    }

    private void FinishEncounter(Facing leave)
    {
        EncounterState = null;
        _snapshot = _snapshot with { Encounter = null };
        BeginPause(ReactionPause);
        LeaveFacing = leave;
    }

    /// <summary>Place, drop and petting end an encounter at once.</summary>
    internal void CancelEncounter()
    {
        EncounterState = null;
        _snapshot = _snapshot with { Encounter = null };
        LeaveFacing = null;
    }

    /// <summary>The first moving step after an encounter heads the way it was asked to leave, unless the edge that
    /// way is closer than <see cref="EdgeMargin"/>. Returns true when it set the facing.</summary>
    internal bool HeadsLeaveFacing()
    {
        if (LeaveFacing is not { } leave)
        {
            return false;
        }
        LeaveFacing = null;
        if (LastRange is { } range)
        {
            var room = leave == Facing.Right ? range.Upper - _snapshot.X : _snapshot.X - range.Lower;
            if (!(room >= EdgeMargin))
            {
                return false;
            }
        }
        _snapshot = _snapshot with { Facing = leave };
        return true;
    }
}

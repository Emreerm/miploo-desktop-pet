namespace Miploo.Core;

/// <summary>Time of day and the user's presence, as the engine keeps them.</summary>
/// <param name="DayPart">The part of the day; night changes naps.</param>
/// <param name="IsUserAway">The user is away: the pet goes to its away rest when its current step (or reaction)
/// ends.</param>
/// <param name="IsInAwayPlan">The playing plan is the away plan: a stretch (if imported and the step that ended was
/// not one), then the rest until the user is back.</param>
internal readonly record struct PresenceState(
    DayPart DayPart = DayPart.Day,
    bool IsUserAway = false,
    bool IsInAwayPlan = false);

public sealed partial class BehaviorEngine
{
    /// <summary>Time of day and the user's presence.</summary>
    internal PresenceState Presence { get; private set; } = new(DayPart: DayPart.Day);

    /// <summary>The part of the day last set (<see cref="SetDayPart"/>).</summary>
    public DayPart DayPart => Presence.DayPart;

    /// <summary>Whether the user is away as last set (<see cref="SetUserAway"/>).</summary>
    public bool IsUserAway => Presence.IsUserAway;

    /// <summary>Night changes nap weight, nap cooldown and sleep length; applies from the next routine pick.</summary>
    public void SetDayPart(DayPart part) => Presence = Presence with { DayPart = part };

    /// <summary>Away: after the current step (and any reaction) the pet goes to sleep and stays asleep.
    /// Back: it wakes (stretch if imported), pauses 1–2 s, resumes routines; a pet that slept starts the nap
    /// cooldown.</summary>
    public void SetUserAway(bool away)
    {
        if (away == Presence.IsUserAway)
        {
            return;
        }
        Presence = Presence with { IsUserAway = away };
        if (away)
        {
            KeepNapAsleep();
        }
        else
        {
            WakeFromAwayPlan();
        }
    }

    /// <summary>Called where a step ends. With the user away, a step that ends at rest (not handing its speed to a
    /// slow-down walk) is followed by the away plan; returns true when that happened.</summary>
    internal bool BeginsAwayRest()
    {
        if (!Presence.IsUserAway || Presence.IsInAwayPlan || _snapshot.Mode != BehaviorMode.Routine
            || EndLevel(StepIndex) != 0)
        {
            return false;
        }
        FinishRoutine();
        IsPausing = true;
        Presence = Presence with { IsInAwayPlan = true };
        LeaveFacing = null;
        // The rest's length is never drawn: the last step of the away plan lasts until the user is back.
        var rest = _actions.ContainsKey(PetAction.Sleep) ? PetAction.Sleep
            : _actions.ContainsKey(PetAction.Sit) ? PetAction.Sit
            : PetAction.Idle;
        // A stretch that just ended (a nap's own) is not followed by a second one.
        var stretches = _actions.ContainsKey(PetAction.Stretch) && _snapshot.Action != PetAction.Stretch;
        var plan = new List<RoutineStep>();
        if (stretches)
        {
            plan.Add(new RoutineStep(PetAction.Stretch, StepLength.Playthrough));
        }
        plan.Add(new RoutineStep(rest, StepLength.Seconds(0, 0)));
        Plan = plan;
        StartStep(0);
        return true;
    }

    /// <summary>A nap already in its sleep step becomes the away rest: it stays asleep; the cooldown starts when it
    /// wakes.</summary>
    private void KeepNapAsleep()
    {
        if (_snapshot.Mode != BehaviorMode.Routine || IsPausing || _snapshot.Routine != Routine.Nap
            || _snapshot.Action != PetAction.Sleep)
        {
            return;
        }
        NapSleepStarted = false;
        IsPausing = true;
        Presence = Presence with { IsInAwayPlan = true };
        _snapshot = _snapshot with { IsAwaySleeping = true };
        Duration = double.PositiveInfinity;
    }

    /// <summary>Back: a resting pet wakes with a stretch (if imported) and pauses before its routines. A pet still
    /// stretching into its rest finishes that stretch instead; a pet that never got there carries on.</summary>
    private void WakeFromAwayPlan()
    {
        if (!Presence.IsInAwayPlan)
        {
            return;
        }
        var pause = new RoutineStep(PetAction.Idle, StepLength.Seconds(ReactionPause));
        if (!_snapshot.IsAwaySleeping)
        {
            Presence = Presence with { IsInAwayPlan = false };
            // The stretch is the away plan's first step, so it keeps playing from where it is.
            Plan = [Plan[StepIndex], pause];
            return;
        }
        // Coming back from the away sleep starts the nap cooldown, as waking from a nap does.
        NapSleepStarted = true;
        FinishRoutine();
        IsPausing = true;
        var plan = new List<RoutineStep>();
        if (_actions.ContainsKey(PetAction.Stretch))
        {
            plan.Add(new RoutineStep(PetAction.Stretch, StepLength.Playthrough));
        }
        plan.Add(pause);
        Plan = plan;
        StartStep(0);
    }

    /// <summary>A nap's sleep step that starts at night draws the night length; other steps are unchanged.</summary>
    internal RoutineStep ForDayPart(RoutineStep step)
    {
        if (Presence.DayPart != DayPart.Night || IsPausing || _snapshot.Routine != Routine.Nap
            || step.Action != PetAction.Sleep)
        {
            return step;
        }
        return new RoutineStep(PetAction.Sleep, StepLength.Seconds(Routine.NapSleepLength(DayPart.Night)));
    }
}

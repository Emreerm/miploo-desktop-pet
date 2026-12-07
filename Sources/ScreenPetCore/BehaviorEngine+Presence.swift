import Foundation

/// Time of day and the user's presence, as the engine keeps them.
struct PresenceState {
    var dayPart: DayPart = .day
    /// The user is away: the pet goes to its away rest when its current step (or reaction) ends.
    var isUserAway = false
    /// The playing plan is the away plan: a stretch (if imported and the step that ended was not one),
    /// then the rest until the user is back.
    var isInAwayPlan = false
}

public extension BehaviorEngine {
    /// Night changes nap weight, nap cooldown and sleep length; applies from the next routine pick.
    mutating func setDayPart(_ part: DayPart) {
        presence.dayPart = part
    }

    /// Away: after the current step (and any reaction) the pet goes to sleep and stays asleep.
    /// Back: it wakes (stretch if imported), pauses 1–2 s, resumes routines; a pet that slept starts the nap cooldown.
    mutating func setUserAway(_ away: Bool) {
        guard away != presence.isUserAway else { return }
        presence.isUserAway = away
        if away {
            keepNapAsleep()
        } else {
            wakeFromAwayPlan()
        }
    }
}

extension BehaviorEngine {
    /// Called where a step ends. With the user away, a step that ends at rest (not handing its speed
    /// to a slow-down walk) is followed by the away plan; returns true when that happened.
    mutating func beginsAwayRest() -> Bool {
        guard presence.isUserAway, !presence.isInAwayPlan, snapshot.mode == .routine,
              endLevel(at: stepIndex) == 0 else { return false }
        finishRoutine()
        isPausing = true
        presence.isInAwayPlan = true
        leaveFacing = nil
        // The rest's length is never drawn: the last step of the away plan lasts until the user is back.
        let rest = [PetAction.sleep, .sit].first { actions[$0] != nil } ?? .idle
        // A stretch that just ended (a nap's own) is not followed by a second one.
        let stretches = actions[.stretch] != nil && snapshot.action != .stretch
        let stretch = stretches ? [RoutineStep(.stretch, .playthrough)] : []
        plan = stretch + [RoutineStep(rest, .seconds(0...0))]
        startStep(0)
        return true
    }

    /// A nap already in its sleep step becomes the away rest: it stays asleep; the cooldown starts when it wakes.
    private mutating func keepNapAsleep() {
        guard snapshot.mode == .routine, !isPausing, snapshot.routine == .nap, snapshot.action == .sleep else { return }
        napSleepStarted = false
        isPausing = true
        presence.isInAwayPlan = true
        snapshot.isAwaySleeping = true
        duration = .infinity
    }

    /// Back: a resting pet wakes with a stretch (if imported) and pauses before its routines. A pet still
    /// stretching into its rest finishes that stretch instead; a pet that never got there carries on.
    private mutating func wakeFromAwayPlan() {
        guard presence.isInAwayPlan else { return }
        let pause = RoutineStep(.idle, .seconds(Self.reactionPause))
        guard snapshot.isAwaySleeping else {
            presence.isInAwayPlan = false
            // The stretch is the away plan's first step, so it keeps playing from where it is.
            plan = [plan[stepIndex], pause]
            return
        }
        // Coming back from the away sleep starts the nap cooldown, as waking from a nap does.
        napSleepStarted = true
        finishRoutine()
        isPausing = true
        plan = (actions[.stretch] != nil ? [RoutineStep(.stretch, .playthrough)] : []) + [pause]
        startStep(0)
    }

    /// A nap's sleep step that starts at night draws the night length; other steps are unchanged.
    func forDayPart(_ step: RoutineStep) -> RoutineStep {
        guard presence.dayPart == .night, !isPausing, snapshot.routine == .nap, step.action == .sleep else { return step }
        return RoutineStep(.sleep, .seconds(Routine.napSleepLength(for: .night)))
    }
}

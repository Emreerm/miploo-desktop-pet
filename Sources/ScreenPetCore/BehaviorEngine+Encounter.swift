import Foundation

/// An encounter in progress, as the engine keeps it.
struct EncounterState {
    /// The facing to take once standing still.
    var target: Facing
    /// The facing before the encounter; the pet leaves that way when `maxHold` runs out.
    var facingBefore: Facing
    var maxHold: TimeInterval
    /// Ticked seconds since `beginEncounter`.
    var elapsed: TimeInterval = 0
    /// Points per second while braking; 0 once stopped.
    var speed: Double
    /// Points per second lost while braking: the ramp's deceleration for the step's full speed.
    var deceleration: Double
    /// Set when the encounter ended while the pet still braked: it leaves that way once stopped.
    var leave: Facing?
}

public extension BehaviorEngine {
    /// Routine mode, user not away, standing idle or walking/running, not already in an encounter.
    var canEncounter: Bool {
        guard snapshot.mode == .routine, snapshot.encounter == nil,
              !presence.isUserAway, !presence.isInAwayPlan else { return false }
        switch snapshot.action {
        case .idle, .walk, .run: return true
        case .sit, .stretch, .sleep, .fall, .petted: return false
        }
    }

    /// Asks the pet to greet: brake to a stop, then stand facing `facing` until `endEncounter()` or `maxHold`.
    /// Returns false (and changes nothing) unless `canEncounter`, or when `maxHold` is negative or not finite.
    mutating func beginEncounter(facing: Facing, maxHold: TimeInterval) -> Bool {
        guard canEncounter, maxHold.isFinite, maxHold >= 0 else { return false }
        let fullSpeed = currentSpeed() ?? 0
        encounterState = EncounterState(
            target: facing, facingBefore: snapshot.facing, maxHold: maxHold,
            speed: fullSpeed * speedFactor, deceleration: fullSpeed / SpeedRamp.rampTime
        )
        leaveFacing = nil
        snapshot.encounter = .braking
        if encounterState?.speed == 0 {
            settle(movedThisTick: false)
        }
        return true
    }

    /// Ends the hold: pause 1–2 s, then a new routine whose first moving step heads `leave` when there is room.
    /// A pet still braking stops first. Outside an encounter it does nothing.
    mutating func endEncounter(leave: Facing) {
        guard var state = encounterState else { return }
        guard state.speed == 0 else {
            state.leave = leave
            encounterState = state
            return
        }
        finishEncounter(leave: leave)
    }
}

extension BehaviorEngine {
    /// Brakes, then stands and holds; ends with `maxHold` (leaving the way the pet faced before).
    mutating func tickEncounter(_ dt: TimeInterval, minX: Double, maxX: Double) {
        if startsPetting(after: dt) { return }
        guard var state = encounterState else {
            snapshot.encounter = nil
            return
        }
        state.elapsed += dt
        snapshot.elapsedInAction += dt
        if state.elapsed >= state.maxHold, state.leave == nil {
            state.leave = state.facingBefore
        }
        let startX = snapshot.x
        if state.speed > 0 {
            brake(&state, for: dt, minX: minX, maxX: maxX)
        }
        encounterState = state
        guard state.speed == 0 else { return }
        if let leave = state.leave {
            finishEncounter(leave: leave)
        } else {
            settle(movedThisTick: snapshot.x != startX)
        }
    }

    /// Slows down at the ramp's deceleration, never past the edge ahead (braking into it as a step does).
    private mutating func brake(_ state: inout EncounterState, for dt: TimeInterval, minX: Double, maxX: Double) {
        let room = max(snapshot.facing == .right ? maxX - snapshot.x : snapshot.x - minX, 0)
        let time = min(dt, state.speed / state.deceleration)
        let free = state.speed * time - state.deceleration * time * time / 2
        let fullSpeed = state.deceleration * SpeedRamp.rampTime
        let distance = min(free, SpeedRamp.brakingDistance(room: room, fullSpeed: fullSpeed, dt: dt))
        guard room - distance >= Self.edgeTolerance else {
            snapshot.x = snapshot.facing == .right ? maxX : minX
            state.speed = 0
            return
        }
        snapshot.x += snapshot.facing == .right ? distance : -distance
        let edgeCap = (2 * state.deceleration * (room - distance)).squareRoot()
        state.speed = min(max(state.speed - state.deceleration * dt, 0), edgeCap)
    }

    /// Once stopped: show the standing pose, and after a whole tick without moving, face the partner.
    private mutating func settle(movedThisTick: Bool) {
        if currentSpeed() != nil {
            let pose = BehaviorMode.routine.reactionAction(available: Set(actions.keys))
            snapshot.action = pose.action
            snapshot.holdsFirstFrame = pose.holdsFirstFrame
            snapshot.elapsedInAction = 0
        }
        guard snapshot.encounter == .braking, !movedThisTick, !movedOnLastTick,
              let target = encounterState?.target else { return }
        snapshot.facing = target
        snapshot.encounter = .facing
    }

    private mutating func finishEncounter(leave: Facing) {
        encounterState = nil
        snapshot.encounter = nil
        beginPause(Self.reactionPause)
        leaveFacing = leave
    }

    /// Place, drop and petting end an encounter at once.
    mutating func cancelEncounter() {
        encounterState = nil
        snapshot.encounter = nil
        leaveFacing = nil
    }

    /// The first moving step after an encounter heads the way it was asked to leave, unless the edge
    /// that way is closer than `edgeMargin`. Returns true when it set the facing.
    mutating func headsLeaveFacing() -> Bool {
        guard let leave = leaveFacing else { return false }
        leaveFacing = nil
        if let range = lastRange {
            let room = leave == .right ? range.upperBound - snapshot.x : snapshot.x - range.lowerBound
            guard room >= Self.edgeMargin else { return false }
        }
        snapshot.facing = leave
        return true
    }
}

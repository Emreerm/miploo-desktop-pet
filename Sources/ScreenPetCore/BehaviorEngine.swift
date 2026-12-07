import Foundation

/// Pure state machine playing routines of actions, moving the pet and reacting to drops and petting.
/// No timers, no AppKit.
public struct BehaviorEngine<R: RandomNumberGenerator> {
    /// Seconds of ticked time after a nap ends before another nap can begin (outside the night).
    public static var napCooldown: TimeInterval { Routine.napCooldown(for: .day) }
    /// Downward acceleration while falling, in points per second squared.
    public static var gravity: Double { 2000 }
    /// Seconds of continuous hover before petting starts.
    public static var hoverDwell: TimeInterval { 0.4 }
    /// Seconds petting lasts after the hover ends.
    public static var hoverLinger: TimeInterval { 0.6 }
    private static var walkSpeed: Double { 40 }
    private static var runSpeed: Double { 110 }
    /// Length of the pause after the user places the pet.
    private static var placePause: ClosedRange<Double> { 3...8 }
    /// Length of the pause after landing or after petting ends.
    static var reactionPause: ClosedRange<Double> { 1...2 }
    /// Closer than this to the edge it would head for, a pet starting to move turns away from it.
    static var edgeMargin: Double { 160 }
    /// Chance that a pet with room on both sides turns around when it starts to move.
    private static var turnChance: Double { 0.2 }
    /// Closer than this to the edge ahead, a moving pet has arrived (it brakes to it, so it never crawls).
    static var edgeTolerance: Double { 0.05 }

    public internal(set) var snapshot: BehaviorSnapshot
    let actions: [PetAction: ActionTiming]
    private var rng: R
    /// Steps of the current routine (or pause) that can play with the imported actions.
    var plan: [RoutineStep] = []
    /// Index into `plan` of the playing step. Internal so tests can see routine starts.
    private(set) var stepIndex = 0
    /// Length of the playing step. Internal so tests can check it.
    var duration: TimeInterval = 0
    /// Speed envelope of the playing step.
    private var ramp = SpeedRamp(duration: 0)
    /// True while `plan` is a pause rather than a routine; `snapshot.routine` keeps the last real routine.
    var isPausing = false
    /// True once the current nap reached its sleep step; only then does ending it start the cooldown.
    var napSleepStarted = false
    /// Internal so tests can check the nap cooldown.
    private(set) var timeSinceNap: TimeInterval = .infinity
    private var isHovered = false
    private var hoverTime: TimeInterval = 0
    private var unhoveredTime: TimeInterval = 0
    /// Downward speed while falling, in points per second.
    private var fallSpeed: Double = 0
    /// The range of the last tick; before the first tick, moving steps keep their facing.
    private(set) var lastRange: ClosedRange<Double>?
    /// False until the first moving step has picked a random facing.
    private var hasChosenFacing = false
    /// Time of day and the user's presence; see BehaviorEngine+Presence.swift.
    var presence = PresenceState()
    /// The encounter in progress; see BehaviorEngine+Encounter.swift.
    var encounterState: EncounterState?
    /// Where the first moving step after an encounter heads, when there is room.
    var leaveFacing: Facing?
    /// Whether `x` changed during the last tick; a pet turns only after a tick standing still.
    private(set) var movedOnLastTick = false

    /// - Precondition: `actions` contains `.walk`.
    public init(actions: [PetAction: ActionTiming], startX: Double, rng: R) {
        precondition(actions[.walk] != nil, "BehaviorEngine requires a walk action")
        self.actions = actions
        self.rng = rng
        snapshot = BehaviorSnapshot(action: .walk, facing: .right, x: startX, elapsedInAction: 0)
        begin(.stroll)
    }

    /// Advances by `dt` seconds inside the horizontal range `minX...maxX`.
    public mutating func tick(dt: TimeInterval, minX: Double, maxX: Double) {
        guard dt.isFinite, dt > 0 else { return }
        timeSinceNap += dt
        let upper = max(minX, maxX)
        snapshot.x = min(max(snapshot.x, minX), upper)
        let startX = snapshot.x
        if minX.isFinite, upper.isFinite {
            let isFirstRange = lastRange == nil
            lastRange = minX...upper
            // The first step chose its facing without a range: near an edge, turn away before moving.
            if isFirstRange, snapshot.mode == .routine, snapshot.encounter == nil, currentSpeed() != nil {
                _ = faceAwayFromNearEdge()
            }
        }

        switch snapshot.mode {
        case .falling: tickFalling(dt)
        case .petted: tickPetted(dt)
        case .routine where snapshot.encounter != nil: tickEncounter(dt, minX: minX, maxX: upper)
        case .routine: tickRoutine(dt, minX: minX, maxX: upper)
        }
        movedOnLastTick = snapshot.x != startX
    }

    /// Whether the mouse rests on the pet. Call before each `tick`.
    public mutating func setHovered(_ hovered: Bool) {
        isHovered = hovered
    }

    /// After a drag: keep `x`, drop the current routine and pause before picking a new one.
    public mutating func place(x: Double) {
        if x.isFinite { snapshot.x = x }
        cancelEncounter()
        resetReaction()
        snapshot.mode = .routine
        beginPause(Self.placePause)
    }

    /// After a drag released `height` points above the floor: fall straight down, then pause.
    /// A height that is not above 0 behaves as `place(x:)`.
    public mutating func drop(x: Double, height: Double) {
        guard height.isFinite, height > 0 else {
            place(x: x)
            return
        }
        if x.isFinite { snapshot.x = x }
        resetReaction()
        snapshot.height = height
        beginReaction(.falling)
    }

    // MARK: - Ticking

    private mutating func tickRoutine(_ dt: TimeInterval, minX: Double, maxX: Double) {
        if startsPetting(after: dt) { return }

        if move(from: snapshot.elapsedInAction, for: dt, minX: minX, maxX: maxX) {
            // Stopped at the edge, still facing it: the next step stands; a later move turns.
            advance()
            return
        }
        snapshot.elapsedInAction += dt
        guard snapshot.elapsedInAction >= duration else { return }
        let leftover = snapshot.elapsedInAction - duration
        advance()
        // A slow-down step goes on from where the previous one ended, so the handover tick keeps its speed.
        guard leftover > 0, stepIndex > 0, isSlowDown(at: stepIndex), currentSpeed() != nil else { return }
        if move(from: 0, for: leftover, minX: minX, maxX: maxX) {
            advance()
            return
        }
        snapshot.elapsedInAction = leftover
    }

    /// Exact constant-acceleration step, so the landing time does not depend on the tick rate.
    private mutating func tickFalling(_ dt: TimeInterval) {
        snapshot.elapsedInAction += dt
        let distance = fallSpeed * dt + 0.5 * Self.gravity * dt * dt
        guard distance < snapshot.height else {
            resetReaction()
            endReaction()
            return
        }
        snapshot.height -= distance
        fallSpeed += Self.gravity * dt
    }

    private mutating func tickPetted(_ dt: TimeInterval) {
        snapshot.elapsedInAction += dt
        guard !isHovered else {
            unhoveredTime = 0
            return
        }
        unhoveredTime += dt
        if unhoveredTime >= Self.hoverLinger {
            resetReaction()
            endReaction()
        }
    }

    // MARK: - Reactions

    /// Counts hover toward petting and starts petting after the dwell; returns true when it started.
    /// Hover during sleep (or the away rest) does not count, so petting needs a fresh dwell after waking.
    mutating func startsPetting(after dt: TimeInterval) -> Bool {
        let resting = snapshot.action == .sleep || snapshot.isAwaySleeping
        hoverTime = isHovered && !resting ? hoverTime + dt : 0
        guard hoverTime >= Self.hoverDwell else { return false }
        beginReaction(.petted)
        return true
    }

    private mutating func beginReaction(_ mode: BehaviorMode) {
        cancelEncounter()
        finishRoutine()
        snapshot.mode = mode
        let pose = mode.reactionAction(available: Set(actions.keys))
        snapshot.action = pose.action
        snapshot.holdsFirstFrame = pose.holdsFirstFrame
        snapshot.elapsedInAction = 0
        unhoveredTime = 0
    }

    /// Back on the floor with the routines, after a short pause.
    private mutating func endReaction() {
        snapshot.mode = .routine
        beginPause(Self.reactionPause)
    }

    /// Clears fall and hover progress, so petting needs a fresh dwell.
    private mutating func resetReaction() {
        snapshot.height = 0
        fallSpeed = 0
        hoverTime = 0
        unhoveredTime = 0
    }

    // MARK: - Routines

    /// Starts `routine` from its first playable step. Internal so tests can force a routine.
    mutating func begin(_ routine: Routine) {
        begin(routine, steps: routine.steps)
    }

    /// Starts `routine` playing the imported ones of `steps`. A plan is never empty: with no playable
    /// step the pet strolls, whose walk step always plays. Internal so tests can force an empty plan.
    mutating func begin(_ routine: Routine, steps: [RoutineStep]) {
        isPausing = false
        napSleepStarted = false
        let playable = playableSteps(steps)
        if playable.isEmpty {
            snapshot.routine = .stroll
            plan = playableSteps(Routine.stroll.steps)
        } else {
            snapshot.routine = routine
            plan = playable
        }
        startStep(0)
    }

    /// Steps that can play: imported actions, and idle (held walk frame without an idle sprite).
    private func playableSteps(_ steps: [RoutineStep]) -> [RoutineStep] {
        steps.filter { $0.action == .idle || actions[$0.action] != nil }
    }

    /// Discards the current routine and pauses for a random duration in `range`; a fresh routine follows.
    /// The pause is not a routine: `snapshot.routine` keeps the last real one for the no-repeat rule.
    mutating func beginPause(_ range: ClosedRange<Double>) {
        finishRoutine()
        isPausing = true
        plan = [RoutineStep(.idle, .seconds(range))]
        startStep(0)
    }

    private mutating func advance() {
        if beginsAwayRest() { return }
        if stepIndex + 1 < plan.count {
            startStep(stepIndex + 1)
        } else {
            finishRoutine()
            begin(pickRoutine())
        }
    }

    /// Ends the current routine; a nap that reached sleep starts the cooldown. Safe to call twice.
    mutating func finishRoutine() {
        if napSleepStarted {
            timeSinceNap = 0
        }
        napSleepStarted = false
        presence.isInAwayPlan = false
        snapshot.isAwaySleeping = false
    }

    mutating func startStep(_ index: Int) {
        guard plan.indices.contains(index) else { return }
        stepIndex = index
        let step = forDayPart(plan[index])
        let pose = step.action == .idle
            ? BehaviorMode.routine.reactionAction(available: Set(actions.keys))
            : (action: step.action, holdsFirstFrame: false)
        let holds = pose.holdsFirstFrame
        snapshot.action = pose.action
        snapshot.holdsFirstFrame = holds
        snapshot.elapsedInAction = 0
        if !isPausing, snapshot.routine == .nap, step.action == .sleep {
            napSleepStarted = true
        }
        if !holds, Self.moves(step.action) {
            if !isSlowDown(at: index) {
                chooseFacing()
            } else if let room = roomAhead(), room < Self.edgeTolerance {
                // A slow-down walk keeps the facing; at the edge there is nowhere to walk, so skip it.
                advance()
                return
            }
        }
        // The last step of the away plan lasts until the user is back.
        snapshot.isAwaySleeping = presence.isInAwayPlan && index == plan.count - 1
        duration = snapshot.isAwaySleeping ? .infinity : length(of: step, pose: pose)
        ramp = SpeedRamp(duration: duration, startLevel: isSlowDown(at: index) ? 1 : 0, endLevel: endLevel(at: index))
    }

    /// A moving step followed by a moving step eases out to the next one's full speed (which then starts
    /// without easing in); any other step eases out to a stop.
    func endLevel(at index: Int) -> Double {
        guard plan.indices.contains(index + 1), let speed = Self.fullSpeed(of: plan[index].action),
              let next = Self.fullSpeed(of: plan[index + 1].action) else { return 0 }
        return min(next / speed, 1)
    }

    /// The drawn length; a looping action that animates lasts whole cycles, so it never stops mid-cycle.
    /// Held first frames and pauses keep the drawn length.
    private mutating func length(
        of step: RoutineStep, pose: (action: PetAction, holdsFirstFrame: Bool)
    ) -> TimeInterval {
        switch step.length {
        case .playthrough:
            return playthrough(of: step.action)
        case .seconds(let range):
            let drawn = Double.random(in: range, using: &rng)
            guard !isPausing, !pose.holdsFirstFrame, pose.action.loops else { return drawn }
            return wholeCycleLength(drawn, cycle: playthrough(of: pose.action), maximum: range.upperBound)
        }
    }

    /// A moving step right after a moving step: the walk a sprint slows through.
    private func isSlowDown(at index: Int) -> Bool {
        index > 0 && Self.moves(plan[index - 1].action)
    }

    /// One full playthrough of the imported timing; falls back to the action's defaults if invalid.
    private func playthrough(of action: PetAction) -> TimeInterval {
        if let timing = actions[action], timing.frameCount > 0, timing.fps > 0, timing.fps.isFinite {
            return Double(timing.frameCount) / timing.fps
        }
        return Double(action.expectedFrameCount) / action.defaultFPS
    }

    private func isEligible(_ routine: Routine) -> Bool {
        switch routine {
        case .stroll: return true
        case .nap:
            return actions[routine.keyAction] != nil && timeSinceNap >= Routine.napCooldown(for: presence.dayPart)
        case .lookAround, .rest, .sprint: return actions[routine.keyAction] != nil
        }
    }

    /// Weighted pick among eligible routines, avoiding the last real routine when another is eligible.
    private mutating func pickRoutine() -> Routine {
        let eligible = Routine.allCases.filter(isEligible)
        let others = eligible.filter { $0 != snapshot.routine }
        let pool = others.isEmpty ? eligible : others
        let total = pool.reduce(0) { $0 + $1.weight(for: presence.dayPart) }
        guard total > 0 else { return .stroll }

        var roll = Double.random(in: 0..<total, using: &rng)
        for routine in pool {
            let weight = routine.weight(for: presence.dayPart)
            if roll < weight { return routine }
            roll -= weight
        }
        return pool.last ?? .stroll
    }

    // MARK: - Movement

    /// Fraction of full speed the pet moves at right now. Internal so tests can check the easing.
    var speedFactor: Double {
        guard currentSpeed() != nil else { return 0 }
        return ramp.factor(at: snapshot.elapsedInAction)
    }

    private static func moves(_ action: PetAction) -> Bool {
        fullSpeed(of: action) != nil
    }

    private static func fullSpeed(of action: PetAction) -> Double? {
        switch action {
        case .walk: return walkSpeed
        case .run: return runSpeed
        case .idle, .sit, .stretch, .sleep, .fall, .petted: return nil
        }
    }

    /// Full speed of the playing step, or nil when it does not move.
    func currentSpeed() -> Double? {
        guard snapshot.mode == .routine, !snapshot.holdsFirstFrame else { return nil }
        return Self.fullSpeed(of: snapshot.action)
    }

    /// Points between the pet and the edge it faces, or nil before the first tick.
    private func roomAhead() -> Double? {
        guard let range = lastRange else { return nil }
        return snapshot.facing == .right ? range.upperBound - snapshot.x : snapshot.x - range.lowerBound
    }

    /// Facing for a moving step that starts from standing. The first step picks at random; then the pet
    /// heads away from an edge closer than `edgeMargin` (toward the roomier side if both are), and
    /// otherwise keeps its facing, turning with `turnChance`. Without a known range it keeps its facing.
    private mutating func chooseFacing() {
        guard hasChosenFacing else {
            hasChosenFacing = true
            snapshot.facing = Bool.random(using: &rng) ? .right : .left
            return
        }
        guard !headsLeaveFacing(), lastRange != nil, !faceAwayFromNearEdge() else { return }
        if Double.random(in: 0..<1, using: &rng) < Self.turnChance {
            snapshot.facing = snapshot.facing == .right ? .left : .right
        }
    }

    /// With an edge closer than `edgeMargin` on either side, faces the roomier side and returns true.
    /// Returns false (facing unchanged) with room on both sides or before the first tick.
    private mutating func faceAwayFromNearEdge() -> Bool {
        guard let range = lastRange else { return false }
        let right = range.upperBound - snapshot.x
        let left = snapshot.x - range.lowerBound
        guard min(left, right) < Self.edgeMargin else { return false }
        if right != left { snapshot.facing = right > left ? .right : .left }
        return true
    }

    /// Moves the pet the way it faces for `dt` seconds from `start` seconds into the step, along the ramp
    /// but never faster than it can brake to a stop at the edge ahead. Returns true when it reached that
    /// edge, where it stops, still facing it. Does nothing for a step that does not move.
    private mutating func move(from start: TimeInterval, for dt: TimeInterval, minX: Double, maxX: Double) -> Bool {
        guard let speed = currentSpeed() else { return false }
        let room = max(snapshot.facing == .right ? maxX - snapshot.x : snapshot.x - minX, 0)
        let eased = speed * ramp.distance(from: start, to: start + dt)
        let distance = min(eased, SpeedRamp.brakingDistance(room: room, fullSpeed: speed, dt: dt))
        guard room - distance >= Self.edgeTolerance else {
            snapshot.x = snapshot.facing == .right ? maxX : minX
            return true
        }
        snapshot.x += snapshot.facing == .right ? distance : -distance
        return false
    }
}

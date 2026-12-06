import Foundation

public enum Facing: Equatable, Sendable {
    case left, right
}

/// What drives the pet: its routines, or a reaction to the user.
public enum BehaviorMode: Equatable, Sendable {
    case routine, falling, petted
}

public extension BehaviorMode {
    /// The action to show in this mode, falling back to imported actions; `holdsFirstFrame` means
    /// draw frame 0 of walk. `.routine` gives the pause pose (idle, else the held walk frame).
    func reactionAction(available: Set<PetAction>) -> (action: PetAction, holdsFirstFrame: Bool) {
        let preferred: [PetAction]
        switch self {
        case .falling: preferred = [.fall, .idle]
        case .petted: preferred = [.petted, .sit, .idle]
        case .routine: preferred = [.idle]
        }
        if let action = preferred.first(where: available.contains) {
            return (action, false)
        }
        return (.walk, true)
    }
}

/// How an imported action animates.
public struct ActionTiming: Equatable, Sendable {
    public var frameCount: Int
    public var fps: Double

    public init(frameCount: Int, fps: Double) {
        self.frameCount = frameCount
        self.fps = fps
    }
}

/// What the pet is doing right now. `x` is the pet's left edge.
public struct BehaviorSnapshot: Equatable, Sendable {
    public var action: PetAction
    public var facing: Facing
    public var x: Double
    public var elapsedInAction: TimeInterval
    /// True while the pet pauses without an idle sprite: draw frame 0 of `action` and stay put.
    public var holdsFirstFrame: Bool
    /// The routine playing, or the last one that played during a pause or a reaction.
    public var routine: Routine
    public var mode: BehaviorMode
    /// Points above the floor; only above 0 while falling.
    public var height: Double

    public init(
        action: PetAction,
        facing: Facing,
        x: Double,
        elapsedInAction: TimeInterval,
        holdsFirstFrame: Bool = false,
        routine: Routine = .stroll,
        mode: BehaviorMode = .routine,
        height: Double = 0
    ) {
        self.action = action
        self.facing = facing
        self.x = x
        self.elapsedInAction = elapsedInAction
        self.holdsFirstFrame = holdsFirstFrame
        self.routine = routine
        self.mode = mode
        self.height = height
    }
}

/// Pure state machine playing routines of actions, moving the pet and reacting to drops and petting.
/// No timers, no AppKit.
public struct BehaviorEngine<R: RandomNumberGenerator> {
    /// Seconds of ticked time after a nap ends before another nap can begin.
    public static var napCooldown: TimeInterval { 120 }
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
    private static var reactionPause: ClosedRange<Double> { 1...2 }

    public private(set) var snapshot: BehaviorSnapshot
    private let actions: [PetAction: ActionTiming]
    private var rng: R
    /// Steps of the current routine (or pause) that can play with the imported actions.
    private var plan: [RoutineStep] = []
    /// Index into `plan` of the playing step. Internal so tests can see routine starts.
    private(set) var stepIndex = 0
    private var duration: TimeInterval = 0
    /// True while `plan` is a pause rather than a routine; `snapshot.routine` keeps the last real routine.
    private var isPausing = false
    /// True once the current nap reached its sleep step; only then does ending it start the cooldown.
    private var napSleepStarted = false
    /// Internal so tests can check the nap cooldown.
    private(set) var timeSinceNap: TimeInterval = .infinity
    private var isHovered = false
    private var hoverTime: TimeInterval = 0
    private var unhoveredTime: TimeInterval = 0
    /// Downward speed while falling, in points per second.
    private var fallSpeed: Double = 0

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

        switch snapshot.mode {
        case .falling: tickFalling(dt)
        case .petted: tickPetted(dt)
        case .routine: tickRoutine(dt, minX: minX, maxX: upper)
        }
    }

    /// Whether the mouse rests on the pet. Call before each `tick`.
    public mutating func setHovered(_ hovered: Bool) {
        isHovered = hovered
    }

    /// After a drag: keep `x`, drop the current routine and pause before picking a new one.
    public mutating func place(x: Double) {
        if x.isFinite { snapshot.x = x }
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
        // Hover during sleep does not count, so petting needs a fresh dwell after waking.
        hoverTime = isHovered && snapshot.action != .sleep ? hoverTime + dt : 0
        if hoverTime >= Self.hoverDwell, snapshot.action != .sleep {
            beginReaction(.petted)
            return
        }

        if let speed = currentSpeed() {
            move(by: speed * dt, minX: minX, maxX: maxX)
        }

        snapshot.elapsedInAction += dt
        if snapshot.elapsedInAction >= duration {
            advance()
        }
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

    private mutating func beginReaction(_ mode: BehaviorMode) {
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
    private mutating func beginPause(_ range: ClosedRange<Double>) {
        finishRoutine()
        isPausing = true
        plan = [RoutineStep(.idle, .seconds(range))]
        startStep(0)
    }

    private mutating func advance() {
        if stepIndex + 1 < plan.count {
            startStep(stepIndex + 1)
        } else {
            finishRoutine()
            begin(pickRoutine())
        }
    }

    /// Ends the current routine; a nap that reached sleep starts the cooldown. Safe to call twice.
    private mutating func finishRoutine() {
        if napSleepStarted {
            timeSinceNap = 0
        }
        napSleepStarted = false
    }

    private mutating func startStep(_ index: Int) {
        guard plan.indices.contains(index) else { return }
        stepIndex = index
        let step = plan[index]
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
        if !holds, step.action == .walk || step.action == .run {
            snapshot.facing = Bool.random(using: &rng) ? .right : .left
        }
        switch step.length {
        case .seconds(let range): duration = Double.random(in: range, using: &rng)
        case .playthrough: duration = playthrough(of: step.action)
        }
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
        case .nap: return actions[routine.keyAction] != nil && timeSinceNap >= Self.napCooldown
        case .lookAround, .rest, .sprint: return actions[routine.keyAction] != nil
        }
    }

    /// Weighted pick among eligible routines, avoiding the last real routine when another is eligible.
    private mutating func pickRoutine() -> Routine {
        let eligible = Routine.allCases.filter(isEligible)
        let others = eligible.filter { $0 != snapshot.routine }
        let pool = others.isEmpty ? eligible : others
        let total = pool.reduce(0) { $0 + $1.weight }
        guard total > 0 else { return .stroll }

        var roll = Double.random(in: 0..<total, using: &rng)
        for routine in pool {
            if roll < routine.weight { return routine }
            roll -= routine.weight
        }
        return pool.last ?? .stroll
    }

    // MARK: - Movement

    private func currentSpeed() -> Double? {
        guard !snapshot.holdsFirstFrame else { return nil }
        switch snapshot.action {
        case .walk: return Self.walkSpeed
        case .run: return Self.runSpeed
        case .idle, .sit, .stretch, .sleep, .fall, .petted: return nil
        }
    }

    private mutating func move(by distance: Double, minX: Double, maxX: Double) {
        let proposed = snapshot.x + (snapshot.facing == .right ? distance : -distance)
        if proposed >= maxX {
            snapshot.x = maxX
            snapshot.facing = .left
        } else if proposed <= minX {
            snapshot.x = minX
            snapshot.facing = .right
        } else {
            snapshot.x = proposed
        }
    }
}

/// Frame to draw `elapsed` seconds into an action. Loops, or holds the last frame when not looping.
public func frameIndex(elapsed: TimeInterval, timing: ActionTiming, loops: Bool) -> Int {
    guard timing.frameCount > 0, timing.fps > 0, timing.fps.isFinite,
          elapsed.isFinite, elapsed > 0 else { return 0 }
    let count = Double(timing.frameCount)
    let raw = (elapsed * timing.fps).rounded(.down)
    guard raw.isFinite else { return loops ? 0 : timing.frameCount - 1 }
    if loops {
        return Int(raw.truncatingRemainder(dividingBy: count))
    }
    return Int(min(raw, count - 1))
}

import Foundation

public enum Facing: Equatable, Sendable {
    case left, right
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
    public var routine: Routine

    public init(
        action: PetAction,
        facing: Facing,
        x: Double,
        elapsedInAction: TimeInterval,
        holdsFirstFrame: Bool = false,
        routine: Routine = .stroll
    ) {
        self.action = action
        self.facing = facing
        self.x = x
        self.elapsedInAction = elapsedInAction
        self.holdsFirstFrame = holdsFirstFrame
        self.routine = routine
    }
}

/// Pure state machine playing routines of actions and moving the pet. No timers, no AppKit.
public struct BehaviorEngine<R: RandomNumberGenerator> {
    /// Seconds of ticked time after a nap ends before another nap can begin.
    public static var napCooldown: TimeInterval { 120 }
    private static var walkSpeed: Double { 40 }
    private static var runSpeed: Double { 110 }
    /// Length of the pause after the user drops the pet.
    private static var placePause: ClosedRange<Double> { 3...8 }

    public private(set) var snapshot: BehaviorSnapshot
    private let actions: [PetAction: ActionTiming]
    private var rng: R
    /// Steps of the current routine (or pause) that can play with the imported actions.
    private var plan: [RoutineStep] = []
    /// Index into `plan` of the playing step. Internal so tests can see routine starts.
    private(set) var stepIndex = 0
    private var duration: TimeInterval = 0
    private var timeSinceNap: TimeInterval = .infinity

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

        if let speed = currentSpeed() {
            move(by: speed * dt, minX: minX, maxX: upper)
        }

        snapshot.elapsedInAction += dt
        if snapshot.elapsedInAction >= duration {
            advance()
        }
    }

    /// After a drag: keep `x`, drop the current routine and pause before picking a new one.
    public mutating func place(x: Double) {
        snapshot.x = x
        beginPause(Self.placePause)
    }

    // MARK: - Routines

    /// Starts `routine` from its first playable step. Internal so tests can force a routine.
    mutating func begin(_ routine: Routine) {
        snapshot.routine = routine
        plan = routine.steps.filter { $0.action == .idle || actions[$0.action] != nil }
        startStep(0)
    }

    /// Discards the current routine and pauses for a random duration in `range`; a fresh routine follows.
    private mutating func beginPause(_ range: ClosedRange<Double>) {
        finishRoutine()
        snapshot.routine = .lookAround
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

    private mutating func finishRoutine() {
        if snapshot.routine == .nap {
            timeSinceNap = 0
        }
    }

    private mutating func startStep(_ index: Int) {
        guard plan.indices.contains(index) else { return }
        stepIndex = index
        let step = plan[index]
        let holds = step.action == .idle && actions[.idle] == nil
        snapshot.action = holds ? .walk : step.action
        snapshot.holdsFirstFrame = holds
        snapshot.elapsedInAction = 0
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
        case .stroll, .lookAround: return true
        case .nap: return actions[routine.keyAction] != nil && timeSinceNap >= Self.napCooldown
        case .rest, .sprint: return actions[routine.keyAction] != nil
        }
    }

    /// Weighted pick among eligible routines, avoiding the one that just played when another is eligible.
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

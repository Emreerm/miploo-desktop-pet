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

    public init(action: PetAction, facing: Facing, x: Double, elapsedInAction: TimeInterval) {
        self.action = action
        self.facing = facing
        self.x = x
        self.elapsedInAction = elapsedInAction
    }
}

/// Pure state machine choosing the pet's action and position. No timers, no AppKit.
public struct BehaviorEngine<R: RandomNumberGenerator> {
    private static var walkSpeed: Double { 40 }
    private static var runSpeed: Double { 110 }
    private static var sitToSleepProbability: Double { 0.4 }
    private static var weights: [(PetAction, Double)] {
        [(.walk, 45), (.idle, 25), (.sit, 15), (.run, 10), (.stretch, 5)]
    }

    public private(set) var snapshot: BehaviorSnapshot
    private let actions: [PetAction: ActionTiming]
    private var rng: R
    private var duration: TimeInterval = 0

    /// - Precondition: `actions` contains `.walk`.
    public init(actions: [PetAction: ActionTiming], startX: Double, rng: R) {
        precondition(actions[.walk] != nil, "BehaviorEngine requires a walk action")
        self.actions = actions
        self.rng = rng
        snapshot = BehaviorSnapshot(action: .walk, facing: .right, x: startX, elapsedInAction: 0)
        begin(.walk)
    }

    /// Advances by `dt` seconds inside the horizontal range `minX...maxX`.
    public mutating func tick(dt: TimeInterval, minX: Double, maxX: Double) {
        guard dt.isFinite, dt > 0 else { return }
        let upper = max(minX, maxX)
        snapshot.x = min(max(snapshot.x, minX), upper)

        if let speed = speed(of: snapshot.action) {
            move(by: speed * dt, minX: minX, maxX: upper)
        }

        snapshot.elapsedInAction += dt
        if snapshot.elapsedInAction >= duration {
            begin(next(after: snapshot.action))
        }
    }

    /// After a drag: keep `x`, restart with idle if imported, else walk.
    public mutating func place(x: Double) {
        snapshot.x = x
        begin(actions[.idle] != nil ? .idle : .walk)
    }

    // MARK: - Transitions

    private mutating func begin(_ action: PetAction) {
        snapshot.action = action
        snapshot.elapsedInAction = 0
        if action == .walk || action == .run {
            snapshot.facing = Bool.random(using: &rng) ? .right : .left
        }
        duration = randomDuration(for: action)
    }

    private mutating func randomDuration(for action: PetAction) -> TimeInterval {
        switch action {
        case .walk: return Double.random(in: 4...10, using: &rng)
        case .run: return Double.random(in: 2...4, using: &rng)
        case .idle: return Double.random(in: 3...8, using: &rng)
        case .sit: return Double.random(in: 6...15, using: &rng)
        case .sleep: return Double.random(in: 20...60, using: &rng)
        case .stretch: return playthrough(of: .stretch)
        case .fall, .petted: return playthrough(of: action)
        }
    }

    /// One full playthrough of the imported timing; falls back to the action's defaults if invalid.
    private func playthrough(of action: PetAction) -> TimeInterval {
        if let timing = actions[action], timing.frameCount > 0, timing.fps > 0, timing.fps.isFinite {
            return Double(timing.frameCount) / timing.fps
        }
        return Double(action.expectedFrameCount) / action.defaultFPS
    }

    private mutating func next(after finished: PetAction) -> PetAction {
        switch finished {
        case .sit:
            if actions[.sleep] != nil, Double.random(in: 0..<1, using: &rng) < Self.sitToSleepProbability {
                return .sleep
            }
            return weightedPick(excluding: finished)
        case .sleep:
            if actions[.stretch] != nil { return .stretch }
            if actions[.idle] != nil { return .idle }
            return .walk
        case .walk, .run, .idle, .stretch, .fall, .petted:
            return weightedPick(excluding: finished)
        }
    }

    private mutating func weightedPick(excluding finished: PetAction) -> PetAction {
        let imported = Self.weights.filter { actions[$0.0] != nil }
        let others = imported.filter { $0.0 != finished }
        let pool = others.isEmpty ? imported : others
        let total = pool.reduce(0) { $0 + $1.1 }
        guard total > 0 else { return .walk }

        var roll = Double.random(in: 0..<total, using: &rng)
        for (action, weight) in pool {
            if roll < weight { return action }
            roll -= weight
        }
        return pool.last?.0 ?? .walk
    }

    // MARK: - Movement

    private func speed(of action: PetAction) -> Double? {
        switch action {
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

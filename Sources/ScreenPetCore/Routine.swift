import Foundation

/// How long one routine step lasts.
public enum StepLength: Equatable, Sendable {
    /// A random duration in seconds drawn from the range.
    case seconds(ClosedRange<Double>)
    /// One playthrough of the action's frames at its fps.
    case playthrough
}

/// One action inside a routine.
public struct RoutineStep: Equatable, Sendable {
    public var action: PetAction
    public var length: StepLength

    public init(_ action: PetAction, _ length: StepLength) {
        self.action = action
        self.length = length
    }
}

/// A meaningful sequence of actions the pet plays from start to end. Every routine ends standing (idle),
/// so the next one never starts moving from another pose.
public enum Routine: CaseIterable, Sendable {
    case stroll, lookAround, rest, nap, sprint

    public var steps: [RoutineStep] {
        switch self {
        case .stroll:
            return [RoutineStep(.walk, .seconds(4...10)), RoutineStep(.idle, .seconds(2...5))]
        case .lookAround:
            return [RoutineStep(.idle, .seconds(3...8))]
        case .rest:
            return [
                RoutineStep(.idle, .seconds(1...2)),
                RoutineStep(.sit, .seconds(6...15)),
                RoutineStep(.idle, .seconds(0.8...1.5)),
            ]
        case .nap:
            return [
                RoutineStep(.stretch, .playthrough),
                RoutineStep(.sleep, .seconds(20...60)),
                RoutineStep(.stretch, .playthrough),
                RoutineStep(.idle, .seconds(2...4)),
            ]
        case .sprint:
            // The walk slows the run down in the same direction before the pet stands.
            return [
                RoutineStep(.run, .seconds(2...4)),
                RoutineStep(.walk, .playthrough),
                RoutineStep(.idle, .seconds(2...4)),
            ]
        }
    }

    /// Relative chance of being picked among eligible routines.
    public var weight: Double {
        switch self {
        case .stroll: return 35
        case .lookAround: return 20
        case .rest: return 20
        case .nap: return 15
        case .sprint: return 10
        }
    }

    /// The action that makes the routine worth playing; the routine needs it imported.
    public var keyAction: PetAction {
        switch self {
        case .stroll: return .walk
        case .lookAround: return .idle
        case .rest: return .sit
        case .nap: return .sleep
        case .sprint: return .run
        }
    }
}

/// Night makes naps likelier, more frequent and longer; other parts keep the day values.
public extension Routine {
    /// Relative chance of being picked during `part`.
    func weight(for part: DayPart) -> Double {
        self == .nap && part == .night ? 45 : weight
    }

    /// Seconds after a nap ends before another nap can begin, during `part`.
    static func napCooldown(for part: DayPart) -> TimeInterval {
        part == .night ? 60 : 120
    }

    /// Length of a nap's sleep step that starts during `part`.
    static func napSleepLength(for part: DayPart) -> ClosedRange<Double> {
        part == .night ? 60...180 : 20...60
    }
}

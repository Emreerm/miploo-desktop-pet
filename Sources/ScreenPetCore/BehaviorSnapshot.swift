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

/// Where a pet asked to greet another stands: still braking, or standing and facing its partner.
public enum EncounterPhase: Equatable, Sendable {
    case braking, facing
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
    /// Asleep (or holding its fallback pose) because the user is away.
    public var isAwaySleeping: Bool
    /// The encounter phase, or nil outside an encounter.
    public var encounter: EncounterPhase?

    public init(
        action: PetAction,
        facing: Facing,
        x: Double,
        elapsedInAction: TimeInterval,
        holdsFirstFrame: Bool = false,
        routine: Routine = .stroll,
        mode: BehaviorMode = .routine,
        height: Double = 0,
        isAwaySleeping: Bool = false,
        encounter: EncounterPhase? = nil
    ) {
        self.action = action
        self.facing = facing
        self.x = x
        self.elapsedInAction = elapsedInAction
        self.holdsFirstFrame = holdsFirstFrame
        self.routine = routine
        self.mode = mode
        self.height = height
        self.isAwaySleeping = isAwaySleeping
        self.encounter = encounter
    }
}

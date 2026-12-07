import Foundation

/// A moment a pet may comment on with a speech bubble.
public enum SpeechEvent: String, CaseIterable, Sendable {
    case petted, pickedUp, landed, fellAsleep, woke, ambient
    /// The user came back after being away; one pet says it, once per return.
    case welcomedBack
    /// One pet greets another it met; the other answers with `greetingReply`.
    case greeting, greetingReply

    /// Petting, lifting and landing: the owner's own touch. These always speak, ignore the per-pet gap,
    /// replace the pet's own bubble and take the floor from another pet.
    public var isInteractive: Bool {
        switch self {
        case .petted, .pickedUp, .landed: return true
        case .fellAsleep, .woke, .ambient, .welcomedBack, .greeting, .greetingReply: return false
        }
    }

    /// Chance that the event produces a line; `ambient` is driven by its own timer instead.
    var probability: Double {
        switch self {
        case .woke: return 0.7
        case .fellAsleep: return 0.6
        case .petted, .pickedUp, .landed, .ambient, .welcomedBack, .greeting, .greetingReply: return 1.0
        }
    }
}

public extension SpeechEvent {
    /// Speaks even within the per-pet gap: the interactive events, the welcome and the greetings.
    /// Only interactive events also take the floor from another pet.
    var ignoresGap: Bool {
        switch self {
        case .petted, .pickedUp, .landed, .welcomedBack, .greeting, .greetingReply: return true
        case .fellAsleep, .woke, .ambient: return false
        }
    }
}

/// What the controller observed this tick.
public struct SpeechObservation: Equatable, Sendable {
    public var mode: BehaviorMode
    public var action: PetAction
    public var isDragging: Bool

    public init(mode: BehaviorMode, action: PetAction, isDragging: Bool) {
        self.mode = mode
        self.action = action
        self.isDragging = isDragging
    }

    /// Asleep in routine mode and not held.
    var isSleeping: Bool {
        mode == .routine && action == .sleep && !isDragging
    }
}

public enum SpeechTriggers {
    /// Events implied by going from `previous` to `current` (nil previous: none).
    /// petted: mode becomes .petted. pickedUp: isDragging becomes true. landed: mode leaves .falling.
    /// fellAsleep: action becomes .sleep in routine mode. woke: action leaves .sleep in routine mode
    /// (not when the pet was picked up or petted out of it).
    /// A drag on either side suppresses landed, fellAsleep and woke: a caught pet did not land, and
    /// a pet set down after a drag did not wake on its own.
    public static func events(from previous: SpeechObservation?, to current: SpeechObservation) -> [SpeechEvent] {
        guard let previous else { return [] }
        var events: [SpeechEvent] = []
        if previous.mode != .petted, current.mode == .petted { events.append(.petted) }
        if !previous.isDragging, current.isDragging { events.append(.pickedUp) }
        let undragged = !previous.isDragging && !current.isDragging
        if undragged, previous.mode == .falling, current.mode != .falling { events.append(.landed) }
        if undragged, !previous.isSleeping, current.isSleeping { events.append(.fellAsleep) }
        if undragged, previous.isSleeping, current.mode == .routine, current.action != .sleep {
            events.append(.woke)
        }
        return events
    }
}

/// One bubble at a time across pets.
public struct SpeechArbiter {
    private var holder: String?
    private var until: TimeInterval = 0

    public init() {}

    /// Grants the bubble to `pet` until `until` when nobody else holds an unexpired claim.
    /// The holder may claim again to extend its own claim.
    public mutating func claim(_ pet: String, now: TimeInterval, until: TimeInterval) -> Bool {
        if let holder, holder != pet, now < self.until { return false }
        holder = pet
        self.until = until
        return true
    }

    /// Grants the bubble to `pet` until `until` whoever holds it: an interactive event takes the floor.
    /// The previous holder finds out through `holds` and closes its bubble.
    public mutating func take(_ pet: String, until: TimeInterval) {
        holder = pet
        self.until = until
    }

    /// True while `pet` holds an unexpired claim.
    public func holds(_ pet: String, now: TimeInterval) -> Bool {
        holder == pet && now < until
    }

    /// Frees the bubble if `pet` holds it; does nothing otherwise.
    public mutating func release(_ pet: String) {
        guard holder == pet else { return }
        holder = nil
        until = 0
    }
}

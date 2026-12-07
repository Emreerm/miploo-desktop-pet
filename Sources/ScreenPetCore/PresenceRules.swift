import Foundation

/// Away/back with hysteresis. `idleSeconds`: time since the last input from any device.
public struct PresenceRules: Equatable, Sendable {
    /// Seconds without input after which the user counts as away.
    public static let awayAfter: TimeInterval = 300
    /// While away, the user is back once the time since the last input drops below this.
    public static let backBelow: TimeInterval = 5

    public private(set) var isAway: Bool

    public init() {
        isAway = false
    }

    public enum Change: Equatable, Sendable { case none, wentAway, cameBack }

    /// Feeds one sample; a non-finite or negative sample changes nothing.
    public mutating func update(idleSeconds: TimeInterval) -> Change {
        guard idleSeconds.isFinite, idleSeconds >= 0 else { return .none }
        if !isAway, idleSeconds >= Self.awayAfter {
            isAway = true
            return .wentAway
        }
        if isAway, idleSeconds < Self.backBelow {
            isAway = false
            return .cameBack
        }
        return .none
    }
}

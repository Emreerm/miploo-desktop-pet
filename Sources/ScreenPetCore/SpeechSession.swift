import Foundation

/// The life of one shown line: a pixel pop-in, a typewriter reveal, a hold for reading, then closed.
public struct SpeechSession: Equatable, Sendable {
    public enum Phase: Equatable, Sendable { case popIn, typing(visible: Int), holding, closed }

    public static let charactersPerSecond: Double = 30
    public static let popInDuration: TimeInterval = 0.08
    public static let maximumLife: TimeInterval = 5
    /// Reading time after the last character: a base plus a little per character.
    private static let holdBase: TimeInterval = 1.8
    private static let holdPerCharacter: TimeInterval = 0.05

    public let text: String
    public let event: SpeechEvent
    private let start: TimeInterval
    /// Characters (not bytes or scalars) in `text`.
    private let count: Int

    public init(text: String, event: SpeechEvent, start: TimeInterval) {
        self.text = text
        self.event = event
        self.start = start
        count = text.count
    }

    private var typingStart: TimeInterval { start + Self.popInDuration }
    private var typingEnd: TimeInterval { typingStart + Double(count) / Self.charactersPerSecond }

    /// When the bubble closes; never more than `maximumLife` after `start`.
    public var end: TimeInterval {
        let natural = typingEnd + Self.holdBase + Self.holdPerCharacter * Double(count)
        return min(natural, start + Self.maximumLife)
    }

    public func phase(at now: TimeInterval) -> Phase {
        if now >= end { return .closed }
        if now < typingStart { return .popIn }
        if now < typingEnd {
            let typed = Int(((now - typingStart) * Self.charactersPerSecond).rounded(.down)) + 1
            return .typing(visible: min(count, typed))
        }
        return .holding
    }

    /// False ends the bubble at once: bubbles off, pet hidden/unloaded, or a drag began for any event but pickedUp.
    public func survives(isEnabled: Bool, isPetShown: Bool, isDragging: Bool) -> Bool {
        isEnabled && isPetShown && (!isDragging || event == .pickedUp)
    }
}

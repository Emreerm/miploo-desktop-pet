import Foundation

/// One pet's talk state. `now` is a monotonic time in seconds.
public struct SpeechRules<RNG: RandomNumberGenerator> {
    /// Least time between two of this pet's lines.
    public static var minimumGap: TimeInterval { 20 }
    /// Quiet time after the pet's last line (or after `init`) before an ambient line is due.
    public static var ambientRange: ClosedRange<TimeInterval> { 90...240 }

    private var rng: RNG
    private var lastSpoken: TimeInterval?
    private var lastLine: String?
    private var ambientAt: TimeInterval

    public init(now: TimeInterval, rng: RNG) {
        var rng = rng
        ambientAt = now + TimeInterval.random(in: Self.ambientRange, using: &rng)
        self.rng = rng
    }

    /// The line to say for `event`, or nil (probability, gap, same line twice in a row).
    /// Interactive events ignore the gap; the no-repeat rule holds for every event.
    /// A returned line counts as spoken: it starts the gap and re-arms the ambient timer.
    /// A refused roll changes nothing.
    public mutating func line(for event: SpeechEvent, now: TimeInterval, language: String) -> String? {
        if !event.isInteractive, let lastSpoken, now - lastSpoken < Self.minimumGap { return nil }
        guard Double.random(in: 0..<1, using: &rng) < event.probability else { return nil }
        let pool = SpeechLines.lines(for: event, language: language)
        let fresh = pool.filter { $0 != lastLine }
        guard let line = fresh.randomElement(using: &rng) else { return nil }
        lastSpoken = now
        lastLine = line
        ambientAt = now + TimeInterval.random(in: Self.ambientRange, using: &rng)
        return line
    }

    /// True when the ambient timer has run out and `observation` is idle or sit in routine mode, not dragging.
    public func ambientDue(now: TimeInterval, observation: SpeechObservation) -> Bool {
        guard now >= ambientAt, observation.mode == .routine, !observation.isDragging else { return false }
        return observation.action == .idle || observation.action == .sit
    }
}

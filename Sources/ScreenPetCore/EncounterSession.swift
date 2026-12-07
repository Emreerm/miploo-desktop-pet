import Foundation

/// One greeting between two pets, as a sequence of commands for the app to carry out.
/// Begin both, wait until both stand facing (or `settleLimit`), the left pet greets, the right pet replies,
/// then both leave, each away from the other. A bubble waits at most `floorWait` for a free floor and is
/// skipped after that or when bubbles are off; the pets still stand facing for `quietHold` at least.
/// A side that stops being present ends it at once; nothing outlives `start + maxHold`.
public struct EncounterSession: Equatable, Sendable {
    /// The whole session, from `start`: settling, the greeting and the reply.
    public static let maxHold: TimeInterval = 8
    /// The hold `Command.begin` is carried out with (`engine.beginEncounter(facing:maxHold: engineHold)`):
    /// longer than `maxHold`, so the session always ends first and the pets leave away from each other.
    public static let engineHold: TimeInterval = maxHold + 0.5
    public static let settleLimit: TimeInterval = 1      // wait for both pets to stand facing
    public static let floorWait: TimeInterval = 2        // wait for a free floor before skipping a bubble
    /// Least time the pets stand facing before they leave, measured from when the greeting stage began.
    static let quietHold: TimeInterval = 1.2

    public enum Command: Equatable, Sendable {
        case begin(pet: String, facing: Facing)          // engine.beginEncounter(facing:maxHold: engineHold)
        case say(pet: String, event: SpeechEvent, otherPet: String)   // greeting or greetingReply
        case end(pet: String, leave: Facing)             // engine.endEncounter(leave:)
        case finished(recorded: Bool)                    // session over; record the pair when true
    }

    /// What the app observed about one side this tick.
    public struct Side: Equatable, Sendable {
        public var isPresent: Bool          // controller still shown and its engine reports an encounter
        public var phase: EncounterPhase?   // engine snapshot's encounter phase
        public var isSpeaking: Bool         // this pet's bubble for this session is showing
        public var floorIsFree: Bool        // no other pet holds the speech floor

        public init(isPresent: Bool, phase: EncounterPhase?, isSpeaking: Bool, floorIsFree: Bool) {
            self.isPresent = isPresent
            self.phase = phase
            self.isSpeaking = isSpeaking
            self.floorIsFree = floorIsFree
        }
    }

    /// The left pet greets; the right pet replies.
    private enum Speaker: Equatable, Sendable { case left, right }

    private enum Stage: Equatable, Sendable {
        case starting
        case settling
        /// Waiting for a free floor since `since`.
        case asking(Speaker, since: TimeInterval)
        /// Said; waiting for the bubble to close.
        case speaking(Speaker)
        /// Both bubbles done; waiting out `quietHold`.
        case closing
        case finished(recorded: Bool)
    }

    public let left: String
    public let right: String
    private let start: TimeInterval
    private var stage: Stage = .starting
    /// When the pets were taken as standing and the greeting stage began.
    private var settledAt: TimeInterval?
    /// The greeting bubble was started or skipped: the pair counts as having greeted.
    private var greeted = false
    /// The left pet's greeting was said (not skipped): the right pet replies to it; otherwise it greets.
    private var greetingSaid = false

    public init(left: String, right: String, start: TimeInterval) {
        self.left = left
        self.right = right
        self.start = start
    }

    /// Commands to carry out now, in order. Call once per tick until it returns `.finished`.
    public mutating func step(now: TimeInterval, left: Side, right: Side, bubblesEnabled: Bool) -> [Command] {
        if case .finished(let recorded) = stage { return [.finished(recorded: recorded)] }
        let timedOut = now >= start + Self.maxHold
        if stage == .starting {
            guard !timedOut else { return finish(endLeft: false, endRight: false) }
            stage = .settling
            return [.begin(pet: self.left, facing: .right), .begin(pet: self.right, facing: .left)]
        }
        if timedOut || !left.isPresent || !right.isPresent {
            // A hidden pet is not present but its engine may still hold: end every side still in an encounter.
            return finish(endLeft: left.isPresent || left.phase != nil,
                          endRight: right.isPresent || right.phase != nil)
        }
        return advance(now: now, left: left, right: right, bubblesEnabled: bubblesEnabled)
    }

    /// Moves through as many stages as this tick allows; stops at the first that has to wait or acts.
    private mutating func advance(now: TimeInterval, left: Side, right: Side, bubblesEnabled: Bool) -> [Command] {
        while true {
            switch stage {
            case .starting, .finished:
                return []
            case .settling:
                let standing = left.phase == .facing && right.phase == .facing
                guard standing || now - start >= Self.settleLimit else { return [] }
                settledAt = now
                stage = .asking(.left, since: now)
            case let .asking(speaker, since):
                let side = speaker == .left ? left : right
                if bubblesEnabled, side.floorIsFree {
                    if speaker == .left {
                        greeted = true
                        greetingSaid = true
                    }
                    stage = .speaking(speaker)
                    return [say(speaker)]
                }
                guard !bubblesEnabled || now - since >= Self.floorWait else { return [] }
                if speaker == .left { greeted = true }
                stage = next(after: speaker, now: now)
            case let .speaking(speaker):
                let side = speaker == .left ? left : right
                guard !side.isSpeaking else { return [] }
                stage = next(after: speaker, now: now)
            case .closing:
                guard now - (settledAt ?? start) >= Self.quietHold else { return [] }
                return finish(endLeft: true, endRight: true)
            }
        }
    }

    private func next(after speaker: Speaker, now: TimeInterval) -> Stage {
        speaker == .left ? .asking(.right, since: now) : .closing
    }

    /// The right pet replies to a greeting it heard; after a skipped greeting it greets instead.
    private func say(_ speaker: Speaker) -> Command {
        guard speaker == .right else { return .say(pet: left, event: .greeting, otherPet: right) }
        return .say(pet: right, event: greetingSaid ? .greetingReply : .greeting, otherPet: left)
    }

    /// Ends the given sides, each leaving away from the other, and closes the session.
    private mutating func finish(endLeft: Bool, endRight: Bool) -> [Command] {
        stage = .finished(recorded: greeted)
        var commands: [Command] = []
        if endLeft { commands.append(.end(pet: left, leave: .left)) }
        if endRight { commands.append(.end(pet: right, leave: .right)) }
        commands.append(.finished(recorded: greeted))
        return commands
    }
}

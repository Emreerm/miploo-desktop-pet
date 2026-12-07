import Foundation

/// The first-run tour's steps, in order.
public enum TourStep: Int, CaseIterable, Sendable {
    case hello, petMe, liftMe, dropMe, lookUp, makeYourOwn
}

/// The first-run tour as a sequence of commands for the app to carry out, fed once per tick.
///
/// Each step keeps a sticky bubble on the guide pet and ends when the user does what it asks or when its limit
/// passes, so the tour never waits on the user. Doing what an action step asks earns a cheer and a
/// `cheerPause` before the next step. Time while the user is away is not counted.
///
/// Decisions beyond the plain rules, each chosen so the tour can neither stick nor leave a stale bubble:
/// - Events are read in the order petted, picked up, landed. A pick-up drops a pet seen in the same tick.
/// - Events seen during `.hello` or a cheer pause are kept and applied, in order, as the next step begins:
///   a pet dropped during the lift cheer completes `.dropMe` (cheer, no "drop me" bubble).
///   Only the three action steps react to events; `.lookUp` and `.makeYourOwn` ignore them.
/// - `.landed` during `.liftMe` goes to `.lookUp` without a cheer (the lift itself was not seen).
/// - A step that ends by its limit carries the overshoot into the next stage, so ticks never add up past the
///   limits; so does an action on the tick its step's limit passed. One tick counts at most `maxTick`: after the Mac sleeps (not "away") the tour resumes, not ends.
/// - Ending conditions (skip, guide gone, bubbles off, the card closed) apply even while the user is away.
/// - Nothing is emitted while the user is away, the first call included: the tour starts on return.
/// - Returning from away re-shows the current step; returning during a cheer pause ends the pause at once.
/// - `.makeYourOwn` ends when the card was seen open and is now closed; a card that never opened waits out
///   the limit. Every ending after `openCard` was sent sends `closeCard` (harmless when already closed).
/// - Started with bubbles off, the script only opens the card: guide presence and the bubbles setting are not
///   watched, and it ends on skip, on the card closing after it was seen open, or after the `.makeYourOwn`
///   limit, each with `closeCard`.
public struct TourScript: Equatable, Sendable {
    public enum Command: Equatable, Sendable {
        case show(TourStep)            // put this step's sticky bubble on the guide pet (replaces any tour bubble)
        case cheer(TourStep)           // the user did it: say this step's cheer line once
        case openCard                  // open the card under the paw
        case closeCard
        case finished                  // close the tour bubble; mark the tour seen
    }

    /// What the app observed this tick.
    public struct Input: Equatable, Sendable {
        public var events: Set<SpeechEvent>   // this tick's .petted / .pickedUp / .landed of the guide pet
        public var guideIsPresent: Bool       // guide pet shown and not deleted
        public var bubblesEnabled: Bool
        public var isUserAway: Bool
        public var cardIsOpen: Bool
        public var skipRequested: Bool

        public init(events: Set<SpeechEvent>, guideIsPresent: Bool, bubblesEnabled: Bool,
                    isUserAway: Bool, cardIsOpen: Bool, skipRequested: Bool) {
            self.events = events
            self.guideIsPresent = guideIsPresent
            self.bubblesEnabled = bubblesEnabled
            self.isUserAway = isUserAway
            self.cardIsOpen = cardIsOpen
            self.skipRequested = skipRequested
        }
    }

    public static let limits: [TourStep: TimeInterval] = [
        .hello: 3, .petMe: 20, .liftMe: 20, .dropMe: 20, .lookUp: 2, .makeYourOwn: 120,
    ]
    public static let cheerPause: TimeInterval = 1.5
    /// Most time one tick may count: a Mac asleep is not "away", and its long gap must not run the tour out.
    public static let maxTick: TimeInterval = 1
    /// Slack for comparing summed tick times with a limit.
    private static let epsilon: TimeInterval = 1e-9

    private enum Stage: Equatable, Sendable {
        case notStarted
        /// The step's bubble is up.
        case asking(TourStep)
        /// The step was cheered; the next step waits for the pause.
        case cheering(TourStep)
        /// Started with bubbles off: only the card.
        case cardOnly
        case finished
    }

    /// The step whose bubble or cheer is up (`.makeYourOwn` when only the card shows); nil once finished.
    public private(set) var step: TourStep?
    private let bubblesAtStart: Bool
    private var stage: Stage = .notStarted
    /// Time counted in the current stage, away time excluded.
    private var elapsed: TimeInterval = 0
    /// The last tick's time; the clock starts at `start`.
    private var lastNow: TimeInterval
    private var wasAway = false
    /// The step whose bubble the app shows; nil when it must be shown (again).
    private var shown: TourStep?
    /// Events seen during `.hello` or a cheer pause, for the next step.
    private var pending: [SpeechEvent] = []
    private var cardSeenOpen = false
    /// `openCard` was sent: every ending sends `closeCard`, since the app's open flag may lag.
    private var cardOpened = false

    public init(start: TimeInterval, bubblesEnabled: Bool) {
        self.lastNow = start
        self.bubblesAtStart = bubblesEnabled
        self.step = bubblesEnabled ? .hello : .makeYourOwn
    }

    public var isFinished: Bool { stage == .finished }

    /// Commands to carry out now, in order. Call once per tick until `isFinished`.
    public mutating func step(now: TimeInterval, input: Input) -> [Command] {
        if stage == .finished { return [] }
        if input.cardIsOpen, step == .makeYourOwn, stage != .notStarted { cardSeenOpen = true }
        if shouldEnd(input) { return finish(cardIsOpen: input.cardIsOpen) }

        let delta = min(max(0, now - lastNow), Self.maxTick)
        lastNow = now
        if input.isUserAway {
            wasAway = true
            shown = nil
            return []
        }
        var commands: [Command] = []
        if stage == .notStarted {
            stage = bubblesAtStart ? .asking(.hello) : .cardOnly
            if !bubblesAtStart { openCard(&commands) }
        }
        let returned = wasAway
        wasAway = false
        if returned, case .cheering(let done) = stage {
            enter(after: done, carry: 0, commands: &commands)
        } else if !returned {
            elapsed += delta
        }
        return advance(events: Self.ordered(input.events), cardIsOpen: input.cardIsOpen, commands: commands)
    }

    // MARK: - Moving through the stages

    private func shouldEnd(_ input: Input) -> Bool {
        if input.skipRequested { return true }
        if cardSeenOpen, !input.cardIsOpen { return true }
        guard bubblesAtStart else { return false }
        return !input.guideIsPresent || !input.bubblesEnabled
    }

    /// Applies this tick's events, then every limit that has passed, then shows the step now asked.
    private mutating func advance(events: [SpeechEvent], cardIsOpen: Bool, commands: [Command]) -> [Command] {
        var commands = commands
        apply(events, commands: &commands)
        while let limit = currentLimit, elapsed + Self.epsilon >= limit {
            if stage == .asking(.makeYourOwn) || stage == .cardOnly {
                return commands + finish(cardIsOpen: cardIsOpen)
            }
            expire(carry: elapsed - limit, commands: &commands)
        }
        if case .asking(let asked) = stage, shown != asked {
            shown = asked
            commands.append(.show(asked))
        }
        return commands
    }

    private var currentLimit: TimeInterval? {
        switch stage {
        case .asking(let asked): return Self.limits[asked]
        case .cheering: return Self.cheerPause
        case .cardOnly: return Self.limits[.makeYourOwn]
        case .notStarted, .finished: return nil
        }
    }

    /// Time counted past the current stage's limit: an action on the very tick the limit passed still keeps
    /// the schedule.
    private var overshoot: TimeInterval {
        max(0, elapsed - (currentLimit ?? elapsed))
    }

    /// The current stage's limit passed: moves on, keeping `carry` of the time past the limit.
    private mutating func expire(carry: TimeInterval, commands: inout [Command]) {
        switch stage {
        case .asking(.liftMe): begin(.lookUp, carry: carry)   // never lifted: nothing to drop
        case .asking(.lookUp):
            begin(.makeYourOwn, carry: carry)
            openCard(&commands)
        case .asking(let asked):
            let next = TourStep(rawValue: asked.rawValue + 1) ?? .makeYourOwn
            if asked == .hello {
                enter(next, carry: carry, commands: &commands)
            } else {
                begin(next, carry: carry)
            }
        case .cheering(let done): enter(after: done, carry: carry, commands: &commands)
        case .notStarted, .cardOnly, .finished: break
        }
    }

    /// Ends a cheer pause: the step after `done` begins with the events kept during the pause.
    private mutating func enter(after done: TourStep, carry: TimeInterval, commands: inout [Command]) {
        enter(TourStep(rawValue: done.rawValue + 1) ?? .makeYourOwn, carry: carry, commands: &commands)
    }

    private mutating func enter(_ next: TourStep, carry: TimeInterval, commands: inout [Command]) {
        begin(next, carry: carry)
        let kept = pending
        pending = []
        apply(kept, commands: &commands)
    }

    private mutating func begin(_ next: TourStep, carry: TimeInterval) {
        stage = .asking(next)
        step = next
        elapsed = carry
    }

    /// Reacts to events in order; events after a cheer are kept for the next step.
    private mutating func apply(_ events: [SpeechEvent], commands: inout [Command]) {
        for event in events {
            switch (stage, event) {
            case (.asking(.hello), _), (.cheering, _):
                pending.append(event)
            case (.asking(.petMe), .pickedUp):
                begin(.dropMe, carry: overshoot)      // in the air already: skip the lift
            case (.asking(.petMe), .petted), (.asking(.liftMe), .pickedUp), (.asking(.dropMe), .landed):
                cheer(commands: &commands)
            case (.asking(.liftMe), .landed):
                begin(.lookUp, carry: overshoot)
            default:
                break
            }
        }
    }

    private mutating func cheer(commands: inout [Command]) {
        guard case .asking(let done) = stage else { return }
        let carry = overshoot
        stage = .cheering(done)
        elapsed = carry
        shown = nil
        commands.append(.cheer(done))
    }

    private mutating func openCard(_ commands: inout [Command]) {
        cardOpened = true
        commands.append(.openCard)
    }

    /// Ends the tour; closes the card when it was opened or is seen open.
    private mutating func finish(cardIsOpen: Bool) -> [Command] {
        stage = .finished
        step = nil
        return cardIsOpen || cardOpened ? [.closeCard, .finished] : [.finished]
    }

    /// One tick's tour events in the order they are read; others are dropped. A pick-up in the same tick
    /// drops the pet: the pet is in the air, so the petting no longer counts.
    private static func ordered(_ events: Set<SpeechEvent>) -> [SpeechEvent] {
        let tour = [SpeechEvent.petted, .pickedUp, .landed].filter(events.contains)
        return events.contains(.pickedUp) ? tour.filter { $0 != .petted } : tour
    }
}

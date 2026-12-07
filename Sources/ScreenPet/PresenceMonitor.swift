import CoreGraphics
import Foundation
import ScreenPetCore

/// Whether the user is at the computer and the local hour, sampled at most once a second. It owns no timer:
/// `PetCoordinator` calls `sample(now:)` from the pets' shared tick, so nothing samples while no pet is shown.
/// The time since the last input comes from `CGEventSource.secondsSinceLastEventType`, which needs no permission
/// and watches no events. `--demo-away`/`--demo-back` and `--demo-hour` replace the two sources for verification.
@MainActor
final class PresenceMonitor {
    /// Seconds between two samples.
    static let interval: TimeInterval = 1

    /// One sample: the hour, its day part, whether the user is away and what changed with this sample.
    struct Reading: Equatable {
        let hour: Int
        let isAway: Bool
        let change: PresenceRules.Change

        var dayPart: DayPart { DayPart(hour: hour) }
    }

    private let idleSeconds: () -> TimeInterval
    private let localHour: () -> Int
    private var rules = PresenceRules()
    private var lastSampled: TimeInterval?
    /// The latest reading; before the first sample, the current hour with the user present.
    private(set) var current: Reading

    init(idleSeconds: @escaping () -> TimeInterval, localHour: @escaping () -> Int) {
        self.idleSeconds = idleSeconds
        self.localHour = localHour
        current = Reading(hour: localHour(), isAway: false, change: .none)
    }

    /// The system's sources, or the scripted ones the launch arguments ask for.
    convenience init(demo: PresenceDemo, launchTime: TimeInterval, clock: @escaping () -> TimeInterval) {
        let idle: () -> TimeInterval
        if let away = demo.awayAfter {
            idle = { demo.idleSeconds(sinceLaunch: clock() - launchTime, awayAt: away) }
        } else {
            idle = Self.systemIdleSeconds
        }
        let hour: () -> Int = demo.hour.map { fixed in { fixed } } ?? { Calendar.current.component(.hour, from: Date()) }
        self.init(idleSeconds: idle, localHour: hour)
    }

    /// Samples when a second has passed since the last sample (or `force`); returns the new reading, else nil.
    func sample(now: TimeInterval, force: Bool = false) -> Reading? {
        if !force, let last = lastSampled, now - last < Self.interval, now >= last { return nil }
        lastSampled = now
        let change = rules.update(idleSeconds: idleSeconds())
        current = Reading(hour: localHour(), isAway: rules.isAway, change: change)
        return current
    }

    /// Seconds since the last keyboard, mouse or other input event in this login session; no permission needed.
    private static func systemIdleSeconds() -> TimeInterval {
        guard let anyInput = CGEventType(rawValue: ~0) else { return 0 }
        return CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: anyInput)
    }
}

/// `--demo-away <seconds>`, `--demo-back <seconds>` and `--demo-hour <0-23>`: a scripted presence for verification.
/// The user counts as away from `awayAfter` seconds after launch until `backAfter` (never back without it).
struct PresenceDemo: Equatable {
    var awayAfter: TimeInterval?
    var backAfter: TimeInterval?
    var hour: Int?

    init(awayAfter: Double? = nil, backAfter: Double? = nil, hour: Double? = nil) {
        self.awayAfter = awayAfter.flatMap { $0.isFinite && $0 >= 0 ? $0 : nil }
        self.backAfter = self.awayAfter == nil ? nil : backAfter.flatMap { $0.isFinite && $0 >= 0 ? $0 : nil }
        self.hour = hour.flatMap { $0.isFinite && (0...23).contains($0) && $0.rounded() == $0 ? Int($0) : nil }
    }

    /// Idle seconds as the script has them: none before `awayAt` and once back, the away threshold and more between.
    func idleSeconds(sinceLaunch elapsed: TimeInterval, awayAt away: TimeInterval) -> TimeInterval {
        guard elapsed >= away else { return 0 }
        if let back = backAfter, elapsed >= back { return 0 }
        return PresenceRules.awayAfter + (elapsed - away)
    }
}

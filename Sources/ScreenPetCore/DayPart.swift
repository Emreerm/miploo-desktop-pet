import Foundation

/// Part of the local day: morning 06–11, day 11–18, evening 18–23, night 23–06.
public enum DayPart: String, CaseIterable, Sendable {
    case morning, day, evening, night

    /// `hour` is a local hour 0...23; values outside wrap around the day.
    public init(hour: Int) {
        switch Self.wrapped(hour) {
        case 6..<11: self = .morning
        case 11..<18: self = .day
        case 18..<23: self = .evening
        default: self = .night
        }
    }

    /// Lunch lines are said from 12:00 to 14:00.
    public static func isLunch(hour: Int) -> Bool {
        (12..<14).contains(wrapped(hour))
    }

    /// `hour` in 0...23; the remainder never overflows, even for `Int.min`.
    private static func wrapped(_ hour: Int) -> Int {
        (hour % 24 + 24) % 24
    }
}

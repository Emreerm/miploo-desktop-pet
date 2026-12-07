import Foundation

/// Speed envelope of one moving step, as a fraction of the step's full speed. It rises linearly from
/// `startLevel` to 1 over `rampTime`, holds, and falls to `endLevel` over the last `rampTime`; a level of
/// 1 means no ramp at that end. A step too short for both ramps peaks where they meet, below full speed.
struct SpeedRamp: Equatable {
    static var rampTime: TimeInterval { 0.3 }

    let duration: TimeInterval
    let startLevel: Double
    let endLevel: Double

    init(duration: TimeInterval, startLevel: Double = 0, endLevel: Double = 0) {
        self.duration = duration
        self.startLevel = Self.level(startLevel)
        self.endLevel = Self.level(endLevel)
    }

    private static func level(_ value: Double) -> Double {
        value.isFinite ? min(max(value, 0), 1) : 0
    }

    private var isValid: Bool { duration.isFinite && duration > 0 }

    /// Fraction of full speed `t` seconds into the step (`t` clamped to the step).
    func factor(at t: TimeInterval) -> Double {
        guard isValid, t.isFinite else { return 0 }
        let t = min(max(t, 0), duration)
        let rise = startLevel + (1 - startLevel) * t / Self.rampTime
        let fall = endLevel + (1 - endLevel) * (duration - t) / Self.rampTime
        return min(max(min(1, rise, fall), 0), 1)
    }

    /// Distance between `start` and `end` seconds into the step, in seconds of full speed.
    /// Exact, so travel does not depend on how the step is sliced into ticks.
    func distance(from start: TimeInterval, to end: TimeInterval) -> Double {
        guard isValid, start.isFinite, end.isFinite else { return 0 }
        let a = min(max(start, 0), duration)
        let b = min(max(end, 0), duration)
        guard b > a else { return 0 }
        // The factor is linear between its corners, so the trapezoid rule is exact on each piece.
        let points = ([a, b] + corners.filter { $0 > a && $0 < b }).sorted()
        return zip(points, points.dropFirst()).reduce(0) { sum, piece in
            sum + (piece.1 - piece.0) * (factor(at: piece.0) + factor(at: piece.1)) / 2
        }
    }

    /// Distance covered in `dt` seconds when the speed is capped so the pet can still stop within `room`
    /// points, braking as hard as the ramp does (full speed lost over `rampTime`). The cap at distance d is
    /// sqrt(2 * a * d); braking at a constant `a` reaches the edge exactly, in finite time.
    static func brakingDistance(room: Double, fullSpeed: Double, dt: TimeInterval) -> Double {
        guard room > 0, fullSpeed > 0, dt > 0 else { return 0 }
        let deceleration = fullSpeed / rampTime
        let cap = (2 * deceleration * room).squareRoot()
        let stopTime = cap / deceleration
        guard dt < stopTime else { return room }
        return min(cap * dt - deceleration * dt * dt / 2, room)
    }

    /// Times where the factor changes slope: the ends of the ramps and where the two ramps meet.
    private var corners: [TimeInterval] {
        let ramp = Self.rampTime
        let riseSlope = (1 - startLevel) / ramp
        let fallSlope = (1 - endLevel) / ramp
        var result = [ramp, duration - ramp]
        if riseSlope + fallSlope > 0 {
            result.append((endLevel - startLevel + fallSlope * duration) / (riseSlope + fallSlope))
        }
        return result
    }
}

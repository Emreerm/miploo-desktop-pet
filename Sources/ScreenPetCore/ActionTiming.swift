import Foundation

/// How an imported action animates.
public struct ActionTiming: Equatable, Sendable {
    public var frameCount: Int
    public var fps: Double

    public init(frameCount: Int, fps: Double) {
        self.frameCount = frameCount
        self.fps = fps
    }
}

/// Frame to draw `elapsed` seconds into an action. Loops, or holds the last frame when not looping.
public func frameIndex(elapsed: TimeInterval, timing: ActionTiming, loops: Bool) -> Int {
    guard timing.frameCount > 0, timing.fps > 0, timing.fps.isFinite,
          elapsed.isFinite, elapsed > 0 else { return 0 }
    let count = Double(timing.frameCount)
    let raw = (elapsed * timing.fps).rounded(.down)
    guard raw.isFinite else { return loops ? 0 : timing.frameCount - 1 }
    if loops {
        return Int(raw.truncatingRemainder(dividingBy: count))
    }
    return Int(min(raw, count - 1))
}

/// `drawn` seconds rounded up to whole `cycle`s, so a looping animation ends at the end of a cycle.
/// Keeps `drawn` when the rounding is not finite or one cycle is longer than `maximum` (a hand-edited
/// timing with an absurd fps), so the step never stretches past `maximum` plus one cycle or freezes the pet.
func wholeCycleLength(_ drawn: TimeInterval, cycle: TimeInterval, maximum: TimeInterval) -> TimeInterval {
    guard cycle > 0, cycle <= maximum else { return drawn }
    let rounded = (drawn / cycle).rounded(.up) * cycle
    return rounded.isFinite ? rounded : drawn
}

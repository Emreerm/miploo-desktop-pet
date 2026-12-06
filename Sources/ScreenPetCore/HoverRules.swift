/// Whether the cursor counts as hovering the pet this tick, as fed to `BehaviorEngine.setHovered`
/// (which owns the 0.4 s dwell and the 0.6 s linger).
///
/// Petting has to be started by the user: the cursor counts only when its own last movement ended on the pet
/// and it has stayed within `restTolerance` of that point since. A pet walking under a cursor that has not
/// moved never counts, and a cursor travelling across the pet restarts the dwell on every movement.
/// Once the pet is petted, being on it is enough, so stroking it keeps the petting going.
public struct HoverRules: Sendable {
    /// Points the cursor may drift from where it came to rest and still count as resting.
    public static let restTolerance: Double = 3

    /// Where the cursor's last movement ended; nil before the first sample.
    private var restX: Double?
    private var restY: Double?
    /// The last movement ended on the pet and the pet has stayed under the cursor since.
    private var cameToRestOnPet = false

    public init() {}

    /// One tick. `onPet` is whether the cursor is over the pet's hover area with no button held;
    /// `isPetted` is whether the engine is petting the pet now.
    public mutating func update(cursorX: Double, cursorY: Double, onPet: Bool, isPetted: Bool) -> Bool {
        guard cursorX.isFinite, cursorY.isFinite else {
            restX = nil
            restY = nil
            cameToRestOnPet = false
            return false
        }
        guard let restX, let restY else {
            // Nothing is known about how the cursor got here, so it counts as parked.
            self.restX = cursorX
            self.restY = cursorY
            cameToRestOnPet = false
            return isPetted && onPet
        }
        let dx = cursorX - restX
        let dy = cursorY - restY
        if (dx * dx + dy * dy).squareRoot() > Self.restTolerance {
            self.restX = cursorX
            self.restY = cursorY
            cameToRestOnPet = onPet
            return isPetted && onPet
        }
        if !onPet {
            cameToRestOnPet = false
        }
        return onPet && (cameToRestOnPet || isPetted)
    }
}

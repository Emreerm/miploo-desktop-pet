import Foundation

/// Pure decisions behind dragging and dropping the pet, in points.
public enum DragRules {
    /// Cursor travel from the mouse-down point that turns a click into a drag.
    public static let dragThreshold: Double = 3
    /// A release with the feet less than this above the floor counts as on the floor.
    public static let dropDeadZone: Double = 1

    /// True once the cursor moved at least `dragThreshold` from the mouse-down point.
    public static func passesThreshold(dx: Double, dy: Double) -> Bool {
        let distance = (dx * dx + dy * dy).squareRoot()
        return distance.isFinite && distance >= dragThreshold
    }

    /// Height to drop from when released with the feet at `feetY` over a floor at `floorY`.
    /// Not finite, below the floor or inside the dead zone gives 0.
    public static func dropHeight(feetY: Double, floorY: Double) -> Double {
        let height = feetY - floorY
        guard height.isFinite, height >= dropDeadZone else { return 0 }
        return height
    }

    /// `--demo-drop` height, at most the screen's height.
    public static func demoDropHeight(_ requested: Double, screenHeight: Double) -> Double {
        min(requested, screenHeight)
    }
}

import Foundation

/// Fits a window's content height to the screen it opens on.
public enum WindowFit {
    /// Space kept free between the window and the edges of the screen's visible area.
    public static let screenMargin = 16.0

    /// `ideal` when it fits in `visibleHeight` below the title bar with `screenMargin` to spare; otherwise what
    /// does fit, but never less than `minimum`. An unknown or invalid screen height keeps `ideal`.
    public static func contentHeight(ideal: Double, minimum: Double, visibleHeight: Double?,
                                     titleBarHeight: Double) -> Double {
        guard let visibleHeight, visibleHeight.isFinite else { return ideal }
        let available = visibleHeight - max(titleBarHeight, 0) - screenMargin
        return max(min(ideal, available), min(minimum, ideal))
    }
}

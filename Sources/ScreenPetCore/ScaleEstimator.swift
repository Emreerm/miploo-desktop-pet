import Foundation

/// Suggests a per-action draw scale so every action appears at a size consistent with `walk`.
public enum ScaleEstimator {
    /// `walkMedianContentHeight / actionMedianContentHeight * ratio(action)`.
    /// Returns 1.0 for `walk` itself, for `fall` (its spread pose has no stable height to match),
    /// and whenever either set of frames has no opaque content.
    public static func suggestedScale(for action: PetAction, frames: [RGBAImage], walkFrames: [RGBAImage]?) -> Double {
        guard action != .walk, action != .fall,
              let walkFrames,
              let walkHeight = medianContentHeight(walkFrames),
              let actionHeight = medianContentHeight(frames)
        else {
            return 1.0
        }
        return walkHeight / actionHeight * ratio(for: action)
    }

    /// The scale actually stored for an action. Walk is pinned to 1.0: it defines the pet's size,
    /// and overall size belongs to the Pet Size setting.
    public static func effectiveScale(for action: PetAction, requested: Double) -> Double {
        action == .walk ? 1.0 : requested
    }

    private static func ratio(for action: PetAction) -> Double {
        switch action {
        case .idle, .walk, .fall: return 1.0
        case .run: return 0.95
        case .stretch: return 0.9
        case .sit, .petted: return 1.15
        case .sleep: return 0.55
        }
    }

    /// Median opaque-bounds height across frames, ignoring fully transparent frames; nil when none have content.
    private static func medianContentHeight(_ frames: [RGBAImage]) -> Double? {
        let heights = frames.compactMap { $0.opaqueBounds()?.height }.filter { $0 > 0 }.sorted()
        guard !heights.isEmpty else { return nil }
        let mid = heights.count / 2
        if heights.count.isMultiple(of: 2) {
            return Double(heights[mid - 1] + heights[mid]) / 2
        }
        return Double(heights[mid])
    }
}

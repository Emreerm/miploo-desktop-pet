import Foundation

/// Suggests a per-action draw scale so every action appears at a size consistent with `walk`.
public enum ScaleEstimator {
    /// `walkMedianContentHeight / actionMedianContentHeight * ratio(action)`. Fall is matched by area instead,
    /// `sqrt(walkMedianContentArea / fallMedianContentArea)`, because its spread pose has no height
    /// comparable to walking. Returns 1.0 for `walk` itself and whenever either set of frames has no opaque content.
    public static func suggestedScale(for action: PetAction, frames: [RGBAImage], walkFrames: [RGBAImage]?) -> Double {
        guard action != .walk, let walkFrames else { return 1.0 }
        if action == .fall {
            guard let walkArea = median(walkFrames, \.area), let fallArea = median(frames, \.area) else { return 1.0 }
            return (walkArea / fallArea).squareRoot()
        }
        guard let walkHeight = median(walkFrames, \.height), let actionHeight = median(frames, \.height) else {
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

    /// Median of `measure` over the frames' opaque bounds, ignoring fully transparent frames; nil when none have content.
    private static func median(_ frames: [RGBAImage], _ measure: KeyPath<PixelRect, Int>) -> Double? {
        let values = frames.compactMap { $0.opaqueBounds()?[keyPath: measure] }.filter { $0 > 0 }.sorted()
        guard !values.isEmpty else { return nil }
        let mid = values.count / 2
        if values.count.isMultiple(of: 2) {
            return (Double(values[mid - 1]) + Double(values[mid])) / 2
        }
        return Double(values[mid])
    }
}

private extension PixelRect {
    var area: Int { width * height }
}

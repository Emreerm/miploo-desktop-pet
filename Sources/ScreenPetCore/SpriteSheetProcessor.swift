/// The aligned frames cut from one sprite sheet.
public struct ProcessedSheet: Sendable {
    public let frames: [RGBAImage]
    /// Number of frames found by column-run detection, before any hint override.
    public let detectedCount: Int
    /// True when the frame count hint disagreed with detection and the sheet was split into equal cells.
    public let usedEqualSplit: Bool
}

public enum SpriteSheetError: Error, Equatable {
    /// Too little of the image is magenta or transparent background for it to be a sprite sheet.
    case noBackground
    /// No frame with opaque content was found.
    case noFrames
    /// A grid sheet had a different number of row bands than actions to assign.
    case rowCountMismatch(found: Int, expected: Int)
}

/// The whole sheet pipeline: key out the background, find frames, align them.
public enum SpriteSheetProcessor {
    /// The smallest share of keyed-out pixels for an image to count as a sprite sheet.
    /// A real sheet is mostly background (the ChatGPT fixture is about 92%, the synthetic test
    /// sheets about 52%); a photo with a few magenta-ish pixels is far below this.
    static let minimumBackgroundShare = 0.25

    public static func process(
        _ source: RGBAImage, frameCountHint: Int? = nil, keying: KeyingOptions = .init()
    ) throws -> ProcessedSheet {
        try process(keyed: ChromaKey.removeBackground(source, options: keying), frameCountHint: frameCountHint)
    }

    /// The pipeline after keying, for callers that already keyed the image.
    public static func process(keyed: RGBAImage, frameCountHint: Int?) throws(SpriteSheetError) -> ProcessedSheet {
        try requireBackground(keyed)

        let detected = FrameSlicer.detectFrames(in: keyed)
        let useEqualSplit = frameCountHint.map { $0 != detected.count } ?? false
        let rects = useEqualSplit
            ? FrameSlicer.equalCells(in: keyed, count: frameCountHint ?? 0)
            : detected
        let frames = FrameSlicer.align(keyed, rects: rects)
        guard !frames.isEmpty else { throw .noFrames }

        return ProcessedSheet(frames: frames, detectedCount: detected.count, usedEqualSplit: useEqualSplit)
    }

    /// Throws `.noBackground` unless enough of the keyed image is background for it to be a sprite sheet.
    static func requireBackground(_ keyed: RGBAImage) throws(SpriteSheetError) {
        guard backgroundShare(keyed) >= minimumBackgroundShare else { throw .noBackground }
    }

    /// Fraction of pixels that keying made fully transparent; 0 for an empty image.
    static func backgroundShare(_ keyed: RGBAImage) -> Double {
        let total = keyed.pixels.count / 4
        guard total > 0 else { return 0 }
        let transparent = stride(from: 3, to: keyed.pixels.count, by: 4).reduce(0) { count, index in
            keyed.pixels[index] == 0 ? count + 1 : count
        }
        return Double(transparent) / Double(total)
    }
}

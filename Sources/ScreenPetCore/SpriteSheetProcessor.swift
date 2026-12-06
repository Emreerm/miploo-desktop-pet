/// The aligned frames cut from one sprite sheet.
public struct ProcessedSheet: Sendable {
    public let frames: [RGBAImage]
    /// Number of frames found by column-run detection, before any hint override.
    public let detectedCount: Int
    /// True when the frame count hint disagreed with detection and the sheet was split into equal cells.
    public let usedEqualSplit: Bool
}

public enum SpriteSheetError: Error, Equatable {
    /// Keying removed nothing: the image has no magenta or transparent background.
    case noBackground
    /// No frame with opaque content was found.
    case noFrames
}

/// The whole sheet pipeline: key out the background, find frames, align them.
public enum SpriteSheetProcessor {
    public static func process(
        _ source: RGBAImage, frameCountHint: Int? = nil, keying: KeyingOptions = .init()
    ) throws -> ProcessedSheet {
        let keyed = ChromaKey.removeBackground(source, options: keying)
        guard hasTransparentPixel(keyed) else { throw SpriteSheetError.noBackground }

        let detected = FrameSlicer.detectFrames(in: keyed)
        let useEqualSplit = frameCountHint.map { $0 != detected.count } ?? false
        let rects = useEqualSplit
            ? FrameSlicer.equalCells(in: keyed, count: frameCountHint ?? 0)
            : detected
        let frames = FrameSlicer.align(keyed, rects: rects)
        guard !frames.isEmpty else { throw SpriteSheetError.noFrames }

        return ProcessedSheet(frames: frames, detectedCount: detected.count, usedEqualSplit: useEqualSplit)
    }

    private static func hasTransparentPixel(_ image: RGBAImage) -> Bool {
        stride(from: 3, to: image.pixels.count, by: 4).contains { image.pixels[$0] == 0 }
    }
}

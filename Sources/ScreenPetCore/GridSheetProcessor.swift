/// One row of a grid sprite sheet: the action it holds, its slice of the original image and its frames.
public struct GridRow: Sendable {
    public let action: PetAction
    /// The original (unkeyed) image cropped to this row.
    public let source: RGBAImage
    /// The row's frames, or why this row could not be processed.
    public let result: Result<ProcessedSheet, SpriteSheetError>
}

/// Splits a sprite sheet with one action per row into rows and runs each row through the sheet pipeline.
public enum GridSheetProcessor {
    /// How far a row's crop reaches past its opaque band, above and below.
    static let rowMargin = 2

    /// Number of row bands in the image, after keying out the background.
    public static func rowCount(of source: RGBAImage, keying: KeyingOptions = .init()) -> Int {
        FrameSlicer.detectRows(in: ChromaKey.removeBackground(source, options: keying)).count
    }

    /// Assigns each row band, top to bottom, to the action at the same index of `rows`.
    /// Throws when the whole image is not a sprite sheet or the band count differs from `rows.count`;
    /// a row that fails on its own is reported in its `result` and the others still succeed.
    public static func process(
        _ source: RGBAImage, rows: [PetAction] = PetAction.gridOrder, keying: KeyingOptions = .init()
    ) throws -> [GridRow] {
        try process(source, keyed: ChromaKey.removeBackground(source, options: keying), rows: rows)
    }

    /// `process` for callers that already keyed `source`.
    static func process(_ source: RGBAImage, keyed: RGBAImage, rows: [PetAction]) throws -> [GridRow] {
        precondition(!rows.isEmpty, "grid rows must name at least one action")
        precondition(Set(rows).count == rows.count, "grid rows must not repeat an action")
        try SpriteSheetProcessor.requireBackground(keyed)

        let occupied = FrameSlicer.occupiedRows(keyed)
        let bands = FrameSlicer.detectRows(in: keyed)
        guard bands.count == rows.count else {
            throw SpriteSheetError.rowCountMismatch(found: bands.count, expected: rows.count)
        }
        return rows.indices.map { index in
            let rect = cropRect(around: bands[index], occupied: occupied)
            // Keying is local (a 3 px despill band), and the crop's margin rows are all background,
            // so cropping the keyed sheet equals keying the cropped source: the sheet is keyed once.
            let result = Result { () throws(SpriteSheetError) -> ProcessedSheet in
                try SpriteSheetProcessor.process(
                    keyed: keyed.cropped(to: rect), frameCountHint: PetAction.gridFrameCount
                )
            }
            return GridRow(action: rows[index], source: source.cropped(to: rect), result: result)
        }
    }

    /// The band extended by up to `rowMargin` px above and below, only over pixel rows without any
    /// opaque pixel: the margin stops at the image edge, a neighboring band or a dropped speck.
    private static func cropRect(around band: PixelRect, occupied: [Bool]) -> PixelRect {
        var top = band.y
        while top > max(0, band.y - rowMargin), !occupied[top - 1] {
            top -= 1
        }
        var bottom = band.y + band.height
        while bottom < min(occupied.count, band.y + band.height + rowMargin), !occupied[bottom] {
            bottom += 1
        }
        return PixelRect(x: band.x, y: top, width: band.width, height: bottom - top)
    }
}

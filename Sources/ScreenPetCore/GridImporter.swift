/// Why one row of a grid sheet was not saved.
public enum GridSkipReason: Equatable, Sendable {
    /// The row could not be cut into frames.
    case unreadableRow(SpriteSheetError)
    /// Fewer than `PetStore.minimumKeptFrames` frames would stay visible.
    case tooFewFrames
    /// Writing the action to the store failed.
    case saveFailed
}

public struct GridSkip: Equatable, Sendable {
    public let action: PetAction
    public let reason: GridSkipReason

    public init(action: PetAction, reason: GridSkipReason) {
        self.action = action
        self.reason = reason
    }
}

/// What one grid save did, in row order.
public struct GridSaveOutcome: Equatable, Sendable {
    public let saved: [PetAction]
    public let skipped: [GridSkip]
}

/// Saves the rows of a grid sheet the way `screenpet-cli import-sheet` does: each action at scale 1.0
/// with frame-count hint `PetAction.gridFrameCount` and its row crop as the source.
public enum GridImporter {
    /// Why `row` would not be saved with `excluded` left out; nil when it can be.
    public static func skipReason(for row: GridRow, excluded: Set<Int>) -> GridSkipReason? {
        switch row.result {
        case .failure(let error):
            return .unreadableRow(error)
        case .success(let sheet):
            return PetStore.keepsEnoughFrames(frameCount: sheet.frames.count, excluded: excluded) ? nil : .tooFewFrames
        }
    }

    /// Saves one row: scale 1.0, hint `PetAction.gridFrameCount`, the row crop as source.
    /// Throws the row's `SpriteSheetError` when it failed, `PetStoreError.tooFewFrames` when fewer than
    /// `PetStore.minimumKeptFrames` stay visible, or the store's error when writing fails.
    public static func saveRow(_ row: GridRow, excluded: Set<Int>, to store: PetStore) throws {
        let sheet = try row.result.get()
        try store.saveAction(row.action, source: row.source, frames: sheet.frames, excluded: excluded,
                             scale: 1.0, frameCountHint: PetAction.gridFrameCount)
    }

    /// Saves every row that can be saved; a skipped row leaves its stored action untouched.
    /// Does not post the change notification: the caller posts it once when anything was saved.
    public static func save(_ rows: [GridRow], excluded: [PetAction: Set<Int>], to store: PetStore) -> GridSaveOutcome {
        var saved: [PetAction] = []
        var skipped: [GridSkip] = []
        for row in rows {
            let rowExcluded = excluded[row.action] ?? []
            if let reason = skipReason(for: row, excluded: rowExcluded) {
                skipped.append(GridSkip(action: row.action, reason: reason))
                continue
            }
            do {
                try saveRow(row, excluded: rowExcluded, to: store)
                saved.append(row.action)
            } catch {
                skipped.append(GridSkip(action: row.action, reason: .saveFailed))
            }
        }
        return GridSaveOutcome(saved: saved, skipped: skipped)
    }
}

/// A dropped sprite sheet, routed by its number of row bands: one band is a single action,
/// `rows.count` bands are a grid sheet, anything else is a `rowCountMismatch`.
public enum ImportedSheet: Sendable {
    case single(ProcessedSheet)
    case grid([GridRow])

    /// Keys the background once and runs the matching pipeline. Throws `noBackground` first for an image
    /// that is not a sprite sheet, so a photo is never reported as a row-count mismatch.
    public static func process(_ source: RGBAImage, rows: [PetAction] = PetAction.gridOrder) throws -> ImportedSheet {
        let keyed = ChromaKey.removeBackground(source)
        try SpriteSheetProcessor.requireBackground(keyed)
        let found = FrameSlicer.detectRows(in: keyed).count
        if found <= 1 {
            return .single(try SpriteSheetProcessor.process(keyed: keyed, frameCountHint: nil))
        }
        guard found == rows.count else {
            throw SpriteSheetError.rowCountMismatch(found: found, expected: rows.count)
        }
        return .grid(try GridSheetProcessor.process(source, keyed: keyed, rows: rows))
    }
}

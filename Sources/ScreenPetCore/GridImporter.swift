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

/// What one grid save did: `saved` and `skipped` in row order, `kept` in action order.
public struct GridSaveOutcome: Equatable, Sendable {
    public let saved: [PetAction]
    public let skipped: [GridSkip]
    /// Actions stored before this save that it did not replace; they stay in use.
    public let kept: [PetAction]

    public init(saved: [PetAction], skipped: [GridSkip], kept: [PetAction] = []) {
        self.saved = saved
        self.skipped = skipped
        self.kept = kept
    }
}

/// Saves the rows of a grid sheet, for `screenpet-cli import-sheet` and the import window alike: each action
/// with frame-count hint `PetAction.gridFrameCount` and its row crop as the source, at the size it was drawn
/// (scale 1.0) when the walk drawn with it is saved too.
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

    /// Saves one row at `scale` with hint `PetAction.gridFrameCount` and the row crop as source.
    /// Throws the row's `SpriteSheetError` when it failed, `PetStoreError.tooFewFrames` when fewer than
    /// `PetStore.minimumKeptFrames` stay visible, or the store's error when writing fails.
    /// With `encoded`, the row's PNG bytes were made beforehand (`encode`) and are only written here.
    public static func saveRow(_ row: GridRow, excluded: Set<Int>, scale: Double = 1.0, to store: PetStore,
                               encoded: PetStore.EncodedFrames? = nil) throws {
        let sheet = try row.result.get()
        if let encoded {
            try store.saveAction(row.action, encoded: encoded, excluded: excluded, scale: scale,
                                 frameCountHint: PetAction.gridFrameCount)
        } else {
            try store.saveAction(row.action, source: row.source, frames: sheet.frames, excluded: excluded,
                                 scale: scale, frameCountHint: PetAction.gridFrameCount)
        }
    }

    /// The slow parts of `save`, done ahead so they run before a lock is taken: every row's PNG bytes, the
    /// stored walk, and the re-estimated scale of each stored action against the new walk. A row that fails to
    /// encode is left out (`save` encodes it itself); an action stored after this ran is estimated by `save`.
    public static func prepare(_ rows: [GridRow], excluded: [PetAction: Set<Int>],
                               store: PetStore) -> GridSavePreparation {
        var encoded: [PetAction: PetStore.EncodedFrames] = [:]
        let saveable = rows.filter { skipReason(for: $0, excluded: excluded[$0.action] ?? []) == nil }
        for row in saveable {
            guard case .success(let sheet) = row.result,
                  let frames = try? PetStore.encode(source: row.source, frames: sheet.frames) else { continue }
            encoded[row.action] = frames
        }
        var keptScales: [PetAction: Double] = [:]
        if let walkRow = saveable.first(where: { $0.action == .walk }) {
            let newWalk = visibleFrames(walkRow, excluded: excluded[.walk] ?? [])
            let saving = Set(saveable.map(\.action))
            for action in storedActions(in: store) where action != .walk && !saving.contains(action) {
                guard let frames = nonEmpty(try? store.loadFrames(action)) else { continue }
                keptScales[action] = ScaleEstimator.suggestedScale(for: action, frames: frames, walkFrames: newWalk)
            }
        }
        return GridSavePreparation(encoded: encoded, storedWalk: nonEmpty(try? store.loadFrames(.walk)),
                                   keptScales: keptScales)
    }

    /// Saves every row that can be saved, walk first. Actions stored before and not saved now are kept, never
    /// deleted, and reported in `kept`. Sizes stay consistent with the walk in use afterwards:
    /// - walk saved now: the other saved rows are stored at 1.0, and every kept action is re-estimated
    ///   (`ScaleEstimator.suggestedScale`) against the new walk's visible frames;
    /// - walk not saved now but stored before: the saved rows are estimated against the stored walk;
    /// - no walk at all: 1.0.
    /// `onSaveError` gets each write error (the row is also reported as `.saveFailed`).
    /// Does not post the change notification: the caller posts it once when anything was saved.
    /// `prepared` (from `prepare`) supplies the encoded rows, the stored walk and the kept actions' new scales,
    /// so only cheap reads and the writes happen here.
    public static func save(_ rows: [GridRow], excluded: [PetAction: Set<Int>], to store: PetStore,
                            prepared: GridSavePreparation? = nil,
                            onSaveError: (PetAction, Error) -> Void = { _, _ in }) -> GridSaveOutcome {
        let storedBefore = storedActions(in: store)
        let storedWalk = prepared.map(\.storedWalk) ?? nonEmpty(try? store.loadFrames(.walk))
        let encoded = prepared?.encoded ?? [:]
        var saved: Set<PetAction> = []
        var skipReasons: [PetAction: GridSkipReason] = [:]
        var newWalk: [RGBAImage]?

        // Walk first, so every other row knows which walk sets the pet's size.
        for row in rows.filter({ $0.action == .walk }) + rows.filter({ $0.action != .walk }) {
            let rowExcluded = excluded[row.action] ?? []
            if let reason = skipReason(for: row, excluded: rowExcluded) {
                skipReasons[row.action] = reason
                continue
            }
            let visible = visibleFrames(row, excluded: rowExcluded)
            let walkInUse = row.action == .walk ? nil : (newWalk == nil ? storedWalk : nil)
            let scale = walkInUse.map {
                ScaleEstimator.suggestedScale(for: row.action, frames: visible, walkFrames: $0)
            } ?? 1.0
            do {
                try saveRow(row, excluded: rowExcluded, scale: scale, to: store, encoded: encoded[row.action])
                saved.insert(row.action)
                if row.action == .walk { newWalk = visible }
            } catch {
                skipReasons[row.action] = .saveFailed
                onSaveError(row.action, error)
            }
        }

        let kept = PetAction.allCases.filter { storedBefore.contains($0) && !saved.contains($0) }
        if let newWalk {
            rescale(kept, against: newWalk, in: store, known: prepared?.keptScales ?? [:])
        }
        return GridSaveOutcome(
            saved: rows.map(\.action).filter { saved.contains($0) },
            skipped: rows.compactMap { row in skipReasons[row.action].map { GridSkip(action: row.action, reason: $0) } },
            kept: kept
        )
    }

    // MARK: - Private

    /// Actions in the manifest; none when it is missing or corrupt (saving then starts a fresh manifest).
    private static func storedActions(in store: PetStore) -> Set<PetAction> {
        guard let manifest = try? store.loadManifest() else { return [] }
        return Set(manifest.actions.keys.compactMap(PetAction.init(rawValue:)))
    }

    private static func visibleFrames(_ row: GridRow, excluded: Set<Int>) -> [RGBAImage] {
        guard case .success(let sheet) = row.result else { return [] }
        return sheet.frames.enumerated().filter { !excluded.contains($0.offset) }.map(\.element)
    }

    /// Re-estimates each kept action against `walk`, using `known` scales worked out beforehand.
    /// An action whose frames cannot be read keeps its scale.
    private static func rescale(_ actions: [PetAction], against walk: [RGBAImage], in store: PetStore,
                                known: [PetAction: Double]) {
        for action in actions where action != .walk {
            if let scale = known[action] {
                try? store.setScale(scale, for: action)
                continue
            }
            guard let frames = nonEmpty(try? store.loadFrames(action)) else { continue }
            let scale = ScaleEstimator.suggestedScale(for: action, frames: frames, walkFrames: walk)
            try? store.setScale(scale, for: action)
        }
    }

    private static func nonEmpty(_ frames: [RGBAImage]?) -> [RGBAImage]? {
        guard let frames, !frames.isEmpty else { return nil }
        return frames
    }
}

/// What `GridImporter.prepare` worked out ahead of a save.
public struct GridSavePreparation: Sendable {
    public let encoded: [PetAction: PetStore.EncodedFrames]
    let storedWalk: [RGBAImage]?
    let keptScales: [PetAction: Double]
}

/// A dropped sprite sheet, routed by its number of row bands: one band is a single action,
/// `rows.count` bands are a grid sheet, anything else is a `rowCountMismatch`.
public enum ImportedSheet: Sendable {
    case single(ProcessedSheet)
    case grid([GridRow])

    /// Keys the background once and runs the matching pipeline. Throws `noBackground` first for an image
    /// that is not a sprite sheet, so a photo is never reported as a row-count mismatch.
    /// `frameCountHint` applies to a single-action sheet only; grid rows always use `PetAction.gridFrameCount`.
    public static func process(_ source: RGBAImage, rows: [PetAction] = PetAction.gridOrder,
                               frameCountHint: Int? = nil) throws -> ImportedSheet {
        let keyed = ChromaKey.removeBackground(source)
        try SpriteSheetProcessor.requireBackground(keyed)
        let found = FrameSlicer.detectRows(in: keyed).count
        if found <= 1 {
            return .single(try SpriteSheetProcessor.process(keyed: keyed, frameCountHint: frameCountHint))
        }
        guard found == rows.count else {
            throw SpriteSheetError.rowCountMismatch(found: found, expected: rows.count)
        }
        return .grid(try GridSheetProcessor.process(source, keyed: keyed, rows: rows))
    }
}

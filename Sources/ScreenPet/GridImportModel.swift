import CoreGraphics
import Foundation
import ScreenPetCore

/// What a file turned into: one action's frames, or every row of a grid sheet.
enum LoadedSheet: Sendable {
    case single(RGBAImage, ProcessedSheet)
    case grid(RGBAImage, [GridRow])

    enum Failure: Error {
        case unreadable
    }

    /// Reads `url` and lets Core route it (`ImportedSheet`): one row is a single action, eight rows a grid.
    /// Slow; run it off the main thread.
    static func load(_ url: URL) throws -> LoadedSheet {
        let image: RGBAImage
        do {
            image = try RGBAImage(contentsOf: url)
        } catch {
            throw Failure.unreadable
        }
        switch try ImportedSheet.process(image) {
        case .single(let sheet): return .single(image, sheet)
        case .grid(let rows): return .grid(image, rows)
        }
    }
}

/// A grid sheet in the import window: every row's frames and which of them the user left out.
struct GridImportState {
    let rows: [GridRow]
    private(set) var excluded: [PetAction: Set<Int>] = [:]
    private let thumbnails: [PetAction: [CGImage?]]
    /// The original crop of each row that could not be cut into frames, shown beside the reason.
    private let failedRowImages: [PetAction: CGImage]

    init(rows: [GridRow]) {
        self.rows = rows
        var thumbnails: [PetAction: [CGImage?]] = [:]
        var failedRowImages: [PetAction: CGImage] = [:]
        for row in rows {
            switch row.result {
            case .success(let sheet): thumbnails[row.action] = sheet.frames.map { $0.makeCGImage() }
            case .failure: failedRowImages[row.action] = row.source.makeCGImage()
            }
        }
        self.thumbnails = thumbnails
        self.failedRowImages = failedRowImages
    }

    func row(_ action: PetAction) -> GridRow? {
        rows.first { $0.action == action }
    }

    /// 1-based position of `action` in the sheet, top to bottom.
    func position(of action: PetAction) -> Int? {
        rows.firstIndex { $0.action == action }.map { $0 + 1 }
    }

    func sheet(_ action: PetAction) -> ProcessedSheet? {
        guard case .success(let sheet) = row(action)?.result else { return nil }
        return sheet
    }

    func thumbnails(_ action: PetAction) -> [CGImage?] {
        thumbnails[action] ?? []
    }

    func excluded(_ action: PetAction) -> Set<Int> {
        excluded[action] ?? []
    }

    /// Every row's left-out frames, for `UnsavedChanges`.
    var allExcluded: [PetAction: Set<Int>] { excluded }

    func keptCount(_ action: PetAction) -> Int {
        (sheet(action)?.frames.count ?? 0) - excluded(action).count
    }

    /// Frames still in the animation, for the review tiles.
    func keptThumbnails(_ action: PetAction) -> [CGImage] {
        let images = thumbnails(action)
        return images.indices.filter { !excluded(action).contains($0) }.compactMap { images[$0] }
    }

    func failedRowImage(_ action: PetAction) -> CGImage? {
        failedRowImages[action]
    }

    /// Why Save would skip `action`; nil when it would be saved.
    func skipReason(_ action: PetAction) -> GridSkipReason? {
        row(action).flatMap { GridImporter.skipReason(for: $0, excluded: excluded($0.action)) }
    }

    var canSaveAny: Bool {
        rows.contains { GridImporter.skipReason(for: $0, excluded: excluded($0.action)) == nil }
    }

    mutating func toggle(_ action: PetAction, frame index: Int) {
        guard thumbnails(action).indices.contains(index) else { return }
        var set = excluded(action)
        if set.contains(index) { set.remove(index) } else { set.insert(index) }
        excluded[action] = set
    }

    /// The slow part of Save (encoding, scale estimates); done before the library lock is taken.
    func prepare(for store: PetStore) -> GridSavePreparation {
        GridImporter.prepare(rows, excluded: excluded, store: store)
    }

    func save(to store: PetStore, prepared: GridSavePreparation) -> GridSaveOutcome {
        GridImporter.save(rows, excluded: excluded, to: store, prepared: prepared)
    }
}

extension GridSkipReason {
    var messageKey: L10n.Key {
        switch self {
        case .unreadableRow(.noBackground): return .importGridReasonNoBackground
        case .unreadableRow(.noFrames): return .importGridReasonNoFrames
        case .unreadableRow(.rowCountMismatch): return .importGridReasonUnreadable
        case .tooFewFrames: return .importGridReasonTooFew
        case .saveFailed: return .importGridReasonSaveFailed
        }
    }
}

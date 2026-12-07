import CoreGraphics
import Foundation
import ScreenPetCore

/// State of the import window: the sheet being imported, which frames are kept, and its scale.
/// A sheet with several rows switches to grid mode: `grid` holds every row and `action` picks the row shown.
@MainActor
final class ImportModel: ObservableObject {
    static let scaleRange: ClosedRange<Double> = 0.3...2.0
    static let frameCountRange: ClosedRange<Int> = 1...24

    enum SaveResult: Equatable {
        case saved, savedNeedsWalk
    }

    enum ImportError: Error {
        case nothingToSave
    }

    @Published var action: PetAction = .walk {
        didSet { if action != oldValue { actionChanged() } }
    }
    @Published var frames: [RGBAImage] = [] {
        didSet {
            thumbnails = frames.map { $0.makeCGImage() }
            frameMetrics = SpriteMetrics(frames)
        }
    }
    @Published var excluded: Set<Int> = []
    @Published var scale: Double = 1
    @Published var frameCountHint: Int?
    @Published var errorMessage: LocalizedText?
    @Published var detectedCount = 0

    @Published private(set) var thumbnails: [CGImage?] = []
    @Published private(set) var isProcessing = false
    /// The file name, or "Saved sheet" in the language current when shown.
    @Published private(set) var sourceName: LocalizedText?
    @Published private(set) var sourceImage: CGImage?
    @Published private(set) var importedActions: Set<PetAction> = []
    @Published private(set) var frameMetrics: SpriteMetrics?
    /// First kept walk frame, drawn behind other actions so their size can be matched.
    @Published private(set) var walkReference: CGImage?
    @Published private(set) var walkMetrics: SpriteMetrics?
    @Published private(set) var lastSave: SaveResult?
    @Published private(set) var grid: GridImportState?
    @Published private(set) var lastGridSave: GridSaveOutcome?

    /// Runs a write into the pet's store once the library confirms the pet still exists; throws when it does not.
    typealias GuardedWrite = (_ write: () throws -> Void) throws -> Void

    private let store: PetStore
    private let guardedWrite: GuardedWrite
    private var source: RGBAImage?
    private var walkFrames: [RGBAImage]?
    /// True when the frames came from a file dropped in this window rather than from the store.
    private var hasPendingFile = false
    /// Where the sheet shown came from, for the count notice. A re-split of a stored sheet counts as fresh.
    private var sheetOrigin: FrameCountNotice.Origin = .fresh
    /// Bumped on every load, so a slow pipeline run cannot overwrite a newer one.
    private var generation = 0
    /// The sheet on screen came from a file or a re-split and has not been saved since.
    private var sheetIsUnsaved = false
    /// Frames left out as last stored or saved, per action, for `unsavedChanges`.
    private var savedMarks: [PetAction: Set<Int>] = [:]
    /// The effective scale as last stored or saved for the action shown; nil when nothing stored is shown.
    private var savedScale: Double?

    /// `guardedWrite` wraps every save; the window passes the library's check that the pet still exists.
    init(store: PetStore, guardedWrite: @escaping GuardedWrite = { try $0() }) {
        self.store = store
        self.guardedWrite = guardedWrite
        refreshStoreState()
        showStoredAction()
    }

    // MARK: - Derived state

    var keptIndices: [Int] { frames.indices.filter { !excluded.contains($0) } }
    var canSave: Bool {
        if let grid { return !isProcessing && grid.canSaveAny }
        return source != nil && !isProcessing && PetStore.keepsEnoughFrames(frameCount: frames.count, excluded: excluded)
    }
    var hasMismatch: Bool {
        !frames.isEmpty && FrameCountNotice.shows(for: action, detected: detectedCount, origin: sheetOrigin)
    }
    var walkIsImported: Bool { importedActions.contains(.walk) }

    /// What dropping the window's current work would lose; the rule lives in `UnsavedChanges`.
    var unsavedChanges: UnsavedChanges {
        if let grid {
            return UnsavedChanges(hasFreshImage: sheetIsUnsaved || isProcessing, marks: grid.allExcluded,
                                  savedMarks: savedMarks)
        }
        return UnsavedChanges(hasFreshImage: sheetIsUnsaved || isProcessing,
                              marks: source == nil ? [:] : [action: excluded], savedMarks: savedMarks,
                              scale: source == nil ? nil : ScaleEstimator.effectiveScale(for: action, requested: scale),
                              savedScale: savedScale)
    }

    /// Whether picking another action tab would replace what is on screen and lose unsaved work.
    /// A file loaded in this window and a grid sheet stay on screen across tabs.
    var showingAnotherActionNeedsConfirmation: Bool {
        unsavedChanges.needsConfirmationToShowAnotherAction(keepsSheet: grid != nil || hasPendingFile)
    }

    /// Step 1 shows the large drop zone (empty, working or failed) instead of the loaded sheet row.
    var showsDropZone: Bool { sourceImage == nil || isProcessing }
    var suggestedScale: Double { Self.clampScale(ScaleEstimator.suggestedScale(for: action, frames: frames, walkFrames: walkFrames)) }

    /// The count the frame stepper shows: the hint when set, otherwise what was detected.
    var stepperCount: Int {
        get { frameCountHint ?? detectedCount }
        set {
            let clamped = min(max(newValue, Self.frameCountRange.lowerBound), Self.frameCountRange.upperBound)
            guard clamped != stepperCount else { return }
            frameCountHint = clamped
            reprocess()
        }
    }

    // MARK: - Actions

    func toggle(_ index: Int) {
        if grid != nil {
            grid?.toggle(action, frame: index)
            lastGridSave = nil
            return
        }
        guard frames.indices.contains(index) else { return }
        if excluded.contains(index) { excluded.remove(index) } else { excluded.insert(index) }
        lastSave = nil
    }

    func resetScale() {
        scale = suggestedScale
    }

    /// Reads the file and runs the pipeline off the main thread.
    func load(url: URL) {
        sourceName = .verbatim(url.lastPathComponent)
        frameCountHint = nil
        hasPendingFile = true
        sheetOrigin = .fresh
        run { try LoadedSheet.load(url) }
    }

    /// Re-splits the current source after the frame count hint changes.
    func reprocess() {
        guard let source, grid == nil else { return }
        let hint = frameCountHint
        sheetOrigin = .fresh
        run { .single(source, try SpriteSheetProcessor.process(source, frameCountHint: hint)) }
    }

    func save() throws {
        if let grid {
            guard canSave else { throw ImportError.nothingToSave }
            // Encoding is the slow part; it runs before the library lock is taken.
            let prepared = grid.prepare(for: store)
            var outcome: GridSaveOutcome?
            try guardedWrite { outcome = grid.save(to: store, prepared: prepared) }
            guard let outcome else { throw ImportError.nothingToSave }
            if !outcome.saved.isEmpty {
                store.postChanged()
                sheetIsUnsaved = false
                savedMarks = grid.allExcluded
            }
            refreshStoreState()
            lastGridSave = outcome
            return
        }
        guard let source, canSave else { throw ImportError.nothingToSave }
        let (store, action, frames, excluded, hint) = (store, self.action, self.frames, self.excluded, frameCountHint)
        let scale = ScaleEstimator.effectiveScale(for: action, requested: self.scale)
        // Encoding is the slow part; it runs before the library lock is taken.
        let encoded = try PetStore.encode(source: source, frames: frames)
        try guardedWrite {
            try store.saveAction(action, encoded: encoded, excluded: excluded, scale: scale, frameCountHint: hint)
        }
        store.postChanged()
        hasPendingFile = false
        sheetIsUnsaved = false
        savedMarks = [action: excluded]
        savedScale = scale
        refreshStoreState()
        lastSave = walkIsImported ? .saved : .savedNeedsWalk
    }

    // MARK: - Pipeline

    private func run(_ work: @escaping @Sendable () throws -> LoadedSheet) {
        generation += 1
        let current = generation
        isProcessing = true
        errorMessage = nil
        lastSave = nil
        lastGridSave = nil
        Task { [weak self] in
            let result = await Task.detached(priority: .userInitiated) { Result { try work() } }.value
            guard let self, self.generation == current else { return }
            self.isProcessing = false
            self.apply(result)
        }
    }

    private func apply(_ result: Result<LoadedSheet, Error>) {
        switch result {
        case let .success(.single(image, sheet)):
            sheetIsUnsaved = true
            grid = nil
            source = image
            sourceImage = image.makeCGImage()
            detectedCount = sheet.detectedCount
            frames = sheet.frames
            excluded = []
            scale = suggestedScale
        case let .success(.grid(image, rows)):
            // The single-action fields stay empty; `GridImporter.save` picks each row's scale (hint 6).
            frames = []
            excluded = []
            detectedCount = 0
            frameCountHint = nil
            scale = 1
            source = image
            sourceImage = image.makeCGImage()
            grid = GridImportState(rows: rows)
            sheetIsUnsaved = true
            savedMarks = [:]
            savedScale = nil
        case let .failure(error):
            hasPendingFile = false
            clearSheet()
            errorMessage = Self.message(for: error)
        }
    }

    private static func message(for error: Error) -> LocalizedText {
        switch error {
        case SpriteSheetError.noBackground: return .key(.importErrorNoBackground)
        case SpriteSheetError.noFrames: return .key(.importErrorNoFrames)
        case let SpriteSheetError.rowCountMismatch(found, expected):
            return .key(.importErrorRowCount, .int(found), .int(expected))
        default: return .key(.importErrorUnreadable)
        }
    }

    // MARK: - Store

    private func actionChanged() {
        // In grid mode the action only picks which row is shown.
        guard grid == nil else { return }
        lastSave = nil
        if hasPendingFile {
            scale = suggestedScale
        } else {
            showStoredAction()
        }
    }

    private func refreshStoreState() {
        let manifest = try? store.loadManifest()
        importedActions = Set(manifest?.actions.keys.compactMap(PetAction.init(rawValue:)) ?? [])
        let walk = (try? store.loadFrames(.walk)) ?? []
        walkFrames = walk.isEmpty ? nil : walk
        walkReference = walk.first?.makeCGImage()
        walkMetrics = walk.first.flatMap { SpriteMetrics([$0]) }
    }

    /// Shows what is already saved for `action`, so the selection can be changed without re-importing.
    private func showStoredAction() {
        generation += 1
        isProcessing = false
        errorMessage = nil
        guard let entry = (try? store.loadManifest())?.actions[action.rawValue],
              let stored = try? store.loadAllFrames(action), !stored.isEmpty,
              let storedSource = try? store.loadSource(action)
        else {
            clearSheet()
            return
        }
        source = storedSource
        sheetIsUnsaved = false
        sourceImage = storedSource.makeCGImage()
        sourceName = .key(.importStoredSheet)
        frameCountHint = entry.frameCountHint
        // Without a hint the frames are exactly what detection found; with one, detect again off the main thread.
        detectedCount = stored.count
        sheetOrigin = .stored(frameCountHint: entry.frameCountHint)
        if entry.frameCountHint != nil {
            refreshDetectedCount(of: storedSource)
        }
        frames = stored
        excluded = Set(entry.excludedFrames.filter { stored.indices.contains($0) })
        savedMarks = [action: excluded]
        let storedScale = entry.scale.isFinite ? Self.clampScale(entry.scale) : suggestedScale
        scale = ScaleEstimator.effectiveScale(for: action, requested: storedScale)
        savedScale = scale
    }

    private func refreshDetectedCount(of image: RGBAImage) {
        let current = generation
        Task { [weak self] in
            let sheet = await Task.detached(priority: .userInitiated) {
                try? SpriteSheetProcessor.process(image)
            }.value
            guard let self, let sheet, self.generation == current else { return }
            self.detectedCount = sheet.detectedCount
        }
    }

    private func clearSheet() {
        grid = nil
        sheetIsUnsaved = false
        savedMarks = [:]
        savedScale = nil
        sheetOrigin = .fresh
        source = nil
        sourceImage = nil
        sourceName = nil
        frames = []
        excluded = []
        detectedCount = 0
        frameCountHint = nil
        scale = 1
    }

    private static func clampScale(_ value: Double) -> Double {
        min(max(value, scaleRange.lowerBound), scaleRange.upperBound)
    }
}

/// Canvas size of an action's frames and the transparent rows under the lowest opaque pixel.
struct SpriteMetrics: Equatable {
    let width: CGFloat
    let height: CGFloat
    let bottomInset: CGFloat

    /// Nil when there are no frames.
    init?(_ frames: [RGBAImage]) {
        guard let first = frames.first else { return nil }
        width = CGFloat(first.width)
        height = CGFloat(first.height)
        let insets = frames.compactMap { frame in frame.opaqueBounds().map { frame.height - $0.y - $0.height } }
        bottomInset = CGFloat(insets.min() ?? 0)
    }

    /// Height of the visible part above the floor, in pixels.
    var standingHeight: CGFloat { height - bottomInset }
}

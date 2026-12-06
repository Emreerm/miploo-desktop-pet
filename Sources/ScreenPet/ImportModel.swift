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
    @Published var errorMessage: String?
    @Published var detectedCount = 0

    @Published private(set) var thumbnails: [CGImage?] = []
    @Published private(set) var isProcessing = false
    @Published private(set) var sourceName: String?
    @Published private(set) var sourceImage: CGImage?
    @Published private(set) var importedActions: Set<PetAction> = []
    @Published private(set) var frameMetrics: SpriteMetrics?
    /// First kept walk frame, drawn behind other actions so their size can be matched.
    @Published private(set) var walkReference: CGImage?
    @Published private(set) var walkMetrics: SpriteMetrics?
    @Published private(set) var lastSave: SaveResult?
    @Published private(set) var grid: GridImportState?
    @Published private(set) var lastGridSave: GridSaveOutcome?

    private let store: PetStore
    private var source: RGBAImage?
    private var walkFrames: [RGBAImage]?
    /// True when the frames came from a file dropped in this window rather than from the store.
    private var hasPendingFile = false
    /// Where the sheet shown came from, for the count notice. A re-split of a stored sheet counts as fresh.
    private var sheetOrigin: FrameCountNotice.Origin = .fresh
    /// Bumped on every load, so a slow pipeline run cannot overwrite a newer one.
    private var generation = 0

    init(store: PetStore) {
        self.store = store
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
        sourceName = url.lastPathComponent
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
            let outcome = grid.save(to: store)
            if !outcome.saved.isEmpty { store.postChanged() }
            refreshStoreState()
            lastGridSave = outcome
            return
        }
        guard let source, canSave else { throw ImportError.nothingToSave }
        try store.saveAction(action, source: source, frames: frames, excluded: excluded,
                             scale: ScaleEstimator.effectiveScale(for: action, requested: scale),
                             frameCountHint: frameCountHint)
        store.postChanged()
        hasPendingFile = false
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
        case let .failure(error):
            hasPendingFile = false
            clearSheet()
            errorMessage = Self.message(for: error)
        }
    }

    private static func message(for error: Error) -> String {
        switch error {
        case SpriteSheetError.noBackground: return L10n.string(.importErrorNoBackground)
        case SpriteSheetError.noFrames: return L10n.string(.importErrorNoFrames)
        case let SpriteSheetError.rowCountMismatch(found, expected):
            return L10n.format(.importErrorRowCount, found, expected)
        default: return L10n.string(.importErrorUnreadable)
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
        sourceImage = storedSource.makeCGImage()
        sourceName = L10n.string(.importStoredSheet)
        frameCountHint = entry.frameCountHint
        // Without a hint the frames are exactly what detection found; with one, detect again off the main thread.
        detectedCount = stored.count
        sheetOrigin = .stored(frameCountHint: entry.frameCountHint)
        if entry.frameCountHint != nil {
            refreshDetectedCount(of: storedSource)
        }
        frames = stored
        excluded = Set(entry.excludedFrames.filter { stored.indices.contains($0) })
        let storedScale = entry.scale.isFinite ? Self.clampScale(entry.scale) : suggestedScale
        scale = ScaleEstimator.effectiveScale(for: action, requested: storedScale)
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

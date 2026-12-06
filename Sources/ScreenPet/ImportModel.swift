import CoreGraphics
import Foundation
import ScreenPetCore

/// State of the import window: the sheet being imported, which frames are kept, and its scale.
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

    private let store: PetStore
    private var source: RGBAImage?
    private var walkFrames: [RGBAImage]?
    /// True when the frames came from a file dropped in this window rather than from the store.
    private var hasPendingFile = false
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
        source != nil && !isProcessing && PetStore.keepsEnoughFrames(frameCount: frames.count, excluded: excluded)
    }
    var hasMismatch: Bool { !frames.isEmpty && detectedCount != action.expectedFrameCount }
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
        run { () throws -> (RGBAImage, ProcessedSheet) in
            let image: RGBAImage
            do {
                image = try RGBAImage(contentsOf: url)
            } catch {
                throw LoadFailure.unreadable
            }
            return (image, try SpriteSheetProcessor.process(image))
        }
    }

    /// Re-splits the current source after the frame count hint changes.
    func reprocess() {
        guard let source else { return }
        let hint = frameCountHint
        run { () throws -> (RGBAImage, ProcessedSheet) in
            (source, try SpriteSheetProcessor.process(source, frameCountHint: hint))
        }
    }

    func save() throws {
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

    private enum LoadFailure: Error {
        case unreadable
    }

    private func run(_ work: @escaping @Sendable () throws -> (RGBAImage, ProcessedSheet)) {
        generation += 1
        let current = generation
        isProcessing = true
        errorMessage = nil
        lastSave = nil
        Task { [weak self] in
            let result = await Task.detached(priority: .userInitiated) { Result { try work() } }.value
            guard let self, self.generation == current else { return }
            self.isProcessing = false
            self.apply(result)
        }
    }

    private func apply(_ result: Result<(RGBAImage, ProcessedSheet), Error>) {
        switch result {
        case let .success((image, sheet)):
            source = image
            sourceImage = image.makeCGImage()
            detectedCount = sheet.detectedCount
            frames = sheet.frames
            excluded = []
            scale = suggestedScale
        case let .failure(error):
            hasPendingFile = false
            clearSheet()
            errorMessage = L10n.string(Self.messageKey(for: error))
        }
    }

    private static func messageKey(for error: Error) -> L10n.Key {
        switch error {
        case SpriteSheetError.noBackground: return .importErrorNoBackground
        case SpriteSheetError.noFrames: return .importErrorNoFrames
        default: return .importErrorUnreadable
        }
    }

    // MARK: - Store

    private func actionChanged() {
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

import Foundation

public struct ActionManifest: Codable, Equatable, Sendable {
    public var frameCount: Int
    /// 0-based frame indices hidden from playback, sorted ascending.
    public var excludedFrames: [Int]
    public var scale: Double
    public var fps: Double
    public var frameCountHint: Int?

    public init(frameCount: Int, excludedFrames: [Int], scale: Double, fps: Double, frameCountHint: Int?) {
        self.frameCount = frameCount
        self.excludedFrames = excludedFrames
        self.scale = scale
        self.fps = fps
        self.frameCountHint = frameCountHint
    }
}

public struct PetManifest: Codable, Equatable, Sendable {
    public static let currentVersion = 1

    public var version: Int
    /// Keyed by `PetAction.rawValue`.
    public var actions: [String: ActionManifest]

    public init(version: Int = PetManifest.currentVersion, actions: [String: ActionManifest] = [:]) {
        self.version = version
        self.actions = actions
    }
}

public enum PetStoreError: Error, Equatable {
    case corruptManifest
    case missingFrame(String)
    /// Fewer than `PetStore.minimumKeptFrames` frames would stay visible.
    case tooFewFrames
}

/// Stores processed pet frames on disk:
/// `<root>/pet.json`, `<root>/<action>/source.png`, `<root>/<action>/frame-00.png` ...
public final class PetStore {
    public static var defaultRoot: URL {
        let appSupport = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? FileManager.default.homeDirectoryForCurrentUser
                .appendingPathComponent("Library/Application Support", isDirectory: true)
        return appSupport
            .appendingPathComponent("ScreenPet", isDirectory: true)
            .appendingPathComponent("pet", isDirectory: true)
    }

    public static let changedNotification = "com.emreerim.ScreenPet.petChanged"

    /// Every stored action keeps at least this many visible frames; one frame is not an animation.
    public static let minimumKeptFrames = 2

    /// True when `frameCount` frames minus `excluded` leaves at least `minimumKeptFrames`.
    /// Indices outside `0..<frameCount` hide nothing.
    public static func keepsEnoughFrames(frameCount: Int, excluded: Set<Int>) -> Bool {
        let hidden = excluded.filter { (0..<frameCount).contains($0) }.count
        return frameCount - hidden >= minimumKeptFrames
    }

    private let root: URL
    private let fileManager = FileManager.default

    private var manifestURL: URL { root.appendingPathComponent("pet.json") }

    public init(root: URL) {
        self.root = root
    }

    /// Returns an empty manifest when `pet.json` does not exist yet.
    public func loadManifest() throws -> PetManifest {
        guard fileManager.fileExists(atPath: manifestURL.path) else {
            return PetManifest()
        }
        do {
            let data = try Data(contentsOf: manifestURL)
            return try JSONDecoder().decode(PetManifest.self, from: data)
        } catch {
            throw PetStoreError.corruptManifest
        }
    }

    /// Writes the action into a temporary sibling folder and swaps it in,
    /// so a failed save leaves the previous version of the action intact.
    /// A corrupt `pet.json` is replaced by a fresh manifest, so saving again repairs the store.
    /// Throws `tooFewFrames` before writing anything when fewer than `minimumKeptFrames` stay visible.
    /// Walk's scale is always stored as 1.0 (`ScaleEstimator.effectiveScale`), whatever is passed.
    public func saveAction(_ action: PetAction, source: RGBAImage, frames: [RGBAImage],
                           excluded: Set<Int>, scale: Double, frameCountHint: Int?) throws {
        try save(action, frameCount: frames.count, excluded: excluded, scale: scale,
                 frameCountHint: frameCountHint) { staging in
            try source.writePNG(to: staging.appendingPathComponent(Self.sourceName))
            for (index, frame) in frames.enumerated() {
                try frame.writePNG(to: staging.appendingPathComponent(Self.frameName(index)))
            }
        }
    }

    /// The shared save: `writeFiles` fills the staging folder, which is then swapped in.
    private func save(_ action: PetAction, frameCount: Int, excluded: Set<Int>, scale: Double,
                      frameCountHint: Int?, writeFiles: (URL) throws -> Void) throws {
        guard Self.keepsEnoughFrames(frameCount: frameCount, excluded: excluded) else {
            throw PetStoreError.tooFewFrames
        }
        var manifest: PetManifest
        do {
            manifest = try loadManifest()
        } catch PetStoreError.corruptManifest {
            manifest = PetManifest()
        }
        try fileManager.createDirectory(at: root, withIntermediateDirectories: true)

        let staging = root.appendingPathComponent(".\(action.rawValue)-\(UUID().uuidString)", isDirectory: true)
        try fileManager.createDirectory(at: staging, withIntermediateDirectories: false)
        do {
            try writeFiles(staging)
            try swapIn(staging, at: folder(for: action))
        } catch {
            try? fileManager.removeItem(at: staging)
            throw error
        }

        manifest.actions[action.rawValue] = ActionManifest(
            frameCount: frameCount,
            excludedFrames: excluded.sorted(),
            scale: ScaleEstimator.effectiveScale(for: action, requested: scale),
            fps: action.defaultFPS,
            frameCountHint: frameCountHint
        )
        try writeManifest(manifest)
    }

    /// PNG bytes of one action, encoded ahead of a save so the slow part can run before a lock is taken.
    public struct EncodedFrames: Sendable {
        public let source: Data
        public let frames: [Data]
        public var frameCount: Int { frames.count }
    }

    /// Encodes the source and every frame as PNG. Slow; run it before taking any lock.
    public static func encode(source: RGBAImage, frames: [RGBAImage]) throws -> EncodedFrames {
        EncodedFrames(source: try source.pngData(), frames: try frames.map { try $0.pngData() })
    }

    /// `saveAction` with frames already encoded: writes the bytes, swaps the folder in and updates the manifest.
    public func saveAction(_ action: PetAction, encoded: EncodedFrames, excluded: Set<Int>, scale: Double,
                           frameCountHint: Int?) throws {
        try save(action, frameCount: encoded.frameCount, excluded: excluded, scale: scale,
                 frameCountHint: frameCountHint) { staging in
            try encoded.source.write(to: staging.appendingPathComponent(Self.sourceName))
            for (index, data) in encoded.frames.enumerated() {
                try data.write(to: staging.appendingPathComponent(Self.frameName(index)))
            }
        }
    }

    /// Rewrites only the stored scale of `action` (walk stays 1.0); does nothing when it was never saved.
    public func setScale(_ scale: Double, for action: PetAction) throws {
        var manifest = try loadManifest()
        guard var entry = manifest.actions[action.rawValue] else { return }
        entry.scale = ScaleEstimator.effectiveScale(for: action, requested: scale)
        manifest.actions[action.rawValue] = entry
        try writeManifest(manifest)
    }

    /// Rewrites only which frames of `action` are left out; its frames, scale and hint stay. Throws `tooFewFrames`
    /// before writing when fewer than `minimumKeptFrames` would stay visible; does nothing when it was never saved.
    public func setExcludedFrames(_ excluded: Set<Int>, for action: PetAction) throws {
        var manifest = try loadManifest()
        guard var entry = manifest.actions[action.rawValue] else { return }
        guard Self.keepsEnoughFrames(frameCount: entry.frameCount, excluded: excluded) else {
            throw PetStoreError.tooFewFrames
        }
        entry.excludedFrames = excluded.filter { (0..<entry.frameCount).contains($0) }.sorted()
        manifest.actions[action.rawValue] = entry
        try writeManifest(manifest)
    }

    /// Frames for playback, with excluded frames removed. Empty when the action was never saved.
    public func loadFrames(_ action: PetAction) throws -> [RGBAImage] {
        guard let entry = try loadManifest().actions[action.rawValue] else { return [] }
        let excluded = Set(entry.excludedFrames)
        return try (0..<entry.frameCount)
            .filter { !excluded.contains($0) }
            .map { try loadImage(action, Self.frameName($0)) }
    }

    /// The first frame played (excluded frames skipped), for a thumbnail; nil when the action was never saved.
    /// Reads one image, not the whole animation.
    public func loadFirstFrame(_ action: PetAction) throws -> RGBAImage? {
        guard let entry = try loadManifest().actions[action.rawValue] else { return nil }
        let excluded = Set(entry.excludedFrames)
        guard let first = (0..<entry.frameCount).first(where: { !excluded.contains($0) }) else { return nil }
        return try loadImage(action, Self.frameName(first))
    }

    /// Every saved frame, including excluded ones. Empty when the action was never saved.
    public func loadAllFrames(_ action: PetAction) throws -> [RGBAImage] {
        guard let entry = try loadManifest().actions[action.rawValue] else { return [] }
        return try (0..<entry.frameCount).map { try loadImage(action, Self.frameName($0)) }
    }

    public func loadSource(_ action: PetAction) throws -> RGBAImage {
        try loadImage(action, Self.sourceName)
    }

    /// Reads the manifest first, so a corrupt manifest throws before anything is deleted.
    public func removeAction(_ action: PetAction) throws {
        var manifest = try loadManifest()
        let folder = folder(for: action)
        if fileManager.fileExists(atPath: folder.path) {
            try fileManager.removeItem(at: folder)
        }
        guard manifest.actions.removeValue(forKey: action.rawValue) != nil else { return }
        try writeManifest(manifest)
    }

    /// The current state of `pet.json`; see `PetFingerprint`. Never throws: a missing or unreadable
    /// manifest has its own stable fingerprint.
    public func fingerprint() -> PetFingerprint {
        let attributes = try? fileManager.attributesOfItem(atPath: manifestURL.path)
        return PetFingerprint(manifest: try? Data(contentsOf: manifestURL),
                              modified: attributes?[.modificationDate] as? Date,
                              fileNumber: (attributes?[.systemFileNumber] as? NSNumber)?.uint64Value)
    }

    public func postChanged() {
        DistributedNotificationCenter.default().postNotificationName(
            Notification.Name(Self.changedNotification),
            object: nil,
            userInfo: nil,
            deliverImmediately: true
        )
    }

    // MARK: - Private

    private static let sourceName = "source.png"

    private static func frameName(_ index: Int) -> String {
        String(format: "frame-%02d.png", index)
    }

    private func folder(for action: PetAction) -> URL {
        root.appendingPathComponent(action.rawValue, isDirectory: true)
    }

    private func loadImage(_ action: PetAction, _ name: String) throws -> RGBAImage {
        let url = folder(for: action).appendingPathComponent(name)
        guard fileManager.fileExists(atPath: url.path) else {
            throw PetStoreError.missingFrame("\(action.rawValue)/\(name)")
        }
        return try RGBAImage(contentsOf: url)
    }

    private func swapIn(_ staging: URL, at destination: URL) throws {
        if fileManager.fileExists(atPath: destination.path) {
            _ = try fileManager.replaceItemAt(destination, withItemAt: staging)
        } else {
            try fileManager.moveItem(at: staging, to: destination)
        }
    }

    private func writeManifest(_ manifest: PetManifest) throws {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        try encoder.encode(manifest).write(to: manifestURL, options: .atomic)
    }
}

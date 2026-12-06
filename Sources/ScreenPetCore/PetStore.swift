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
    public func saveAction(_ action: PetAction, source: RGBAImage, frames: [RGBAImage],
                           excluded: Set<Int>, scale: Double, frameCountHint: Int?) throws {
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
            try source.writePNG(to: staging.appendingPathComponent(Self.sourceName))
            for (index, frame) in frames.enumerated() {
                try frame.writePNG(to: staging.appendingPathComponent(Self.frameName(index)))
            }
            try swapIn(staging, at: folder(for: action))
        } catch {
            try? fileManager.removeItem(at: staging)
            throw error
        }

        manifest.actions[action.rawValue] = ActionManifest(
            frameCount: frames.count,
            excludedFrames: excluded.sorted(),
            scale: scale,
            fps: action.defaultFPS,
            frameCountHint: frameCountHint
        )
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

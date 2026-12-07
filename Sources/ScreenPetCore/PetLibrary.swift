import Foundation

/// One pet in the library index. `id` is the folder name under `pets/`; `name` lives only here.
public struct PetRecord: Codable, Equatable, Sendable, Identifiable {
    public let id: String
    public var name: String
    public var hidden: Bool

    public init(id: String, name: String, hidden: Bool) {
        self.id = id
        self.name = name
        self.hidden = hidden
    }

    /// Whether the pet walks on the desktop: not hidden itself, and "Hide All Pets" (`allHidden`) is off.
    public func isShown(allHidden: Bool) -> Bool {
        !allHidden && !hidden
    }
}

public enum PetLibraryError: Error, Equatable {
    case invalidName(PetNameProblem)
    /// Adding would go beyond this many pets.
    case limitReached(Int)
    case unknownPet(String)
    /// The pet's folder could not be moved to the Trash; nothing changed.
    case trashFailed
    /// The index was written by a newer version of Screen Pet; it is neither repaired nor rewritten.
    case unsupportedVersion(Int)
    /// A typed name matches several pets ignoring case and none exactly; these are their names, in index order.
    case ambiguousName([String])
}

/// Several pet folders and their index:
/// `<root>/pets.json`, `<root>/pets/<id>/` (each a `PetStore` root), `<root>/pets.lock`.
///
/// Every read migrates the legacy `<root>/pet` folder, adopts unindexed folders with a manifest
/// and sets aside an unreadable index. Every change to the index happens under an exclusive
/// `flock` on `pets.lock`: lock, re-read, change, atomic write, unlock, then notify. Waiting for the lock
/// gives up after `FileLock.defaultTimeout` with `FileLockError.timedOut`.
///
/// Once the library lists a pet, a regular file (the tombstone) sits at the legacy `<root>/pet` path, so an
/// older Screen Pet fails to create its single pet folder there instead of starting a second pet. A regular file
/// at that path is never migrated, replaced or removed.
public final class PetLibrary {
    public static let maximumPets = 5

    /// `…/Application Support/ScreenPet`, the parent of the legacy `PetStore.defaultRoot`.
    public static var defaultRoot: URL {
        PetStore.defaultRoot.deletingLastPathComponent()
    }

    /// Internal for `PetLibrary+AddIfEmpty.swift`.
    let root: URL
    private let trash: (URL) throws -> Void
    private let notify: () -> Void
    private let lockTimeout: TimeInterval
    private let fileManager = FileManager.default

    public convenience init(root: URL) {
        self.init(
            root: root,
            trash: { url in try FileManager.default.trashItem(at: url, resultingItemURL: nil) },
            notify: { PetStore(root: root).postChanged() }
        )
    }

    /// `trash` moves a folder out of the library; `notify` runs after each successful index write;
    /// `lockTimeout` is how long a call waits for another holder of the lock.
    init(root: URL, trash: @escaping (URL) throws -> Void, notify: @escaping () -> Void,
         lockTimeout: TimeInterval = FileLock.defaultTimeout) {
        self.root = root
        self.trash = trash
        self.notify = notify
        self.lockTimeout = lockTimeout
    }

    /// The index in order, after migration and repair. Never creates a pet; a clean read writes nothing.
    public func pets() throws -> [PetRecord] {
        switch try readIndex() {
        case .valid(let records) where try !needsRepair(records):
            return records
        case .missing where try !needsRepair([]):
            return []
        default:
            return try withLockedIndex { _ in }.records
        }
    }

    public func store(for id: String) -> PetStore {
        PetStore(root: petFolder(id))
    }

    /// The pet `name` refers to by `PetName.match`: the exact name first, otherwise the one pet whose name matches
    /// ignoring case. Throws `ambiguousName` when several match ignoring case and none exactly.
    public func pet(named name: String) throws -> PetRecord? {
        let records = try pets()
        switch PetName.match(name, in: records.map(\.name)) {
        case .none: return nil
        case .one(let index): return records[index]
        case .ambiguous(let indices): throw PetLibraryError.ambiguousName(indices.map { records[$0].name })
        }
    }

    /// The first pet in the index. With `createIfNone`, an empty library gets an empty "Pet 1".
    public func defaultPet(createIfNone: Bool) throws -> PetRecord? {
        if let first = try pets().first { return first }
        guard createIfNone else { return nil }
        return try withLockedIndex { records -> PetRecord? in
            if records.isEmpty {
                records.append(PetRecord(id: newID(avoiding: records), name: PetName.firstFree(existing: []), hidden: false))
            }
            return records.first
        }.value
    }

    /// Adds an empty pet (no folder yet). `nil` takes the first free "Pet N".
    @discardableResult
    public func addPet(named name: String?) throws -> PetRecord {
        try withLockedIndex { records -> PetRecord in
            guard records.count < Self.maximumPets else {
                throw PetLibraryError.limitReached(Self.maximumPets)
            }
            let names = records.map(\.name)
            let finalName: String
            if let name {
                if let problem = PetName.problem(name, existing: names) {
                    throw PetLibraryError.invalidName(problem)
                }
                finalName = PetName.normalized(name)
            } else {
                finalName = PetName.firstFree(existing: names)
            }
            let record = PetRecord(id: newID(avoiding: records), name: finalName, hidden: false)
            records.append(record)
            return record
        }.value
    }

    public func rename(_ id: String, to name: String) throws {
        try withLockedIndex { records in
            let index = try position(of: id, in: records)
            let others = records.enumerated().filter { $0.offset != index }.map(\.element.name)
            if let problem = PetName.problem(name, existing: others) {
                throw PetLibraryError.invalidName(problem)
            }
            records[index].name = PetName.normalized(name)
        }
    }

    public func setHidden(_ hidden: Bool, for id: String) throws {
        try withLockedIndex { records in
            let index = try position(of: id, in: records)
            records[index].hidden = hidden
        }
    }

    /// Moves the pet's folder to the Trash, then drops its record. A pet without a folder just loses its record.
    /// When the Trash refuses, throws `trashFailed` and changes nothing.
    public func remove(_ id: String) throws {
        try withLockedIndex { records in
            let index = try position(of: id, in: records)
            let folder = petFolder(id)
            if fileManager.fileExists(atPath: folder.path) {
                do {
                    try trash(folder)
                } catch {
                    throw PetLibraryError.trashFailed
                }
            }
            records.remove(at: index)
        }
    }

    /// Runs `body` on the pet's store while holding the library lock, right after checking that the index still
    /// lists the pet. When it does not (removed by another window, the menu or the command line), throws
    /// `unknownPet` and runs nothing, so a save never recreates a removed pet or lands in another one.
    public func writing<T>(to id: String, _ body: (PetStore) throws -> T) throws -> T {
        try withLockedIndex { records -> T in
            _ = try position(of: id, in: records)
            return try body(store(for: id))
        }.value
    }

    // MARK: - Layout

    private static let indexName = "pets.json"
    private static let manifestName = "pet.json"
    private static let currentVersion = 1

    private var indexURL: URL { root.appendingPathComponent(Self.indexName) }
    private var lockURL: URL { root.appendingPathComponent("pets.lock") }
    var petsFolder: URL { root.appendingPathComponent("pets", isDirectory: true) }
    private var legacyFolder: URL { root.appendingPathComponent("pet", isDirectory: true) }
    private var tombstoneURL: URL { root.appendingPathComponent("pet", isDirectory: false) }

    /// The first line of the tombstone; the rest names the version that wrote it.
    public static let tombstonePrefix =
        "Miploo (formerly Screen Pet) keeps its pets in the \"pets\" folder next to this file."

    static var tombstoneText: String {
        let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String
        let writer = version.map { "Miploo \($0)" } ?? "a development build of Miploo"
        return [
            tombstonePrefix,
            "Written by \(writer) (pet library format \(currentVersion)) when it moved the pet that lived in a "
                + "\"pet\" folder here, or when it created the first pet.",
            "It stops older versions (called Screen Pet) from starting a separate pet in a \"pet\" folder. Keep it, "
                + "and update every copy of the app (including Screen Pet or Miploo in /Applications) instead.",
            "",
        ].joined(separator: "\n")
    }

    func petFolder(_ id: String) -> URL {
        petsFolder.appendingPathComponent(id, isDirectory: true)
    }

    private static func isValidID(_ id: String) -> Bool {
        !id.isEmpty && id.unicodeScalars.allSatisfy { scalar in
            ("a"..."z").contains(scalar) || ("0"..."9").contains(scalar) || scalar == "-"
        }
    }

    private func hasManifest(_ folder: URL) -> Bool {
        var isDirectory: ObjCBool = false
        let manifest = folder.appendingPathComponent(Self.manifestName)
        return fileManager.fileExists(atPath: manifest.path, isDirectory: &isDirectory) && !isDirectory.boolValue
    }

    // MARK: - Index

    private struct IndexFile: Codable {
        var version: Int
        var pets: [PetRecord]
    }

    private struct VersionProbe: Decodable {
        var version: Int
    }

    private enum IndexState {
        case missing
        case valid([PetRecord])
        /// Decoded, but entries with an unsafe or repeated id were dropped; `original` must be kept as a copy.
        case cleaned([PetRecord], original: Data)
        /// Read, but does not decode as an index.
        case corrupt
    }

    /// Read errors propagate: only bytes that were read and fail to decode count as corrupt.
    /// A newer `version` throws `unsupportedVersion` before anything else looks at the file.
    private func readIndex() throws -> IndexState {
        guard fileManager.fileExists(atPath: indexURL.path) else { return .missing }
        let data: Data
        do {
            data = try Data(contentsOf: indexURL)
        } catch CocoaError.fileReadNoSuchFile {
            return .missing
        }
        let decoder = JSONDecoder()
        if let probe = try? decoder.decode(VersionProbe.self, from: data), probe.version > Self.currentVersion {
            throw PetLibraryError.unsupportedVersion(probe.version)
        }
        guard let file = try? decoder.decode(IndexFile.self, from: data) else { return .corrupt }
        var seen = Set<String>()
        let kept = file.pets.filter { Self.isValidID($0.id) && seen.insert($0.id).inserted }
        return kept.count == file.pets.count ? .valid(kept) : .cleaned(kept, original: data)
    }

    private func writeIndex(_ records: [PetRecord]) throws {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        let data = try encoder.encode(IndexFile(version: Self.currentVersion, pets: records))
        let temporary = root.appendingPathComponent(".\(Self.indexName)-\(UUID().uuidString)")
        do {
            try Self.writeDurably(data, to: temporary)
            guard Darwin.rename(temporary.path, indexURL.path) == 0 else { throw Self.posixError() }
        } catch {
            try? fileManager.removeItem(at: temporary)
            throw error
        }
    }

    /// Folders under `pets/` with a valid id and a manifest, sorted by name.
    private func folderIDsWithManifest() throws -> [String] {
        guard fileManager.fileExists(atPath: petsFolder.path) else { return [] }
        return try fileManager.contentsOfDirectory(atPath: petsFolder.path)
            .filter { Self.isValidID($0) && hasManifest(petFolder($0)) }
            .sorted()
    }

    private func needsRepair(_ records: [PetRecord]) throws -> Bool {
        if hasManifest(legacyFolder) { return true }
        if !records.isEmpty && !Self.itemExists(at: tombstoneURL) { return true }
        let indexed = Set(records.map(\.id))
        return try folderIDsWithManifest().contains { !indexed.contains($0) }
    }

    /// Runs `body` on the repaired index under the lock and writes the index when anything changed.
    /// Notifies after the lock is released when the index was written, even if `body` threw afterwards.
    @discardableResult
    func withLockedIndex<T>(
        _ body: (inout [PetRecord]) throws -> T
    ) throws -> (value: T, records: [PetRecord]) {
        try fileManager.createDirectory(at: root, withIntermediateDirectories: true)
        var wrote = false
        defer {
            if wrote { notify() }
        }
        return try FileLock.withExclusiveLock(at: lockURL, timeout: lockTimeout) {
            var records = try repairedIndex(wrote: &wrote)
            let before = records
            let value = try body(&records)
            if records != before {
                try writeIndex(records)
                wrote = true
            }
            if !records.isEmpty {
                writeTombstoneIfMissing()
            }
            return (value, records)
        }
    }

    /// Re-reads the index, sets a corrupt one aside, migrates the legacy folder and adopts
    /// unindexed folders; writes the index when any of that changed it. Call only under the lock.
    private func repairedIndex(wrote: inout Bool) throws -> [PetRecord] {
        var records: [PetRecord]
        var changed = false
        switch try readIndex() {
        case .missing:
            records = []
        case .valid(let found):
            records = found
        case .cleaned(let found, let original):
            // Copy, then replace: a valid pets.json exists at every moment, and the kept names
            // are on disk before any later step (migration, adoption) can throw.
            try keepCorruptCopy(of: original)
            try writeIndex(found)
            wrote = true
            records = found
        case .corrupt:
            try setAsideCorruptIndex()
            records = []
            changed = true
        }

        if hasManifest(legacyFolder) {
            let id = newID(avoiding: records)
            try fileManager.createDirectory(at: petsFolder, withIntermediateDirectories: true)
            try Self.renameExclusively(legacyFolder, to: petFolder(id))
            records.append(PetRecord(id: id, name: PetName.firstFree(existing: records.map(\.name)), hidden: false))
            changed = true
        }

        let indexed = Set(records.map(\.id))
        for id in try folderIDsWithManifest() where !indexed.contains(id) {
            records.append(PetRecord(id: id, name: PetName.firstFree(existing: records.map(\.name)), hidden: false))
            changed = true
        }

        if changed {
            try writeIndex(records)
            wrote = true
        }
        return records
    }

    /// Creates the tombstone when nothing at all is at the legacy path. Never replaces an existing item (a folder
    /// without a manifest, someone's file, a link). Best effort: when it cannot be written, the next locked call
    /// tries again, and nothing else depends on it.
    private func writeTombstoneIfMissing() {
        guard !Self.itemExists(at: tombstoneURL) else { return }
        try? Self.writeDurably(Data(Self.tombstoneText.utf8), to: tombstoneURL)
    }

    /// Moves an undecodable index aside; it holds no names worth keeping in place.
    private func setAsideCorruptIndex() throws {
        try Self.renameExclusively(indexURL, to: freeCorruptURL())
    }

    /// Writes the original index bytes to a new `pets.json.corrupt-<timestamp>`, leaving `pets.json` in place.
    private func keepCorruptCopy(of original: Data) throws {
        try Self.writeDurably(original, to: freeCorruptURL())
    }

    /// A `pets.json.corrupt-<epoch ms>[-N]` path that does not exist yet. Exclusive create/rename guards the rest.
    private func freeCorruptURL() -> URL {
        let stamp = Int((Date().timeIntervalSince1970 * 1000).rounded())
        var destination = root.appendingPathComponent("\(Self.indexName).corrupt-\(stamp)")
        var attempt = 1
        while fileManager.fileExists(atPath: destination.path) {
            destination = root.appendingPathComponent("\(Self.indexName).corrupt-\(stamp)-\(attempt)")
            attempt += 1
        }
        return destination
    }

    /// A fresh `pet-xxxxxxxx` id used by no record and no folder.
    func newID(avoiding records: [PetRecord]) -> String {
        let taken = Set(records.map(\.id))
        while true {
            let id = "pet-" + UUID().uuidString.lowercased().prefix(8)
            if !taken.contains(id) && !fileManager.fileExists(atPath: petFolder(id).path) {
                return id
            }
        }
    }

    private func position(of id: String, in records: [PetRecord]) throws -> Int {
        guard let index = records.firstIndex(where: { $0.id == id }) else {
            throw PetLibraryError.unknownPet(id)
        }
        return index
    }

    // MARK: - File primitives

    private static func posixError() -> POSIXError {
        POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO)
    }

    /// Whether anything (file, folder, link, even a dangling one) is at `url`; links are not followed.
    private static func itemExists(at url: URL) -> Bool {
        var info = stat()
        return lstat(url.path, &info) == 0
    }

    /// `rename(2)` that never copies (fails with EXDEV across volumes) and never replaces an existing item.
    static func renameExclusively(_ source: URL, to destination: URL) throws {
        guard renamex_np(source.path, destination.path, UInt32(RENAME_EXCL)) == 0 else { throw posixError() }
    }

    /// Creates `url` (it must not exist), writes `data` and flushes it to stable storage
    /// (`F_FULLFSYNC`, falling back to `fsync`), so a later rename never exposes an empty file.
    private static func writeDurably(_ data: Data, to url: URL) throws {
        let fd = open(url.path, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, 0o644)
        guard fd >= 0 else { throw posixError() }
        defer { close(fd) }
        try data.withUnsafeBytes { (buffer: UnsafeRawBufferPointer) in
            guard let base = buffer.baseAddress else { return }
            var offset = 0
            while offset < buffer.count {
                let written = write(fd, base + offset, buffer.count - offset)
                if written < 0 {
                    if errno == EINTR { continue }
                    throw posixError()
                }
                offset += written
            }
        }
        if fcntl(fd, F_FULLFSYNC) != 0 {
            guard fsync(fd) == 0 else { throw posixError() }
        }
    }
}

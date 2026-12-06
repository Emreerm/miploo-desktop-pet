import Foundation
import XCTest
@testable import ScreenPetCore

/// The regular file left at the legacy `pet` path, so an older Screen Pet cannot start a second pet there.
final class PetLibraryTombstoneTests: XCTestCase {
    private var base: URL!
    private var root: URL!
    private let fileManager = FileManager.default

    private var legacyPath: URL { root.appendingPathComponent("pet") }
    private var indexURL: URL { root.appendingPathComponent("pets.json") }

    override func setUpWithError() throws {
        base = fileManager.temporaryDirectory
            .appendingPathComponent("PetLibraryTombstoneTests-\(UUID().uuidString)", isDirectory: true)
        root = base.appendingPathComponent("library", isDirectory: true)
        try fileManager.createDirectory(at: base, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        if let base, fileManager.fileExists(atPath: base.path) {
            try fileManager.removeItem(at: base)
        }
    }

    // MARK: - Helpers

    private func makeLibrary() -> PetLibrary {
        let trashDir = base.appendingPathComponent("trash", isDirectory: true)
        return PetLibrary(root: root, trash: { url in
            try FileManager.default.createDirectory(at: trashDir, withIntermediateDirectories: true)
            try FileManager.default.moveItem(at: url, to: trashDir.appendingPathComponent(UUID().uuidString))
        }, notify: {})
    }

    private func writeLegacyPet() throws {
        let folder = root.appendingPathComponent("pet", isDirectory: true)
        try fileManager.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data(#"{"version":1,"actions":{}}"#.utf8).write(to: folder.appendingPathComponent("pet.json"))
    }

    /// True when the legacy path holds a regular file (not a folder, not a link).
    private func legacyPathIsRegularFile() throws -> Bool {
        let attributes = try fileManager.attributesOfItem(atPath: legacyPath.path)
        return attributes[.type] as? FileAttributeType == .typeRegular
    }

    private func tombstoneText() throws -> String {
        String(decoding: try Data(contentsOf: legacyPath), as: UTF8.self)
    }

    // MARK: - Tests

    func testMigrationLeavesATombstoneFile() throws {
        try writeLegacyPet()
        let pets = try makeLibrary().pets()
        XCTAssertEqual(pets.map(\.name), ["Pet 1"])
        XCTAssertTrue(try legacyPathIsRegularFile())
        XCTAssertTrue(try tombstoneText().contains("pets"))
        XCTAssertTrue(try tombstoneText().hasPrefix(PetLibrary.tombstonePrefix))

        // A later read changes nothing: no second migration, no adoption, the tombstone stays.
        let indexBytes = try Data(contentsOf: indexURL)
        let tombstoneBytes = try Data(contentsOf: legacyPath)
        XCTAssertEqual(try makeLibrary().pets(), pets)
        XCTAssertEqual(try Data(contentsOf: indexURL), indexBytes)
        XCTAssertEqual(try Data(contentsOf: legacyPath), tombstoneBytes)
    }

    func testFirstPetInAFreshLibraryLeavesATombstone() throws {
        let library = makeLibrary()
        XCTAssertEqual(try library.pets(), [])
        XCTAssertFalse(fileManager.fileExists(atPath: root.path), "reading an empty library creates nothing")

        _ = try library.addPet(named: "Kedi")
        XCTAssertTrue(try legacyPathIsRegularFile())
    }

    func testDefaultPetCreationLeavesATombstone() throws {
        _ = try makeLibrary().defaultPet(createIfNone: true)
        XCTAssertTrue(try legacyPathIsRegularFile())
    }

    func testLibraryFromBeforeTombstonesGetsOneOnItsNextRead() throws {
        let library = makeLibrary()
        let pet = try library.addPet(named: "Kedi")
        try fileManager.removeItem(at: legacyPath)

        XCTAssertEqual(try library.pets(), [pet])
        XCTAssertTrue(try legacyPathIsRegularFile())
    }

    func testARegularFileAtTheLegacyPathIsNeverMigratedReplacedOrRemoved() throws {
        try fileManager.createDirectory(at: root, withIntermediateDirectories: true)
        try Data("someone else's note".utf8).write(to: legacyPath)

        let library = makeLibrary()
        XCTAssertEqual(try library.pets(), [])
        let kedi = try library.addPet(named: "Kedi")
        try library.remove(kedi.id)
        _ = try library.addPet(named: "Tom")
        XCTAssertEqual(try library.pets().map(\.name), ["Tom"])
        XCTAssertEqual(try tombstoneText(), "someone else's note")
    }

    /// What an older binary does after the upgrade: it tries to create `pet/` and write into it. Both fail, and
    /// the library still lists exactly one pet.
    func testAnOldBinaryCannotStartALegacyFolderOnceTheTombstoneIsThere() throws {
        try writeLegacyPet()
        XCTAssertEqual(try makeLibrary().pets().count, 1)

        XCTAssertThrowsError(try fileManager.createDirectory(at: legacyPath, withIntermediateDirectories: true))
        let oldStore = PetStore(root: root.appendingPathComponent("pet", isDirectory: true))
        XCTAssertEqual(try oldStore.loadManifest(), PetManifest(), "an old reader sees an empty pet")
        XCTAssertThrowsError(try oldStore.saveAction(
            .walk, source: RGBAImage(width: 2, height: 2, fill: (0, 0, 0, 255)),
            frames: [RGBAImage(width: 2, height: 2, fill: (1, 0, 0, 255)),
                     RGBAImage(width: 2, height: 2, fill: (2, 0, 0, 255))],
            excluded: [], scale: 1, frameCountHint: nil))

        XCTAssertEqual(try makeLibrary().pets().map(\.name), ["Pet 1"])
        XCTAssertTrue(try legacyPathIsRegularFile())
    }

    /// Only possible when the tombstone was removed by hand: the folder is migrated as before, then the
    /// tombstone comes back.
    func testALegacyFolderAppearingNextToAnIndexIsStillMigrated() throws {
        let library = makeLibrary()
        _ = try library.addPet(named: "Kedi")
        try fileManager.removeItem(at: legacyPath)
        try writeLegacyPet()

        XCTAssertEqual(try library.pets().map(\.name), ["Kedi", "Pet 1"])
        XCTAssertTrue(try legacyPathIsRegularFile())
    }
}

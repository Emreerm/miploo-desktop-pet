import Foundation
import XCTest
@testable import ScreenPetCore

/// `addPetIfEmpty`: the bundled sample pet is added only to a library with no pet, in one locked index update.
final class PetLibraryAddIfEmptyTests: XCTestCase {
    private struct Failure: Error {}

    private var base: URL!
    private var root: URL!
    private var notifications = NotifyCounter()
    private let fileManager = FileManager.default

    private var indexURL: URL { root.appendingPathComponent("pets.json") }
    private var petsDir: URL { root.appendingPathComponent("pets", isDirectory: true) }

    override func setUpWithError() throws {
        base = fileManager.temporaryDirectory
            .appendingPathComponent("PetLibraryAddIfEmptyTests-\(UUID().uuidString)", isDirectory: true)
        root = base.appendingPathComponent("library", isDirectory: true)
        try fileManager.createDirectory(at: base, withIntermediateDirectories: true)
        notifications = NotifyCounter()
    }

    override func tearDownWithError() throws {
        if let base, fileManager.fileExists(atPath: base.path) {
            try fileManager.removeItem(at: base)
        }
    }

    private func makeLibrary() -> PetLibrary {
        let counter = notifications
        return PetLibrary(root: root, trash: { _ in }, notify: { counter.increment() })
    }

    private func writeManifest(in folder: URL) throws {
        try fileManager.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data(#"{"version":1,"actions":{}}"#.utf8).write(to: folder.appendingPathComponent("pet.json"))
    }

    /// Everything directly in the library root except the lock.
    private func rootItems() throws -> Set<String> {
        Set(try fileManager.contentsOfDirectory(atPath: root.path)).subtracting(["pets.lock"])
    }

    // MARK: - Tests

    func testEmptyLibraryGetsThePet() throws {
        let library = makeLibrary()
        let record = try XCTUnwrap(library.addPetIfEmpty(named: "Boncuk"))
        XCTAssertEqual(record.name, "Boncuk")
        XCTAssertFalse(record.hidden)
        XCTAssertEqual(try library.pets(), [record])
        XCTAssertEqual(notifications.value, 1)
        // Like any first pet, it leaves the tombstone at the legacy path.
        XCTAssertTrue(fileManager.fileExists(atPath: root.appendingPathComponent("pet").path))
    }

    func testLibraryWithAPetGetsNothingAndNothingIsWritten() throws {
        let library = makeLibrary()
        try library.addPet(named: "Kedi")
        let before = try Data(contentsOf: indexURL)
        let writes = notifications.value
        var filled = false
        XCTAssertNil(try library.addPetIfEmpty(named: "Boncuk") { _ in filled = true })
        XCTAssertFalse(filled, "nothing is prepared for a library that has a pet")
        XCTAssertEqual(try Data(contentsOf: indexURL), before)
        XCTAssertEqual(notifications.value, writes)
        XCTAssertEqual(try library.pets().map(\.name), ["Kedi"])
    }

    func testLegacyPetCountsAsAPet() throws {
        try writeManifest(in: root.appendingPathComponent("pet", isDirectory: true))
        let library = makeLibrary()
        XCTAssertNil(try library.addPetIfEmpty(named: "Boncuk"))
        XCTAssertEqual(try library.pets().map(\.name), ["Pet 1"], "the legacy pet is migrated, nothing added")
    }

    func testUnindexedPetFolderCountsAsAPet() throws {
        try writeManifest(in: petsDir.appendingPathComponent("pet-adopted", isDirectory: true))
        let library = makeLibrary()
        XCTAssertNil(try library.addPetIfEmpty(named: "Boncuk"))
        XCTAssertEqual(try library.pets().map(\.id), ["pet-adopted"])
    }

    func testFillingIsInPlaceBeforeThePetIsListed() throws {
        let library = makeLibrary()
        let record = try XCTUnwrap(library.addPetIfEmpty(named: "Boncuk") { store in
            try store.saveAction(.walk, source: RGBAImage(width: 4, height: 2, fill: (0, 0, 0, 255)),
                                 frames: [RGBAImage(width: 2, height: 2, fill: (0, 0, 0, 255)),
                                          RGBAImage(width: 2, height: 2, fill: (9, 9, 9, 255))],
                                 excluded: [], scale: 1, frameCountHint: 2)
        })
        XCTAssertEqual(try library.store(for: record.id).loadFrames(.walk).count, 2)
        XCTAssertEqual(try rootItems(), ["pets.json", "pets", "pet"], "no staging folder is left behind")
    }

    func testFailedFillingAddsNothingAndLeavesNothing() throws {
        let library = makeLibrary()
        XCTAssertThrowsError(try library.addPetIfEmpty(named: "Boncuk") { store in
            try store.saveAction(.walk, source: RGBAImage(width: 4, height: 2, fill: (0, 0, 0, 255)),
                                 frames: [RGBAImage(width: 2, height: 2, fill: (0, 0, 0, 255)),
                                          RGBAImage(width: 2, height: 2, fill: (9, 9, 9, 255))],
                                 excluded: [], scale: 1, frameCountHint: 2)
            throw Failure()
        }) { error in
            XCTAssertTrue(error is Failure)
        }
        XCTAssertEqual(try library.pets(), [])
        XCTAssertEqual(notifications.value, 0)
        let leftovers = (try? fileManager.contentsOfDirectory(atPath: petsDir.path)) ?? []
        XCTAssertEqual(leftovers, [])
        XCTAssertTrue(try rootItems().allSatisfy { !$0.hasPrefix(".") }, "no staging folder is left behind")
    }

    func testInvalidNameThrows() throws {
        XCTAssertThrowsError(try makeLibrary().addPetIfEmpty(named: "  ")) { error in
            XCTAssertEqual(error as? PetLibraryError, .invalidName(.empty))
        }
    }
}

/// Counts index-change notifications; only touched on the test's thread.
private final class NotifyCounter: @unchecked Sendable {
    private(set) var value = 0
    func increment() { value += 1 }
}

import Foundation
import XCTest
@testable import ScreenPetCore

/// How a command resolves the pet it works on, and that a write lands only in a pet the library still lists.
final class PetTargetTests: XCTestCase {
    private var base: URL!
    private var root: URL!
    private let fileManager = FileManager.default

    override func setUpWithError() throws {
        base = fileManager.temporaryDirectory
            .appendingPathComponent("PetTargetTests-\(UUID().uuidString)", isDirectory: true)
        root = base.appendingPathComponent("library", isDirectory: true)
        try fileManager.createDirectory(at: base, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        if let base, fileManager.fileExists(atPath: base.path) {
            try fileManager.removeItem(at: base)
        }
    }

    private func makeLibrary(lockTimeout: TimeInterval = FileLock.defaultTimeout) -> PetLibrary {
        let trashDir = base.appendingPathComponent("trash", isDirectory: true)
        return PetLibrary(root: root, trash: { url in
            try FileManager.default.createDirectory(at: trashDir, withIntermediateDirectories: true)
            try FileManager.default.moveItem(at: url, to: trashDir.appendingPathComponent(UUID().uuidString))
        }, notify: {}, lockTimeout: lockTimeout)
    }

    private func petFolder(_ id: String) -> URL {
        root.appendingPathComponent("pets", isDirectory: true).appendingPathComponent(id, isDirectory: true)
    }

    private func saveSit(_ store: PetStore) throws {
        try store.saveAction(.sit, source: RGBAImage(width: 2, height: 2, fill: (0, 0, 0, 255)),
                             frames: [RGBAImage(width: 2, height: 2, fill: (1, 0, 0, 255)),
                                      RGBAImage(width: 2, height: 2, fill: (2, 0, 0, 255))],
                             excluded: [], scale: 1, frameCountHint: nil)
    }

    // MARK: - Resolution

    func testResolvesNamedPetOrDefaultPet() throws {
        let library = makeLibrary()
        XCTAssertNil(try PetTarget.resolve(in: library, named: nil, createIfNone: false))
        XCTAssertFalse(fileManager.fileExists(atPath: root.path))

        let created = try XCTUnwrap(try PetTarget.resolve(in: library, named: nil, createIfNone: true))
        XCTAssertEqual(created.record?.name, "Pet 1")
        let kedi = try library.addPet(named: "Kedi")
        XCTAssertEqual(try PetTarget.resolve(in: library, named: "KEDI", createIfNone: false)?.record, kedi)
        XCTAssertNil(try PetTarget.resolve(in: library, named: "Rex", createIfNone: true))
    }

    func testAmbiguousNameFailsAndAnExactNameWins() throws {
        let library = makeLibrary()
        let latin = try library.addPet(named: "isik")
        let turkish = try library.addPet(named: "ısık")

        XCTAssertThrowsError(try library.pet(named: "ISIK")) { error in
            XCTAssertEqual(error as? PetLibraryError, .ambiguousName(["isik", "ısık"]))
        }
        XCTAssertThrowsError(try PetTarget.resolve(in: library, named: "ISIK", createIfNone: false))
        XCTAssertEqual(try library.pet(named: "isik"), latin)
        XCTAssertEqual(try library.pet(named: " ısık "), turkish)
    }

    // MARK: - Guarded writes

    func testWriteIntoAPetRemovedThroughTheLibraryCreatesNothing() throws {
        let library = makeLibrary()
        let kedi = try library.addPet(named: "Kedi")
        let target = try XCTUnwrap(try PetTarget.resolve(in: library, named: "Kedi", createIfNone: false))

        try library.remove(kedi.id)

        XCTAssertThrowsError(try target.write { store in try self.saveSit(store) }) { error in
            XCTAssertEqual(error as? PetLibraryError, .unknownPet(kedi.id))
        }
        XCTAssertFalse(fileManager.fileExists(atPath: petFolder(kedi.id).path))
        XCTAssertEqual(try library.pets(), [])
    }

    func testWriteIntoAPetWhoseRecordAndFolderWereDeletedCreatesNothing() throws {
        let library = makeLibrary()
        let kedi = try library.addPet(named: "Kedi")
        let tom = try library.addPet(named: "Tom")
        try saveSit(library.store(for: kedi.id))
        let target = try XCTUnwrap(try PetTarget.resolve(in: library, named: "Kedi", createIfNone: false))

        // Another process drops the record and the folder by hand.
        try fileManager.removeItem(at: petFolder(kedi.id))
        let index = root.appendingPathComponent("pets.json")
        try Data(#"{"version":1,"pets":[{"id":"\#(tom.id)","name":"Tom","hidden":false}]}"#.utf8).write(to: index)

        XCTAssertThrowsError(try target.write { store in try self.saveSit(store) })
        XCTAssertFalse(fileManager.fileExists(atPath: petFolder(kedi.id).path))
        XCTAssertEqual(try library.pets(), [tom])
    }

    func testWriteIntoAListedPetRunsUnderTheLock() throws {
        let library = makeLibrary()
        let target = try XCTUnwrap(try PetTarget.resolve(in: library, named: nil, createIfNone: true))
        try target.write { store in try self.saveSit(store) }
        XCTAssertEqual(Array(try target.store.loadManifest().actions.keys), ["sit"])
    }

    func testFolderTargetWritesWithoutALibrary() throws {
        let folder = base.appendingPathComponent("single", isDirectory: true)
        let target = PetTarget.folder(PetStore(root: folder))
        try target.write { store in try self.saveSit(store) }
        XCTAssertNil(target.record)
        XCTAssertFalse(fileManager.fileExists(atPath: base.appendingPathComponent("pets.lock").path))
        XCTAssertEqual(Array(try target.store.loadManifest().actions.keys), ["sit"])
    }

    // MARK: - Lock timeout

    func testLibraryGivesUpWhenTheLockIsHeldTooLong() throws {
        let library = makeLibrary(lockTimeout: 0.3)
        _ = try library.addPet(named: "Kedi")
        let fd = open(root.appendingPathComponent("pets.lock").path, O_RDWR)
        XCTAssertGreaterThanOrEqual(fd, 0)
        defer { close(fd) }
        XCTAssertEqual(flock(fd, LOCK_EX), 0)

        let start = Date()
        XCTAssertThrowsError(try library.addPet(named: "Tom")) { error in
            XCTAssertEqual(error as? FileLockError, .timedOut)
        }
        let waited = Date().timeIntervalSince(start)
        XCTAssertGreaterThanOrEqual(waited, 0.3)
        XCTAssertLessThan(waited, 2)

        flock(fd, LOCK_UN)
        XCTAssertNoThrow(try library.addPet(named: "Tom"))
    }

    func testDefaultLockTimeoutIsAboutFiveSeconds() {
        XCTAssertEqual(FileLock.defaultTimeout, 5)
    }
}

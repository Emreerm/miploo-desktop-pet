import Foundation
import XCTest
@testable import ScreenPetCore

final class PetLibraryTests: XCTestCase {
    private var base: URL!
    private var root: URL!
    private var trashDir: URL!
    private var counter = Counter()
    private var notifications: Int { counter.value }
    private let fileManager = FileManager.default
    /// Items whose permissions a test removed; teardown gives them back before deleting `base`.
    private var lockedDown: [URL] = []

    private func setPermissions(_ mode: Int, of url: URL) throws {
        lockedDown.append(url)
        try fileManager.setAttributes([.posixPermissions: mode], ofItemAtPath: url.path)
    }

    private func corruptCopies() throws -> [String] {
        try fileManager.contentsOfDirectory(atPath: root.path).filter { $0.hasPrefix("pets.json.corrupt-") }
    }

    override func setUpWithError() throws {
        base = fileManager.temporaryDirectory
            .appendingPathComponent("PetLibraryTests-\(UUID().uuidString)", isDirectory: true)
        root = base.appendingPathComponent("library", isDirectory: true)
        trashDir = base.appendingPathComponent("trash", isDirectory: true)
        try fileManager.createDirectory(at: trashDir, withIntermediateDirectories: true)
        counter = Counter()
    }

    override func tearDownWithError() throws {
        for url in lockedDown {
            try? fileManager.setAttributes([.posixPermissions: 0o755], ofItemAtPath: url.path)
        }
        lockedDown = []
        if let base, fileManager.fileExists(atPath: base.path) {
            try fileManager.removeItem(at: base)
        }
    }

    // MARK: - Helpers

    /// A library on the test root whose trash moves folders into `trashDir` and whose
    /// change notification only counts, so no test touches the real Trash or posts distributed notifications.
    private func makeLibrary(trash: ((URL) throws -> Void)? = nil) -> PetLibrary {
        let trashDir = self.trashDir!
        let moveToTestTrash: (URL) throws -> Void = { url in
            try FileManager.default.moveItem(
                at: url,
                to: trashDir.appendingPathComponent("\(url.lastPathComponent)-\(UUID().uuidString)")
            )
        }
        let counter = self.counter
        return PetLibrary(root: root, trash: trash ?? moveToTestTrash, notify: { counter.increment() })
    }

    private var petsDir: URL { root.appendingPathComponent("pets", isDirectory: true) }
    private var legacyDir: URL { root.appendingPathComponent("pet", isDirectory: true) }
    private var indexURL: URL { root.appendingPathComponent("pets.json") }

    /// A folder (not the tombstone file) at the legacy `pet` path.
    private var legacyFolderExists: Bool {
        var isDirectory: ObjCBool = false
        return fileManager.fileExists(atPath: legacyDir.path, isDirectory: &isDirectory) && isDirectory.boolValue
    }

    private func petFolder(_ id: String) -> URL {
        petsDir.appendingPathComponent(id, isDirectory: true)
    }

    private func importSampleWalk(into folder: URL) throws -> PetManifest {
        let url = try XCTUnwrap(
            Bundle.module.url(forResource: "sample-walk", withExtension: "png", subdirectory: "Fixtures")
        )
        let source = try RGBAImage(contentsOf: url)
        let sheet = try SpriteSheetProcessor.process(source)
        let store = PetStore(root: folder)
        try store.saveAction(.walk, source: source, frames: sheet.frames, excluded: [], scale: 1.0, frameCountHint: nil)
        return try store.loadManifest()
    }

    private func writeMinimalManifest(in folder: URL) throws {
        try fileManager.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data(#"{"version":1,"actions":{}}"#.utf8).write(to: folder.appendingPathComponent("pet.json"))
    }

    private func writeIndex(_ json: String) throws {
        try fileManager.createDirectory(at: root, withIntermediateDirectories: true)
        try Data(json.utf8).write(to: indexURL)
    }

    private func indexObject() throws -> [String: Any] {
        let data = try Data(contentsOf: indexURL)
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    // MARK: - Fresh library

    func testDefaultRootIsParentOfLegacyPetFolder() {
        XCTAssertEqual(PetLibrary.defaultRoot.standardizedFileURL,
                       PetStore.defaultRoot.deletingLastPathComponent().standardizedFileURL)
        XCTAssertEqual(PetLibrary.defaultRoot.lastPathComponent, "ScreenPet")
        XCTAssertEqual(PetLibrary.maximumPets, 5)
    }

    func testFreshLibraryReadsEmptyAndCreatesNothing() throws {
        let library = makeLibrary()
        XCTAssertEqual(try library.pets(), [])
        XCTAssertNil(try library.defaultPet(createIfNone: false))
        XCTAssertFalse(fileManager.fileExists(atPath: root.path))
        XCTAssertEqual(notifications, 0)
    }

    func testDefaultPetCreatesPetOneWhenAsked() throws {
        let library = makeLibrary()
        let pet = try XCTUnwrap(try library.defaultPet(createIfNone: true))
        XCTAssertEqual(pet.name, "Pet 1")
        XCTAssertFalse(pet.hidden)
        XCTAssertEqual(try library.pets(), [pet])
        XCTAssertEqual(try library.defaultPet(createIfNone: true), pet)
        XCTAssertEqual(try library.pets().count, 1)
        XCTAssertEqual(notifications, 1)
    }

    func testIndexFileFormat() throws {
        let library = makeLibrary()
        let pet = try library.addPet(named: "Kedi")
        let object = try indexObject()
        XCTAssertEqual(object["version"] as? Int, 1)
        let pets = try XCTUnwrap(object["pets"] as? [[String: Any]])
        XCTAssertEqual(pets.count, 1)
        XCTAssertEqual(pets[0]["id"] as? String, pet.id)
        XCTAssertEqual(pets[0]["name"] as? String, "Kedi")
        XCTAssertEqual(pets[0]["hidden"] as? Bool, false)
    }

    // MARK: - Migration and repair

    func testLegacyPetIsMigratedOnce() throws {
        let before = try importSampleWalk(into: legacyDir)
        XCTAssertNotNil(before.actions["walk"])

        let library = makeLibrary()
        let pets = try library.pets()
        XCTAssertEqual(pets.count, 1)
        XCTAssertEqual(pets[0].name, "Pet 1")
        XCTAssertNotNil(pets[0].id.range(of: "^[a-z0-9-]+$", options: .regularExpression))
        XCTAssertFalse(legacyFolderExists, "only the tombstone file is left at the legacy path")
        XCTAssertEqual(try library.store(for: pets[0].id).loadManifest(), before)
        XCTAssertEqual(try library.store(for: pets[0].id).loadFrames(.walk).count, before.actions["walk"]?.frameCount)
        XCTAssertEqual(notifications, 1)

        let indexBytes = try Data(contentsOf: indexURL)
        XCTAssertEqual(try library.pets(), pets)
        XCTAssertEqual(try makeLibrary().pets(), pets)
        XCTAssertEqual(try Data(contentsOf: indexURL), indexBytes)
        XCTAssertEqual(notifications, 1)
    }

    func testLegacyFolderWithoutManifestIsLeftAlone() throws {
        try fileManager.createDirectory(at: legacyDir, withIntermediateDirectories: true)
        try Data("x".utf8).write(to: legacyDir.appendingPathComponent("note.txt"))

        let library = makeLibrary()
        XCTAssertEqual(try library.pets(), [])
        XCTAssertTrue(fileManager.fileExists(atPath: legacyDir.appendingPathComponent("note.txt").path))
        XCTAssertFalse(fileManager.fileExists(atPath: indexURL.path))
    }

    func testUnindexedFolderWithManifestIsAdopted() throws {
        let library = makeLibrary()
        try library.addPet(named: "Pet 1")
        try writeMinimalManifest(in: petFolder("abc"))

        let pets = try library.pets()
        XCTAssertEqual(pets.map(\.name), ["Pet 1", "Pet 2"])
        XCTAssertEqual(pets[1].id, "abc")
        XCTAssertFalse(pets[1].hidden)
    }

    func testAdoptionIgnoresFoldersWithoutManifestOrWithInvalidNames() throws {
        try fileManager.createDirectory(at: petFolder("empty"), withIntermediateDirectories: true)
        try writeMinimalManifest(in: petFolder("Bad Name"))

        let library = makeLibrary()
        XCTAssertEqual(try library.pets(), [])
        XCTAssertTrue(fileManager.fileExists(atPath: petFolder("Bad Name").appendingPathComponent("pet.json").path))
        XCTAssertTrue(fileManager.fileExists(atPath: petFolder("empty").path))
    }

    func testAdoptionGoesBeyondTheLimit() throws {
        let library = makeLibrary()
        for _ in 0..<PetLibrary.maximumPets {
            try library.addPet(named: nil)
        }
        try writeMinimalManifest(in: petFolder("found"))

        let pets = try library.pets()
        XCTAssertEqual(pets.count, 6)
        XCTAssertEqual(pets.last?.id, "found")
        XCTAssertEqual(pets.last?.name, "Pet 6")
    }

    func testHalfFinishedMigrationIsRepaired() throws {
        _ = try importSampleWalk(into: petFolder("pet-1234abcd"))

        let pets = try makeLibrary().pets()
        XCTAssertEqual(pets.count, 1)
        XCTAssertEqual(pets[0].id, "pet-1234abcd")
        XCTAssertEqual(pets[0].name, "Pet 1")
    }

    func testCorruptIndexIsSetAsideAndRebuilt() throws {
        try writeMinimalManifest(in: petFolder("abc"))
        try writeIndex("not json")

        let pets = try makeLibrary().pets()
        XCTAssertEqual(pets.map(\.id), ["abc"])
        XCTAssertEqual(pets[0].name, "Pet 1")

        let corrupt = try fileManager.contentsOfDirectory(atPath: root.path)
            .filter { $0.hasPrefix("pets.json.corrupt-") }
        XCTAssertEqual(corrupt.count, 1)
        let saved = try Data(contentsOf: root.appendingPathComponent(corrupt[0]))
        XCTAssertEqual(String(decoding: saved, as: UTF8.self), "not json")
        XCTAssertNotNil(try? indexObject())
    }

    func testBadEntriesAreDroppedAndTheRestKeepTheirNames() throws {
        let original = #"{"version":1,"pets":[{"id":"kedi","name":"Kedi","hidden":true},"#
            + #"{"id":"../escape","name":"Kaçak","hidden":false},"#
            + #"{"id":"kedi","name":"İkiz","hidden":false},"#
            + #"{"id":"kopek","name":"Köpek","hidden":false}]}"#
        try writeIndex(original)

        let library = makeLibrary()
        XCTAssertEqual(try library.pets(), [
            PetRecord(id: "kedi", name: "Kedi", hidden: true),
            PetRecord(id: "kopek", name: "Köpek", hidden: false),
        ])
        let corrupt = try corruptCopies()
        XCTAssertEqual(corrupt.count, 1)
        let saved = try Data(contentsOf: root.appendingPathComponent(corrupt[0]))
        XCTAssertEqual(String(decoding: saved, as: UTF8.self), original)
        XCTAssertEqual(notifications, 1)

        XCTAssertEqual(try library.pets().count, 2)
        XCTAssertEqual(try corruptCopies().count, 1)
    }

    func testCleanedIndexSurvivesALaterFailingRepairStep() throws {
        let original = #"{"version":1,"pets":[{"id":"kedi","name":"Kedi","hidden":true},"#
            + #"{"id":"../escape","name":"Kaçak","hidden":false}]}"#
        try writeIndex(original)
        _ = try importSampleWalk(into: legacyDir)
        try fileManager.createDirectory(at: petsDir, withIntermediateDirectories: true)
        try setPermissions(0o555, of: petsDir)

        XCTAssertThrowsError(try makeLibrary().pets())
        XCTAssertTrue(fileManager.fileExists(atPath: indexURL.path))
        let corrupt = try corruptCopies()
        XCTAssertEqual(corrupt.count, 1)
        let saved = try Data(contentsOf: root.appendingPathComponent(corrupt[0]))
        XCTAssertEqual(String(decoding: saved, as: UTF8.self), original)

        try setPermissions(0o755, of: petsDir)
        let pets = try makeLibrary().pets()
        XCTAssertEqual(pets.first, PetRecord(id: "kedi", name: "Kedi", hidden: true))
        XCTAssertEqual(pets.map(\.name), ["Kedi", "Pet 1"])
        XCTAssertFalse(legacyFolderExists, "only the tombstone file is left at the legacy path")
        XCTAssertEqual(try corruptCopies().count, 1)
    }

    func testUnreadableIndexThrowsAndChangesNothing() throws {
        let library = makeLibrary()
        try library.addPet(named: "Kedi")
        let bytes = try Data(contentsOf: indexURL)
        try setPermissions(0o000, of: indexURL)

        XCTAssertThrowsError(try library.pets())
        XCTAssertThrowsError(try library.addPet(named: "Köpek"))

        try setPermissions(0o644, of: indexURL)
        XCTAssertEqual(try Data(contentsOf: indexURL), bytes)
        XCTAssertEqual(try corruptCopies(), [])
        XCTAssertEqual(try library.pets().map(\.name), ["Kedi"])
    }

    func testFailedMigrationRenameThrowsAndKeepsLegacyFolder() throws {
        let before = try importSampleWalk(into: legacyDir)
        try fileManager.createDirectory(at: petsDir, withIntermediateDirectories: true)
        try setPermissions(0o555, of: petsDir)

        XCTAssertThrowsError(try makeLibrary().pets())
        XCTAssertEqual(try PetStore(root: legacyDir).loadManifest(), before)
        XCTAssertEqual(try fileManager.contentsOfDirectory(atPath: petsDir.path), [])
        XCTAssertFalse(fileManager.fileExists(atPath: indexURL.path))
        XCTAssertEqual(notifications, 0)
    }

    func testNewerIndexVersionIsNeitherRepairedNorWritten() throws {
        let newer = #"{"version":2,"pets":[{"id":"kedi","name":"Kedi","hidden":false}],"extra":true}"#
        try writeIndex(newer)
        try writeMinimalManifest(in: petFolder("found"))
        _ = try importSampleWalk(into: legacyDir)

        let library = makeLibrary()
        XCTAssertThrowsError(try library.pets()) { error in
            XCTAssertEqual(error as? PetLibraryError, .unsupportedVersion(2))
        }
        XCTAssertThrowsError(try library.addPet(named: nil)) { error in
            XCTAssertEqual(error as? PetLibraryError, .unsupportedVersion(2))
        }
        XCTAssertEqual(String(decoding: try Data(contentsOf: indexURL), as: UTF8.self), newer)
        XCTAssertTrue(fileManager.fileExists(atPath: legacyDir.appendingPathComponent("pet.json").path))
        XCTAssertEqual(try corruptCopies(), [])
        XCTAssertEqual(notifications, 0)
    }

    func testIndexedPetWithoutFolderIsAnEmptyPet() throws {
        try writeIndex(#"{"version":1,"pets":[{"id":"ghost","name":"Hayalet","hidden":true}]}"#)
        // A library that already has its tombstone, so this read has nothing to repair.
        try Data("tombstone".utf8).write(to: root.appendingPathComponent("pet"))

        let library = makeLibrary()
        XCTAssertEqual(try library.pets(), [PetRecord(id: "ghost", name: "Hayalet", hidden: true)])
        XCTAssertEqual(try library.store(for: "ghost").loadManifest(), PetManifest())
        XCTAssertFalse(fileManager.fileExists(atPath: root.appendingPathComponent("pets.lock").path))
        XCTAssertEqual(notifications, 0)
    }

    // MARK: - Mutations

    func testAddPetGeneratesDistinctSafeIds() throws {
        let library = makeLibrary()
        let first = try library.addPet(named: nil)
        let second = try library.addPet(named: "  Kedi ")
        XCTAssertEqual(first.name, "Pet 1")
        XCTAssertEqual(second.name, "Kedi")
        XCTAssertNotEqual(first.id, second.id)
        for pet in [first, second] {
            XCTAssertNotNil(pet.id.range(of: "^[a-z0-9-]+$", options: .regularExpression), pet.id)
        }
        XCTAssertEqual(try library.pets(), [first, second])
        XCTAssertEqual(notifications, 2)
    }

    func testAddPetStopsAtTheLimit() throws {
        let library = makeLibrary()
        for _ in 0..<PetLibrary.maximumPets {
            try library.addPet(named: nil)
        }
        XCTAssertThrowsError(try library.addPet(named: nil)) { error in
            XCTAssertEqual(error as? PetLibraryError, .limitReached(5))
        }
        XCTAssertEqual(try library.pets().count, 5)
    }

    func testAddPetRejectsInvalidNames() throws {
        let library = makeLibrary()
        try library.addPet(named: "Kedi")
        XCTAssertThrowsError(try library.addPet(named: "kEDi")) { error in
            XCTAssertEqual(error as? PetLibraryError, .invalidName(.duplicate))
        }
        XCTAssertThrowsError(try library.addPet(named: "  ")) { error in
            XCTAssertEqual(error as? PetLibraryError, .invalidName(.empty))
        }
        XCTAssertThrowsError(try library.addPet(named: String(repeating: "x", count: 31))) { error in
            XCTAssertEqual(error as? PetLibraryError, .invalidName(.tooLong(max: 30)))
        }
        XCTAssertEqual(try library.pets().map(\.name), ["Kedi"])
        XCTAssertEqual(notifications, 1)
    }

    func testPetNamedMatchesIgnoringCase() throws {
        let library = makeLibrary()
        let kedi = try library.addPet(named: "Kedi")
        XCTAssertEqual(try library.pet(named: "kEDI"), kedi)
        XCTAssertNil(try library.pet(named: "Köpek"))
    }

    func testRenameKeepsIdAndFolder() throws {
        let library = makeLibrary()
        let pet = try library.addPet(named: "Kedi")
        try writeMinimalManifest(in: petFolder(pet.id))

        try library.rename(pet.id, to: " Pamuk ")
        XCTAssertEqual(try library.pets(), [PetRecord(id: pet.id, name: "Pamuk", hidden: false)])
        XCTAssertTrue(fileManager.fileExists(atPath: petFolder(pet.id).appendingPathComponent("pet.json").path))
    }

    func testRenameRejectsAnotherPetsNameButAllowsItsOwn() throws {
        let library = makeLibrary()
        let kedi = try library.addPet(named: "Kedi")
        try library.addPet(named: "Köpek")

        XCTAssertThrowsError(try library.rename(kedi.id, to: "KÖPEK")) { error in
            XCTAssertEqual(error as? PetLibraryError, .invalidName(.duplicate))
        }
        try library.rename(kedi.id, to: "KEDI")
        XCTAssertEqual(try library.pets().map(\.name), ["KEDI", "Köpek"])
        XCTAssertThrowsError(try library.rename("nope", to: "X")) { error in
            XCTAssertEqual(error as? PetLibraryError, .unknownPet("nope"))
        }
    }

    func testSetHiddenPersists() throws {
        let library = makeLibrary()
        let pet = try library.addPet(named: nil)
        try library.setHidden(true, for: pet.id)
        XCTAssertEqual(try makeLibrary().pets().first?.hidden, true)
        try library.setHidden(false, for: pet.id)
        XCTAssertEqual(try makeLibrary().pets().first?.hidden, false)
        XCTAssertThrowsError(try library.setHidden(true, for: "nope")) { error in
            XCTAssertEqual(error as? PetLibraryError, .unknownPet("nope"))
        }
    }

    func testRemoveMovesFolderToTrashAndDropsRecord() throws {
        let library = makeLibrary()
        let kedi = try library.addPet(named: "Kedi")
        let kopek = try library.addPet(named: "Köpek")
        try writeMinimalManifest(in: petFolder(kedi.id))
        try writeMinimalManifest(in: petFolder(kopek.id))

        try library.remove(kedi.id)
        XCTAssertFalse(fileManager.fileExists(atPath: petFolder(kedi.id).path))
        XCTAssertEqual(try library.pets(), [kopek])
        XCTAssertTrue(fileManager.fileExists(atPath: petFolder(kopek.id).appendingPathComponent("pet.json").path))
        let trashed = try fileManager.contentsOfDirectory(atPath: trashDir.path)
        XCTAssertEqual(trashed.count, 1)
        XCTAssertTrue(trashed[0].hasPrefix(kedi.id))
    }

    func testRemoveWithoutFolderJustDropsRecord() throws {
        let library = makeLibrary(trash: { _ in XCTFail("nothing to trash") })
        let pet = try library.addPet(named: nil)
        try library.remove(pet.id)
        XCTAssertEqual(try library.pets(), [])
        XCTAssertThrowsError(try library.remove(pet.id)) { error in
            XCTAssertEqual(error as? PetLibraryError, .unknownPet(pet.id))
        }
    }

    func testFailedTrashChangesNothing() throws {
        struct Refused: Error {}
        let library = makeLibrary(trash: { _ in throw Refused() })
        let pet = try library.addPet(named: "Kedi")
        try writeMinimalManifest(in: petFolder(pet.id))
        let notificationsBefore = notifications

        XCTAssertThrowsError(try library.remove(pet.id)) { error in
            XCTAssertEqual(error as? PetLibraryError, .trashFailed)
        }
        XCTAssertTrue(fileManager.fileExists(atPath: petFolder(pet.id).appendingPathComponent("pet.json").path))
        XCTAssertEqual(try library.pets(), [pet])
        XCTAssertEqual(notifications, notificationsBefore)
    }

    // MARK: - Writing into a pet

    func testWritingRunsOnTheListedPetsStore() throws {
        let library = makeLibrary()
        let pet = try library.addPet(named: "Kedi")
        let written = try library.writing(to: pet.id) { store -> Bool in
            try store.saveAction(.sit, source: RGBAImage(width: 2, height: 2, fill: (0, 0, 0, 255)),
                                 frames: [RGBAImage(width: 2, height: 2, fill: (1, 0, 0, 255)),
                                          RGBAImage(width: 2, height: 2, fill: (2, 0, 0, 255))],
                                 excluded: [], scale: 1, frameCountHint: nil)
            return true
        }
        XCTAssertTrue(written)
        XCTAssertEqual(Array(try library.store(for: pet.id).loadManifest().actions.keys), ["sit"])
        XCTAssertEqual(try library.pets(), [pet])
    }

    func testWritingIntoARemovedPetWritesNothing() throws {
        let library = makeLibrary()
        let kedi = try library.addPet(named: "Kedi")
        let kopek = try library.addPet(named: "Köpek")
        try library.remove(kedi.id)

        XCTAssertThrowsError(try library.writing(to: kedi.id) { _ in XCTFail("must not run") }) { error in
            XCTAssertEqual(error as? PetLibraryError, .unknownPet(kedi.id))
        }
        XCTAssertFalse(fileManager.fileExists(atPath: petFolder(kedi.id).path))
        XCTAssertEqual(try library.pets(), [kopek])
    }

    // MARK: - Concurrency

    func testConcurrentInstancesLoseNothingAndMigrateOnce() throws {
        _ = try importSampleWalk(into: legacyDir)
        let libraries = [makeLibrary(), makeLibrary()]
        let failures = FailureLog()
        let group = DispatchGroup()

        for library in libraries {
            DispatchQueue.global().async(group: group) {
                do {
                    _ = try library.pets()
                    for _ in 0..<20 {
                        let pet = try library.addPet(named: nil)
                        try Data(#"{"version":1,"actions":{}}"#.utf8)
                            .write(to: self.makeFolder(id: pet.id))
                        if try !library.pets().contains(where: { $0.id == pet.id }) {
                            failures.append("lost \(pet.id)")
                        }
                        try library.remove(pet.id)
                    }
                } catch {
                    failures.append("\(error)")
                }
            }
        }
        XCTAssertEqual(group.wait(timeout: .now() + 60), .success)
        XCTAssertEqual(failures.entries, [])

        XCTAssertNotNil(try? indexObject())
        let pets = try makeLibrary().pets()
        XCTAssertEqual(pets.count, 1)
        XCTAssertEqual(pets.first?.name, "Pet 1")
        XCTAssertFalse(legacyFolderExists, "only the tombstone file is left at the legacy path")
        XCTAssertEqual(try fileManager.contentsOfDirectory(atPath: petsDir.path), pets.map(\.id))
        XCTAssertEqual(try fileManager.contentsOfDirectory(atPath: trashDir.path).count, 40)
    }

    /// Creates the pet's folder and returns its manifest URL.
    private func makeFolder(id: String) throws -> URL {
        let folder = petFolder(id)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        return folder.appendingPathComponent("pet.json")
    }
}

private final class Counter: @unchecked Sendable {
    private let lock = NSLock()
    private var count = 0

    func increment() {
        lock.lock()
        count += 1
        lock.unlock()
    }

    var value: Int {
        lock.lock()
        defer { lock.unlock() }
        return count
    }
}

private final class FailureLog: @unchecked Sendable {
    private let lock = NSLock()
    private var items: [String] = []

    func append(_ item: String) {
        lock.lock()
        items.append(item)
        lock.unlock()
    }

    var entries: [String] {
        lock.lock()
        defer { lock.unlock() }
        return items
    }
}

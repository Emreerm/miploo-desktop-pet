import Foundation
import XCTest
@testable import ScreenPetCore

/// Runs the built `screenpet-cli` against a temporary library: writes under the library lock, name matching,
/// name characters, a busy lock and the legacy-path tombstone.
final class CLIPetWriteTests: XCTestCase {
    private struct Result {
        let status: Int32
        let stdout: String
        let stderr: String
    }

    private var tempDir: URL!
    private var library: URL { tempDir.appendingPathComponent("library", isDirectory: true) }

    override func setUpWithError() throws {
        tempDir = FileManager.default.temporaryDirectory
            .appendingPathComponent("CLIPetWriteTests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: tempDir, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        if let tempDir, FileManager.default.fileExists(atPath: tempDir.path) {
            try FileManager.default.removeItem(at: tempDir)
        }
    }

    // MARK: - Helpers

    private func binaryURL() throws -> URL {
        let binary = Bundle(for: Self.self).bundleURL.deletingLastPathComponent().appendingPathComponent("screenpet-cli")
        guard FileManager.default.isExecutableFile(atPath: binary.path) else {
            XCTFail("screenpet-cli not found at \(binary.path); run `swift build` before `swift test`")
            throw CocoaError(.fileNoSuchFile)
        }
        return binary
    }

    private func start(_ arguments: [String]) throws -> (Process, Pipe, Pipe) {
        let process = Process()
        process.executableURL = try binaryURL()
        process.arguments = arguments
        let out = Pipe(), err = Pipe()
        process.standardOutput = out
        process.standardError = err
        try process.run()
        return (process, out, err)
    }

    private func finish(_ running: (Process, Pipe, Pipe)) -> Result {
        let outData = running.1.fileHandleForReading.readDataToEndOfFile()
        let errData = running.2.fileHandleForReading.readDataToEndOfFile()
        running.0.waitUntilExit()
        return Result(status: running.0.terminationStatus, stdout: String(decoding: outData, as: UTF8.self),
                      stderr: String(decoding: errData, as: UTF8.self))
    }

    /// The command with `--library` pointing at the temporary library.
    private func lib(_ arguments: [String]) throws -> Result {
        finish(try start(arguments + ["--library", library.path]))
    }

    private func fixture(_ name: String) throws -> String {
        try XCTUnwrap(Bundle.module.url(forResource: name, withExtension: "png", subdirectory: "Fixtures")).path
    }

    private func assertFails(_ result: Result, with line: String, file: StaticString = #filePath, line number: UInt = #line) {
        XCTAssertEqual(result.status, 1, file: file, line: number)
        XCTAssertEqual(result.stderr, "screenpet-cli: \(line)\n", file: file, line: number)
    }

    private func petLibrary() -> PetLibrary {
        PetLibrary(root: library, trash: { _ in }, notify: {})
    }

    // MARK: - Writes under the lock

    /// Several processes import different actions into one pet at once. Every saved action is in the manifest and
    /// each one's frame count matches its files: no save is lost by another save rewriting an older manifest.
    func testConcurrentImportsIntoOnePetKeepEverySavedAction() throws {
        XCTAssertEqual(try lib(["add-pet", "Kedi"]).status, 0)
        let walk = try fixture("sample-walk")
        let actions: [PetAction] = [.walk, .run, .idle, .sit, .stretch, .sleep, .fall, .petted]
        for round in 0..<3 {
            let running = try actions.map {
                try start(["import", walk, "--action", $0.rawValue, "--pet", "Kedi", "--frames", "6",
                           "--library", library.path] + ($0 == .walk ? [] : ["--scale", "1"]))
            }
            let results = running.map(finish)
            for (action, result) in zip(actions, results) {
                XCTAssertEqual(result.status, 0, "round \(round) \(action): \(result.stderr)")
            }
            let pet = try XCTUnwrap(try petLibrary().pet(named: "Kedi"))
            let store = petLibrary().store(for: pet.id)
            let manifest = try store.loadManifest()
            XCTAssertEqual(Set(manifest.actions.keys), Set(actions.map(\.rawValue)), "round \(round)")
            for action in actions {
                XCTAssertEqual(try store.loadAllFrames(action).count, manifest.actions[action.rawValue]?.frameCount,
                               "round \(round) \(action)")
            }
        }
    }

    func testRootModeWritesWithoutALibraryLock() throws {
        let folder = tempDir.appendingPathComponent("single", isDirectory: true)
        let result = finish(try start(["import", try fixture("sample-walk"), "--action", "walk", "--root", folder.path]))
        XCTAssertEqual(result.status, 0, result.stderr)
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: tempDir.path).sorted(), ["single"])
        XCTAssertNotNil(try PetStore(root: folder).loadManifest().actions["walk"])
    }

    func testExcludeRewritesOnlyTheManifest() throws {
        XCTAssertEqual(try lib(["import", try fixture("sample-walk"), "--action", "walk"]).status, 0)
        let pet = try XCTUnwrap(try petLibrary().defaultPet(createIfNone: false))
        let store = petLibrary().store(for: pet.id)
        let frame = library.appendingPathComponent("pets/\(pet.id)/walk/frame-00.png")
        let before = try Data(contentsOf: frame)

        let result = try lib(["exclude", "--action", "walk", "--frames", "1,3"])
        XCTAssertEqual(result.status, 0, result.stderr)
        XCTAssertEqual(try store.loadManifest().actions["walk"]?.excludedFrames, [0, 2])
        XCTAssertEqual(try Data(contentsOf: frame), before)
    }

    // MARK: - Names

    func testAmbiguousPetNameFailsAndTheExactNameWins() throws {
        XCTAssertEqual(try lib(["add-pet", "isik"]).status, 0)
        XCTAssertEqual(try lib(["add-pet", "ısık"]).status, 0)

        assertFails(try lib(["import", try fixture("sample-walk"), "--action", "walk", "--pet", "ISIK"]),
                    with: "the name 'ISIK' matches more than one pet: isik, ısık; type the name exactly")
        assertFails(try lib(["status", "--pet", "ISIK"]),
                    with: "the name 'ISIK' matches more than one pet: isik, ısık; type the name exactly")

        let exact = try lib(["import", try fixture("sample-walk"), "--action", "walk", "--pet", "ısık"])
        XCTAssertEqual(exact.status, 0, exact.stderr)
        let records = try petLibrary().pets()
        XCTAssertEqual(try petLibrary().store(for: records[0].id).loadManifest().actions.count, 0)
        XCTAssertNotNil(try petLibrary().store(for: records[1].id).loadManifest().actions["walk"])
    }

    func testNamesWithControlOrBidiCharactersAreRefused() throws {
        assertFails(try lib(["add-pet", "\u{202E}Kedi"]), with: "the name contains characters that cannot be used")
        assertFails(try lib(["add-pet", "Ke\u{7}di"]), with: "the name contains characters that cannot be used")
        let spaced = try lib(["add-pet", "Ke\n\tdi"])
        XCTAssertEqual(spaced.status, 0, spaced.stderr)
        XCTAssertEqual(spaced.stdout, "{\"name\":\"Ke di\",\"added\":true}\n")
    }

    // MARK: - Busy lock

    func testABusyLibraryGivesUpWithOneLine() throws {
        XCTAssertEqual(try lib(["add-pet", "Kedi"]).status, 0)
        let fd = open(library.appendingPathComponent("pets.lock").path, O_RDWR)
        XCTAssertGreaterThanOrEqual(fd, 0)
        defer { close(fd) }
        XCTAssertEqual(flock(fd, LOCK_EX), 0)

        let started = Date()
        assertFails(try lib(["import", try fixture("sample-walk"), "--action", "walk", "--pet", "Kedi"]),
                    with: "the pet library is busy; try again")
        let waited = Date().timeIntervalSince(started)
        XCTAssertGreaterThanOrEqual(waited, FileLock.defaultTimeout)
        XCTAssertLessThan(waited, FileLock.defaultTimeout + 5)
        let pet = try XCTUnwrap(try petLibrary().pets().first)
        XCTAssertEqual(try petLibrary().store(for: pet.id).loadManifest().actions.count, 0, "nothing was saved")
    }

    // MARK: - Legacy path

    /// What an older CLI does after the upgrade: `--root <library>/pet`. It fails, and the library keeps one pet.
    func testAnOldStyleWriteIntoTheLegacyFolderFailsAfterMigration() throws {
        let legacy = library.appendingPathComponent("pet", isDirectory: true)
        let walk = try fixture("sample-walk")
        XCTAssertEqual(finish(try start(["import", walk, "--action", "walk", "--root", legacy.path])).status, 0)
        XCTAssertEqual(try lib(["pets"]).stdout, "{\"name\":\"Pet 1\",\"hidden\":false,\"actions\":[\"walk\"]}\n")

        let old = finish(try start(["import-sheet", try fixture("sample-grid8"), "--root", legacy.path]))
        XCTAssertEqual(old.status, 1)
        XCTAssertEqual(try lib(["pets"]).stdout, "{\"name\":\"Pet 1\",\"hidden\":false,\"actions\":[\"walk\"]}\n")
    }
}

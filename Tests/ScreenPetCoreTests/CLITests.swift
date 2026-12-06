import Foundation
import XCTest
@testable import ScreenPetCore

/// Runs the built `screenpet-cli` binary against a temporary pet folder.
final class CLITests: XCTestCase {
    private struct Result {
        let status: Int32
        let stdout: String
        let stderr: String
    }

    private var tempDir: URL!
    private var root: URL { tempDir.appendingPathComponent("pet", isDirectory: true) }

    override func setUpWithError() throws {
        tempDir = FileManager.default.temporaryDirectory
            .appendingPathComponent("CLITests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: tempDir, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        if let tempDir, FileManager.default.fileExists(atPath: tempDir.path) {
            try FileManager.default.removeItem(at: tempDir)
        }
    }

    // MARK: - Helpers

    /// The CLI sits next to the test bundle in the build products directory (e.g. `.build/debug`),
    /// so it is found the same way whatever the current working directory is.
    private func binaryURL() throws -> URL {
        let productsDir = Bundle(for: Self.self).bundleURL.deletingLastPathComponent()
        let binary = productsDir.appendingPathComponent("screenpet-cli")
        guard FileManager.default.isExecutableFile(atPath: binary.path) else {
            XCTFail("screenpet-cli not found at \(binary.path); run `swift build` before `swift test`")
            throw CocoaError(.fileNoSuchFile)
        }
        return binary
    }

    private func cli(_ arguments: [String], withRoot: Bool = true) throws -> Result {
        let process = Process()
        process.executableURL = try binaryURL()
        process.arguments = arguments + (withRoot ? ["--root", root.path] : [])
        let out = Pipe(), err = Pipe()
        process.standardOutput = out
        process.standardError = err
        try process.run()
        let outData = out.fileHandleForReading.readDataToEndOfFile()
        let errData = err.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        return Result(
            status: process.terminationStatus,
            stdout: String(decoding: outData, as: UTF8.self),
            stderr: String(decoding: errData, as: UTF8.self)
        )
    }

    private func fixturePath() throws -> String {
        try XCTUnwrap(
            Bundle.module.url(forResource: "sample-walk", withExtension: "png", subdirectory: "Fixtures")
        ).path
    }

    private func json(_ text: String) throws -> [String: Any] {
        let object = try JSONSerialization.jsonObject(with: Data(text.utf8))
        return try XCTUnwrap(object as? [String: Any], "not a JSON object: \(text)")
    }

    private func importWalk(_ extra: [String] = []) throws -> Result {
        let result = try cli(["import", try fixturePath(), "--action", "walk"] + extra)
        XCTAssertEqual(result.status, 0, result.stderr)
        return result
    }

    private func assertFails(_ result: Result, file: StaticString = #filePath, line: UInt = #line) {
        XCTAssertEqual(result.status, 1, "stdout: \(result.stdout)", file: file, line: line)
        XCTAssertFalse(result.stderr.isEmpty, "expected an error message on stderr", file: file, line: line)
        XCTAssertEqual(result.stderr.trimmingCharacters(in: .newlines).components(separatedBy: "\n").count, 1,
                       "expected a one-line error: \(result.stderr)", file: file, line: line)
    }

    // MARK: - import

    func testImportFixtureStoresEightFrames() throws {
        let imported = try importWalk()
        let line = try json(imported.stdout)
        XCTAssertEqual(line["action"] as? String, "walk")
        XCTAssertEqual(line["frames"] as? Int, 8)
        XCTAssertEqual(line["detected"] as? Int, 8)
        XCTAssertEqual(line["expected"] as? Int, 8)
        XCTAssertEqual(line["usedEqualSplit"] as? Bool, false)
        XCTAssertEqual(line["scale"] as? Double, 1.0)
        XCTAssertEqual(imported.stdout.components(separatedBy: "\n").filter { !$0.isEmpty }.count, 1)

        let status = try cli(["status"])
        XCTAssertEqual(status.status, 0, status.stderr)
        let actions = try XCTUnwrap(try json(status.stdout)["actions"] as? [String: Any])
        let walk = try XCTUnwrap(actions["walk"] as? [String: Any])
        XCTAssertEqual(walk["frames"] as? Int, 8)
        XCTAssertEqual(walk["excluded"] as? [Int], [])
        XCTAssertEqual(walk["scale"] as? Double, 1.0)
    }

    func testImportWithExcludeDropsFrameSeven() throws {
        _ = try importWalk(["--exclude", "7"])
        XCTAssertEqual(try PetStore(root: root).loadFrames(.walk).count, 7)
        XCTAssertEqual(try PetStore(root: root).loadManifest().actions["walk"]?.excludedFrames, [6])

        let actions = try XCTUnwrap(try json(try cli(["status"]).stdout)["actions"] as? [String: Any])
        XCTAssertEqual((actions["walk"] as? [String: Any])?["excluded"] as? [Int], [7])
    }

    func testImportWritesPreview() throws {
        let preview = tempDir.appendingPathComponent("preview.png")
        _ = try importWalk(["--preview", preview.path])
        let image = try RGBAImage(contentsOf: preview)
        let frame = try XCTUnwrap(try PetStore(root: root).loadAllFrames(.walk).first)
        XCTAssertEqual(image.width, 8 * frame.width + 9 * 8)
        XCTAssertEqual(image.height, frame.height + 2 * 8)
    }

    func testImportReportsCountMismatch() throws {
        let result = try cli(["import", try fixturePath(), "--action", "idle"])
        XCTAssertEqual(result.status, 0, result.stderr)
        let line = try json(result.stdout)
        XCTAssertEqual(line["detected"] as? Int, 8)
        XCTAssertEqual(line["expected"] as? Int, 6)
        XCTAssertEqual(line["frames"] as? Int, 8)
    }

    func testImportWithFrameHintSplitsEqually() throws {
        let result = try cli(["import", try fixturePath(), "--action", "walk", "--frames", "4"])
        XCTAssertEqual(result.status, 0, result.stderr)
        let line = try json(result.stdout)
        XCTAssertEqual(line["frames"] as? Int, 4)
        XCTAssertEqual(line["usedEqualSplit"] as? Bool, true)
        XCTAssertEqual(try PetStore(root: root).loadManifest().actions["walk"]?.frameCountHint, 4)
    }

    func testImportWithScaleStoresIt() throws {
        let result = try cli(["import", try fixturePath(), "--action", "sit", "--scale", "1.5"])
        XCTAssertEqual(result.status, 0, result.stderr)
        XCTAssertEqual(try json(result.stdout)["scale"] as? Double, 1.5)
        XCTAssertEqual(try PetStore(root: root).loadManifest().actions["sit"]?.scale, 1.5)
    }

    func testImportNonSheetFails() throws {
        let white = tempDir.appendingPathComponent("white.png")
        try RGBAImage(width: 40, height: 20, fill: (255, 255, 255, 255)).writePNG(to: white)

        let result = try cli(["import", white.path, "--action", "walk"])
        assertFails(result)
        XCTAssertTrue(result.stderr.lowercased().contains("magenta"), result.stderr)
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.appendingPathComponent("pet.json").path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.appendingPathComponent("walk").path))
    }

    func testImportPhotoWithSmallMagentaPatchFails() throws {
        var photo = RGBAImage(width: 300, height: 200, fill: (90, 120, 80, 255))
        for y in 50..<56 {
            for x in 100..<106 {
                photo.setPixel(x, y, (255, 0, 255, 255))
            }
        }
        let path = tempDir.appendingPathComponent("photo.png")
        try photo.writePNG(to: path)

        let result = try cli(["import", path.path, "--action", "walk"])
        assertFails(result)
        XCTAssertTrue(result.stderr.lowercased().contains("magenta"), result.stderr)
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.appendingPathComponent("pet.json").path))
    }

    func testImportRejectsKeepingFewerThanTwoFrames() throws {
        let fixture = try fixturePath()
        let tooManyExcluded = try cli(["import", fixture, "--action", "walk", "--exclude", "1,2,3,4,5,6,7"])
        assertFails(tooManyExcluded)
        XCTAssertTrue(tooManyExcluded.stderr.contains("2"), tooManyExcluded.stderr)
        assertFails(try cli(["import", fixture, "--action", "walk", "--frames", "1"]))
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.appendingPathComponent("pet.json").path))
    }

    func testImportRejectsScaleForWalk() throws {
        let result = try cli(["import", try fixturePath(), "--action", "walk", "--scale", "2"])
        assertFails(result)
        XCTAssertTrue(result.stderr.contains("walk"), result.stderr)
        XCTAssertTrue(result.stderr.contains("1.0"), result.stderr)
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.appendingPathComponent("pet.json").path))
    }

    func testUnknownActionFails() throws {
        assertFails(try cli(["import", try fixturePath(), "--action", "dance"]))
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.path))
    }

    func testImportRejectsInvalidArguments() throws {
        let fixture = try fixturePath()
        assertFails(try cli(["import", fixture, "--action", "walk", "--frames", "0"]))
        assertFails(try cli(["import", fixture, "--action", "walk", "--frames", "two"]))
        assertFails(try cli(["import", fixture, "--action", "sit", "--scale", "0"]))
        assertFails(try cli(["import", fixture, "--action", "sit", "--scale", "-1"]))
        assertFails(try cli(["import", fixture, "--action", "walk", "--exclude", "9"]))
        assertFails(try cli(["import", fixture, "--action", "walk", "--exclude", "0"]))
        assertFails(try cli(["import", fixture, "--action", "walk", "--exclude", "1,2,3,4,5,6,7,8"]))
        assertFails(try cli(["import", fixture]))
        assertFails(try cli(["import", "--action", "walk"]))
        assertFails(try cli(["import", fixture, "--action", "walk", "--bogus", "1"]))
        assertFails(try cli(["import", tempDir.appendingPathComponent("missing.png").path, "--action", "walk"]))
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.appendingPathComponent("pet.json").path))
    }

    // MARK: - exclude

    func testExcludeUpdatesWithoutReimport() throws {
        _ = try importWalk(["--exclude", "7"])
        let framesBefore = try PetStore(root: root).loadAllFrames(.walk)
        let preview = tempDir.appendingPathComponent("exclude-preview.png")

        let result = try cli(["exclude", "--action", "walk", "--frames", "2,7", "--preview", preview.path])
        XCTAssertEqual(result.status, 0, result.stderr)

        let store = PetStore(root: root)
        XCTAssertEqual(try store.loadManifest().actions["walk"]?.excludedFrames, [1, 6])
        XCTAssertEqual(try store.loadFrames(.walk).count, 6)
        XCTAssertEqual(try store.loadAllFrames(.walk), framesBefore, "frames must survive re-selection unchanged")
        XCTAssertTrue(FileManager.default.fileExists(atPath: preview.path))

        let actions = try XCTUnwrap(try json(try cli(["status"]).stdout)["actions"] as? [String: Any])
        XCTAssertEqual((actions["walk"] as? [String: Any])?["excluded"] as? [Int], [2, 7])
    }

    func testExcludeKeepsScaleAndHint() throws {
        let imported = try cli(["import", try fixturePath(), "--action", "sit", "--scale", "1.25", "--frames", "6"])
        XCTAssertEqual(imported.status, 0, imported.stderr)
        XCTAssertEqual(try cli(["exclude", "--action", "sit", "--frames", "1"]).status, 0)
        let entry = try XCTUnwrap(try PetStore(root: root).loadManifest().actions["sit"])
        XCTAssertEqual(entry.scale, 1.25)
        XCTAssertEqual(entry.frameCountHint, 6)
        XCTAssertEqual(entry.excludedFrames, [0])
    }

    func testExcludeRejectsKeepingFewerThanTwoFrames() throws {
        _ = try importWalk()
        let result = try cli(["exclude", "--action", "walk", "--frames", "1,2,3,4,5,6,7"])
        assertFails(result)
        XCTAssertTrue(result.stderr.contains("2"), result.stderr)
        XCTAssertEqual(try PetStore(root: root).loadManifest().actions["walk"]?.excludedFrames, [])
        XCTAssertEqual(try cli(["exclude", "--action", "walk", "--frames", "1,2,3,4,5,6"]).status, 0)
    }

    func testExcludeRejectsInvalidSelections() throws {
        assertFails(try cli(["exclude", "--action", "walk", "--frames", "2"]))  // not imported yet
        _ = try importWalk()
        assertFails(try cli(["exclude", "--action", "walk", "--frames", "9"]))
        assertFails(try cli(["exclude", "--action", "walk", "--frames", "1,2,3,4,5,6,7,8"]))
        assertFails(try cli(["exclude", "--action", "walk"]))
        XCTAssertEqual(try PetStore(root: root).loadManifest().actions["walk"]?.excludedFrames, [])
    }

    // MARK: - prompt, status, remove

    func testPromptPrintsFullAndFollowUp() throws {
        let full = try cli(["prompt", "walk"])
        XCTAssertEqual(full.status, 0, full.stderr)
        XCTAssertEqual(full.stdout, Prompts.full(for: .walk) + "\n")

        let followUp = try cli(["prompt", "sleep", "--follow-up"])
        XCTAssertEqual(followUp.status, 0, followUp.stderr)
        XCTAssertEqual(followUp.stdout, Prompts.followUp(for: .sleep) + "\n")

        assertFails(try cli(["prompt", "dance"]))
    }

    func testStatusOnEmptyStore() throws {
        let result = try cli(["status"])
        XCTAssertEqual(result.status, 0, result.stderr)
        XCTAssertEqual((try json(result.stdout)["actions"] as? [String: Any])?.count, 0)
    }

    func testStatusOnCorruptStoreFails() throws {
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        try Data("not json".utf8).write(to: root.appendingPathComponent("pet.json"))
        assertFails(try cli(["status"]))
    }

    func testRemoveDeletesAction() throws {
        _ = try importWalk()
        let result = try cli(["remove", "--action", "walk"])
        XCTAssertEqual(result.status, 0, result.stderr)
        XCTAssertNil(try PetStore(root: root).loadManifest().actions["walk"])
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.appendingPathComponent("walk").path))
    }

    func testUnknownCommandFails() throws {
        assertFails(try cli(["dance"]))
        assertFails(try cli([], withRoot: false))
    }
}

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

    /// `assertFails`, and the one-line error must contain `message`, so a failure for another reason cannot pass.
    private func assertFails(_ result: Result, containing message: String,
                             file: StaticString = #filePath, line: UInt = #line) {
        assertFails(result, file: file, line: line)
        XCTAssertTrue(result.stderr.contains(message), "expected '\(message)' in: \(result.stderr)",
                      file: file, line: line)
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

    func testImportRejectsMultiRowSheet() throws {
        let grid = try gridFixturePath()
        let result = try cli(["import", grid, "--action", "walk"])
        assertFails(result)
        XCTAssertEqual(result.stderr,
                       "screenpet-cli: '\(grid)' has 8 rows; use import-sheet for a sheet with all actions\n")
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.path), "nothing may be stored")

        _ = try importWalk()  // a single-row sheet still imports
        XCTAssertEqual(try PetStore(root: root).loadFrames(.walk).count, 8)
    }

    // MARK: - import-sheet

    private func gridFixturePath() throws -> String {
        try XCTUnwrap(
            Bundle.module.url(forResource: "sample-grid8", withExtension: "png", subdirectory: "Fixtures")
        ).path
    }

    /// The JSON lines of a command's stdout, keyed by their `action`.
    private func linesByAction(_ result: Result) throws -> [String: [String: Any]] {
        let lines = try result.stdout.components(separatedBy: "\n").filter { !$0.isEmpty }.map(json)
        var byAction: [String: [String: Any]] = [:]
        for line in lines {
            byAction[try XCTUnwrap(line["action"] as? String)] = line
        }
        XCTAssertEqual(byAction.count, lines.count, "one line per action: \(result.stdout)")
        return byAction
    }

    private func importGrid(_ extra: [String] = []) throws -> Result {
        let result = try cli(["import-sheet", try gridFixturePath()] + extra)
        XCTAssertEqual(result.status, 0, result.stderr)
        return result
    }

    func testImportSheetStoresEightActions() throws {
        let result = try importGrid()
        let lines = try result.stdout.components(separatedBy: "\n").filter { !$0.isEmpty }.map(json)
        XCTAssertEqual(lines.compactMap { $0["action"] as? String }, PetAction.gridOrder.map(\.rawValue))
        for line in lines {
            XCTAssertEqual(line["saved"] as? Bool, true, "\(line)")
            XCTAssertEqual(line["frames"] as? Int, 6, "\(line)")
            XCTAssertEqual(line["detected"] as? Int, 6, "\(line)")
            XCTAssertEqual(line["usedEqualSplit"] as? Bool, false, "\(line)")
        }

        let status = try cli(["status"])
        XCTAssertEqual(status.status, 0, status.stderr)
        let actions = try XCTUnwrap(try json(status.stdout)["actions"] as? [String: Any])
        XCTAssertEqual(Set(actions.keys), Set(PetAction.gridOrder.map(\.rawValue)))

        let manifest = try PetStore(root: root).loadManifest()
        for action in PetAction.gridOrder {
            let entry = try XCTUnwrap(manifest.actions[action.rawValue], action.rawValue)
            XCTAssertEqual(entry.scale, 1.0, action.rawValue)
            XCTAssertEqual(entry.frameCountHint, 6, action.rawValue)
            XCTAssertEqual(entry.frameCount, 6, action.rawValue)
        }
    }

    func testImportSheetExcludePerAction() throws {
        let result = try importGrid(["--exclude", "walk:5,6", "--exclude", "fall:2"])
        let lines = try linesByAction(result)
        XCTAssertEqual(lines["walk"]?["frames"] as? Int, 4)
        XCTAssertEqual(lines["fall"]?["frames"] as? Int, 5)
        XCTAssertEqual(lines["run"]?["frames"] as? Int, 6)

        let manifest = try PetStore(root: root).loadManifest()
        XCTAssertEqual(manifest.actions["walk"]?.excludedFrames, [4, 5])
        XCTAssertEqual(manifest.actions["fall"]?.excludedFrames, [1])
        XCTAssertEqual(manifest.actions["run"]?.excludedFrames, [])
    }

    func testImportSheetSkipsActionBelowTwoFrames() throws {
        let result = try importGrid(["--exclude", "sleep:1,2,3,4,5"])
        let lines = try linesByAction(result)
        XCTAssertEqual(lines.count, 8)
        XCTAssertEqual(lines["sleep"]?["saved"] as? Bool, false)
        XCTAssertFalse((lines["sleep"]?["reason"] as? String ?? "").isEmpty)
        for action in PetAction.gridOrder where action != .sleep {
            XCTAssertEqual(lines[action.rawValue]?["saved"] as? Bool, true, action.rawValue)
        }
        let manifest = try PetStore(root: root).loadManifest()
        XCTAssertNil(manifest.actions["sleep"])
        XCTAssertEqual(manifest.actions.count, 7)
    }

    private func jsonLines(_ result: Result) throws -> [[String: Any]] {
        try result.stdout.components(separatedBy: "\n").filter { !$0.isEmpty }.map(json)
    }

    /// An action stored before and not saved by the sheet stays, is reported after the row lines, and is
    /// re-sized against the sheet's new walk.
    func testImportSheetReportsKeptActionsAfterTheRows() throws {
        let single = try cli(["import", try fixturePath(), "--action", "sleep"])
        XCTAssertEqual(single.status, 0, single.stderr)

        let result = try importGrid(["--exclude", "sleep:1,2,3,4,5"])
        let lines = try jsonLines(result)
        XCTAssertEqual(lines.count, 9, result.stdout)
        XCTAssertEqual(lines.prefix(8).compactMap { $0["action"] as? String }, PetAction.gridOrder.map(\.rawValue))
        XCTAssertEqual(lines[5]["saved"] as? Bool, false)
        XCTAssertEqual(result.stdout.components(separatedBy: "\n").filter { !$0.isEmpty }.last,
                       "{\"action\":\"sleep\",\"kept\":true}")

        let store = PetStore(root: root)
        let entry = try XCTUnwrap(try store.loadManifest().actions["sleep"])
        XCTAssertEqual(entry.frameCount, 8, "the single-action sleep is still the one stored")
        let expected = ScaleEstimator.suggestedScale(for: .sleep, frames: try store.loadFrames(.sleep),
                                                     walkFrames: try store.loadFrames(.walk))
        XCTAssertEqual(entry.scale, expected, accuracy: 1e-9)
    }

    /// With the walk row skipped and a walk already stored, the saved rows are sized against that walk.
    func testImportSheetWithoutWalkSizesRowsAgainstTheStoredWalk() throws {
        _ = try importWalk()
        let result = try importGrid(["--exclude", "walk:1,2,3,4,5"])
        let lines = try jsonLines(result)
        XCTAssertEqual(lines.first?["saved"] as? Bool, false)
        XCTAssertEqual(lines.last?["action"] as? String, "walk")
        XCTAssertEqual(lines.last?["kept"] as? Bool, true)

        let store = PetStore(root: root)
        let manifest = try store.loadManifest()
        XCTAssertEqual(manifest.actions["walk"]?.frameCount, 8)
        let expected = ScaleEstimator.suggestedScale(for: .run, frames: try store.loadFrames(.run),
                                                     walkFrames: try store.loadFrames(.walk))
        XCTAssertEqual(try XCTUnwrap(manifest.actions["run"]).scale, expected, accuracy: 1e-9)
        XCTAssertNotEqual(expected, 1.0)
    }

    func testImportSheetWritesPreviews() throws {
        let previews = tempDir.appendingPathComponent("previews/nested", isDirectory: true)
        _ = try importGrid(["--preview-dir", previews.path, "--exclude", "walk:1"])
        let names = try FileManager.default.contentsOfDirectory(atPath: previews.path).sorted()
        XCTAssertEqual(names, PetAction.gridOrder.map { "\($0.rawValue).png" }.sorted())

        let walkPreview = try RGBAImage(contentsOf: previews.appendingPathComponent("walk.png"))
        let frames = try PetStore(root: root).loadAllFrames(.walk)
        XCTAssertEqual(walkPreview, ContactSheet.render(frames, excluded: [0]))
    }

    func testImportSheetRowMismatchExitsOne() throws {
        let result = try cli(["import-sheet", try fixturePath()])
        assertFails(result)
        XCTAssertTrue(result.stderr.contains("found 1 rows, expected 8"), result.stderr)
        XCTAssertTrue(result.stderr.contains("--rows"), result.stderr)
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.path))
    }

    func testImportSheetRowsOverride() throws {
        let magenta: (UInt8, UInt8, UInt8, UInt8) = (255, 0, 255, 255)
        var sheet = RGBAImage(width: 215, height: 75, fill: magenta)
        // Row 1 holds six 25 px frames; row 2 four 40 px frames spread over the full width,
        // so it is split into six equal cells (each cell catches part of a frame).
        for (row, layout) in [(count: 6, width: 25, step: 35), (count: 4, width: 40, step: 55)].enumerated() {
            let y0 = 5 + row * 35
            for frame in 0..<layout.count {
                let x0 = 5 + frame * layout.step
                for y in y0..<(y0 + 30) {
                    for x in x0..<(x0 + layout.width) {
                        sheet.setPixel(x, y, (230, 190, 150, 255))
                    }
                }
            }
        }
        let path = tempDir.appendingPathComponent("two-rows.png")
        try sheet.writePNG(to: path)
        assertFails(try cli(["import-sheet", path.path, "--rows", "walk,idle", "--exclude", "sit:1"]),
                    containing: "--exclude: 'sit' is not a row of this sheet (rows: walk, idle)")
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.path), "an action not in the sheet saves nothing")
        let noneSaved = try cli(["import-sheet", path.path, "--rows", "walk,idle",
                                 "--exclude", "walk:1,2,3,4,5", "--exclude", "idle:2,3,4,5,6"])
        assertFails(noneSaved, containing: "no action was saved")
        XCTAssertEqual(try linesByAction(noneSaved).values.compactMap { $0["saved"] as? Bool }, [false, false])
        XCTAssertNil(try PetStore(root: root).loadManifest().actions["walk"])

        let result = try cli(["import-sheet", path.path, "--rows", "walk,idle"])
        XCTAssertEqual(result.status, 0, result.stderr)
        let lines = try result.stdout.components(separatedBy: "\n").filter { !$0.isEmpty }.map(json)
        XCTAssertEqual(lines.compactMap { $0["action"] as? String }, ["walk", "idle"])
        XCTAssertEqual(lines.compactMap { $0["saved"] as? Bool }, [true, true])
        XCTAssertEqual(lines.compactMap { $0["usedEqualSplit"] as? Bool }, [false, true])
        XCTAssertEqual(lines.compactMap { $0["detected"] as? Int }, [6, 4])
        XCTAssertEqual(lines.compactMap { $0["frames"] as? Int }, [6, 6])
        let manifest = try PetStore(root: root).loadManifest()
        XCTAssertEqual(Set(manifest.actions.keys), ["walk", "idle"])
        XCTAssertEqual(try PetStore(root: root).loadSource(.walk).height, 30 + 2 * 2)

        assertFails(try cli(["import-sheet", path.path]),
                    containing: "found 2 rows, expected 8; pass --rows to name them")
        assertFails(try cli(["import-sheet", path.path, "--rows", "walk,walk"]),
                    containing: "--rows must not name an action twice, got 'walk,walk'")
        assertFails(try cli(["import-sheet", path.path, "--rows", "walk,dance"]),
                    containing: "unknown action 'dance'")
        assertFails(try cli(["import-sheet", path.path, "--rows", "walk,idle,sit"]),
                    containing: "found 2 rows, expected 3; pass --rows to name them")
        assertFails(try cli(["import-sheet", path.path, "--rows", "walk,idle", "--preview-dir", ""]),
                    containing: "--preview-dir must not be empty")
    }

    func testImportSheetBadExcludeExitsOneBeforeSaving() throws {
        let fixture = try gridFixturePath()
        assertFails(try cli(["import-sheet", fixture, "--exclude", "nope:1"]),
                    containing: "unknown action 'nope'")
        assertFails(try cli(["import-sheet", fixture, "--exclude", "walk:9"]),
                    containing: "--exclude walk: '9' is not a frame number between 1 and 6")
        assertFails(try cli(["import-sheet", fixture, "--exclude", "walk:1", "--exclude", "walk:2"]),
                    containing: "--exclude given more than once for 'walk'")
        assertFails(try cli(["import-sheet", fixture, "--exclude", "walk"]),
                    containing: "--exclude must look like <action>:<n,n,...>, got 'walk'")
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.path))
    }

    func testPromptSheetPrintsGridPrompt() throws {
        let result = try cli(["prompt", "--sheet"])
        XCTAssertEqual(result.status, 0, result.stderr)
        XCTAssertEqual(result.stdout, Prompts.grid + "\n")
        assertFails(try cli(["prompt", "walk", "--sheet"]))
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

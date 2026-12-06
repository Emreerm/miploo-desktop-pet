import Foundation
import XCTest
@testable import ScreenPetCore

final class PetStoreTests: XCTestCase {
    private var root: URL!
    private var store: PetStore!

    override func setUpWithError() throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("PetStoreTests-\(UUID().uuidString)", isDirectory: true)
        store = PetStore(root: root)
    }

    override func tearDownWithError() throws {
        if let root, FileManager.default.fileExists(atPath: root.path) {
            try FileManager.default.removeItem(at: root)
        }
    }

    /// A 4x4 image whose top-left pixel encodes `marker`, so frames can be told apart after a round trip.
    private func frame(_ marker: UInt8) -> RGBAImage {
        var img = RGBAImage(width: 4, height: 4, fill: (0, 0, 0, 0))
        img.setPixel(0, 0, (marker, 10, 20, 255))
        return img
    }

    private func frames(_ count: Int) -> [RGBAImage] {
        (0..<count).map { frame(UInt8(100 + $0)) }
    }

    private func actionFolder(_ action: PetAction) -> URL {
        root.appendingPathComponent(action.rawValue, isDirectory: true)
    }

    func testSetScaleRewritesOnlyTheScale() throws {
        try store.saveAction(.sleep, source: frame(1), frames: frames(4), excluded: [2], scale: 1.0, frameCountHint: 6)
        try store.setScale(0.7, for: .sleep)
        let entry = try XCTUnwrap(try store.loadManifest().actions["sleep"])
        XCTAssertEqual(entry.scale, 0.7)
        XCTAssertEqual(entry.excludedFrames, [2])
        XCTAssertEqual(entry.frameCountHint, 6)
        XCTAssertEqual(try store.loadAllFrames(.sleep), frames(4))
    }

    func testSetExcludedFramesRewritesOnlyTheExclusions() throws {
        try store.saveAction(.sleep, source: frame(1), frames: frames(4), excluded: [2], scale: 0.8, frameCountHint: 6)
        let framesBefore = try Data(contentsOf: actionFolder(.sleep).appendingPathComponent("frame-00.png"))
        try store.setExcludedFrames([0, 3], for: .sleep)
        let entry = try XCTUnwrap(try store.loadManifest().actions["sleep"])
        XCTAssertEqual(entry.excludedFrames, [0, 3])
        XCTAssertEqual(entry.frameCount, 4)
        XCTAssertEqual(entry.scale, 0.8)
        XCTAssertEqual(entry.frameCountHint, 6)
        XCTAssertEqual(try Data(contentsOf: actionFolder(.sleep).appendingPathComponent("frame-00.png")), framesBefore)

        XCTAssertThrowsError(try store.setExcludedFrames([0, 1, 2], for: .sleep)) { error in
            XCTAssertEqual(error as? PetStoreError, .tooFewFrames)
        }
        XCTAssertEqual(try store.loadManifest().actions["sleep"]?.excludedFrames, [0, 3])
        XCTAssertNoThrow(try store.setExcludedFrames([1], for: .run), "an action never saved is left alone")
        XCTAssertNil(try store.loadManifest().actions["run"])
    }

    func testSetScaleKeepsWalkAtOneAndIgnoresMissingActions() throws {
        try store.saveAction(.walk, source: frame(1), frames: frames(4), excluded: [], scale: 1.0, frameCountHint: nil)
        try store.setScale(0.7, for: .walk)
        try store.setScale(0.7, for: .run)
        let manifest = try store.loadManifest()
        XCTAssertEqual(manifest.actions["walk"]?.scale, 1.0)
        XCTAssertNil(manifest.actions["run"])
    }

    func testFirstFrameIsTheFirstOneKept() throws {
        XCTAssertNil(try store.loadFirstFrame(.walk))
        try store.saveAction(.walk, source: frame(1), frames: frames(4), excluded: [0, 1], scale: 1.0, frameCountHint: nil)
        XCTAssertEqual(try store.loadFirstFrame(.walk)?.pixel(0, 0).r, 102)
    }

    func testEncodedSaveMatchesADirectSave() throws {
        let encoded = try PetStore.encode(source: frame(1), frames: frames(3))
        XCTAssertEqual(encoded.frameCount, 3)
        try store.saveAction(.sit, encoded: encoded, excluded: [1], scale: 0.7, frameCountHint: 4)
        XCTAssertEqual(try store.loadAllFrames(.sit), frames(3))
        XCTAssertEqual(try store.loadSource(.sit), frame(1))
        let entry = try XCTUnwrap(try store.loadManifest().actions["sit"])
        XCTAssertEqual(entry.excludedFrames, [1])
        XCTAssertEqual(entry.frameCountHint, 4)
        XCTAssertEqual(entry.scale, 0.7, accuracy: 0.0001)
        XCTAssertThrowsError(try store.saveAction(.run, encoded: encoded, excluded: [0, 1], scale: 1,
                                                  frameCountHint: nil))
    }

    func testLoadManifestIsEmptyWhenNothingSaved() throws {
        let manifest = try store.loadManifest()
        XCTAssertTrue(manifest.actions.isEmpty)
    }

    func testSaveThenLoadRoundTrip() throws {
        let source = RGBAImage(width: 12, height: 4, fill: (255, 0, 255, 255))
        let saved = frames(3)
        try store.saveAction(.walk, source: source, frames: saved, excluded: [1], scale: 1.0, frameCountHint: nil)

        XCTAssertEqual(try store.loadFrames(.walk), [saved[0], saved[2]])
        XCTAssertEqual(try store.loadAllFrames(.walk), saved)
        XCTAssertEqual(try store.loadSource(.walk), source)

        let entry = try XCTUnwrap(try store.loadManifest().actions["walk"])
        XCTAssertEqual(entry.frameCount, 3)
        XCTAssertEqual(entry.excludedFrames, [1])
    }

    func testManifestRecordsScaleFpsAndHint() throws {
        try store.saveAction(.run, source: frame(1), frames: frames(2), excluded: [], scale: 1.2, frameCountHint: 8)

        let entry = try XCTUnwrap(try store.loadManifest().actions["run"])
        XCTAssertEqual(entry.fps, PetAction.run.defaultFPS)
        XCTAssertEqual(entry.scale, 1.2)
        XCTAssertEqual(entry.frameCountHint, 8)
    }

    func testSavingAgainReplacesOldFrames() throws {
        try store.saveAction(.idle, source: frame(1), frames: frames(5), excluded: [4], scale: 1.0, frameCountHint: nil)
        try store.saveAction(.idle, source: frame(2), frames: frames(3), excluded: [], scale: 1.0, frameCountHint: nil)

        let folder = actionFolder(.idle)
        let fm = FileManager.default
        XCTAssertTrue(fm.fileExists(atPath: folder.appendingPathComponent("frame-02.png").path))
        XCTAssertFalse(fm.fileExists(atPath: folder.appendingPathComponent("frame-03.png").path))
        XCTAssertFalse(fm.fileExists(atPath: folder.appendingPathComponent("frame-04.png").path))
        XCTAssertEqual(try store.loadAllFrames(.idle).count, 3)
        XCTAssertEqual(try store.loadManifest().actions["idle"]?.excludedFrames, [])
        XCTAssertEqual(try fm.contentsOfDirectory(atPath: root.path).sorted(), ["idle", "pet.json"])
    }

    func testCorruptManifestThrows() throws {
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        try Data("not json".utf8).write(to: root.appendingPathComponent("pet.json"))

        XCTAssertThrowsError(try store.loadManifest()) { error in
            XCTAssertEqual(error as? PetStoreError, .corruptManifest)
        }
    }

    func testMissingFrameFileThrows() throws {
        try store.saveAction(.sit, source: frame(1), frames: frames(3), excluded: [], scale: 1.0, frameCountHint: nil)
        try FileManager.default.removeItem(at: actionFolder(.sit).appendingPathComponent("frame-01.png"))

        XCTAssertThrowsError(try store.loadFrames(.sit)) { error in
            guard case .missingFrame = error as? PetStoreError else {
                return XCTFail("expected .missingFrame, got \(error)")
            }
        }
    }

    func testRemoveActionDeletesFolderAndManifestEntry() throws {
        try store.saveAction(.sleep, source: frame(1), frames: frames(2), excluded: [], scale: 0.5, frameCountHint: nil)
        try store.saveAction(.walk, source: frame(2), frames: frames(2), excluded: [], scale: 1.0, frameCountHint: nil)

        try store.removeAction(.sleep)

        XCTAssertFalse(FileManager.default.fileExists(atPath: actionFolder(.sleep).path))
        let manifest = try store.loadManifest()
        XCTAssertNil(manifest.actions["sleep"])
        XCTAssertNotNil(manifest.actions["walk"])
    }
    func testSaveActionRepairsCorruptManifest() throws {
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        try Data("not json".utf8).write(to: root.appendingPathComponent("pet.json"))

        try store.saveAction(.walk, source: frame(1), frames: frames(2), excluded: [], scale: 1.0, frameCountHint: nil)

        let manifest = try store.loadManifest()
        XCTAssertEqual(Array(manifest.actions.keys), ["walk"])
        XCTAssertEqual(manifest.actions["walk"]?.frameCount, 2)
    }

    func testRemoveActionWithCorruptManifestDeletesNothing() throws {
        try store.saveAction(.sleep, source: frame(1), frames: frames(2), excluded: [], scale: 0.5, frameCountHint: nil)
        try Data("not json".utf8).write(to: root.appendingPathComponent("pet.json"))

        XCTAssertThrowsError(try store.removeAction(.sleep)) { error in
            XCTAssertEqual(error as? PetStoreError, .corruptManifest)
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: actionFolder(.sleep).path))
    }

    func testMinimumKeptFramesIsTwo() {
        XCTAssertEqual(PetStore.minimumKeptFrames, 2)
        XCTAssertTrue(PetStore.keepsEnoughFrames(frameCount: 3, excluded: [1]))
        XCTAssertFalse(PetStore.keepsEnoughFrames(frameCount: 2, excluded: [0]))
        XCTAssertFalse(PetStore.keepsEnoughFrames(frameCount: 1, excluded: []))
        XCTAssertTrue(PetStore.keepsEnoughFrames(frameCount: 2, excluded: [5]), "out-of-range indices hide nothing")
    }

    func testSaveRejectsFewerThanMinimumKeptFrames() throws {
        XCTAssertThrowsError(
            try store.saveAction(.walk, source: frame(1), frames: frames(2), excluded: [1], scale: 1.0, frameCountHint: nil)
        ) { error in
            XCTAssertEqual(error as? PetStoreError, .tooFewFrames)
        }
        XCTAssertThrowsError(
            try store.saveAction(.sit, source: frame(1), frames: frames(1), excluded: [], scale: 1.0, frameCountHint: nil)
        ) { error in
            XCTAssertEqual(error as? PetStoreError, .tooFewFrames)
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.path), "nothing may be written")
    }

    func testSaveWalkPinsScaleToOne() throws {
        try store.saveAction(.walk, source: frame(1), frames: frames(2), excluded: [], scale: 2.0, frameCountHint: nil)
        XCTAssertEqual(try store.loadManifest().actions["walk"]?.scale, 1.0)

        try store.saveAction(.sit, source: frame(1), frames: frames(2), excluded: [], scale: 2.0, frameCountHint: nil)
        XCTAssertEqual(try store.loadManifest().actions["sit"]?.scale, 2.0)
    }
}

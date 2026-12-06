import Foundation
import XCTest
@testable import ScreenPetCore

final class PetFingerprintTests: XCTestCase {
    private var root: URL!
    private var store: PetStore!

    override func setUpWithError() throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("PetFingerprintTests-\(UUID().uuidString)", isDirectory: true)
        store = PetStore(root: root)
    }

    override func tearDownWithError() throws {
        if let root, FileManager.default.fileExists(atPath: root.path) {
            try FileManager.default.removeItem(at: root)
        }
    }

    private func frames(_ count: Int, marker: UInt8 = 100) -> [RGBAImage] {
        (0..<count).map { index in
            var image = RGBAImage(width: 4, height: 4, fill: (0, 0, 0, 0))
            image.setPixel(0, 0, (marker &+ UInt8(index), 10, 20, 255))
            return image
        }
    }

    private func saveWalk(marker: UInt8 = 100, excluded: Set<Int> = []) throws {
        try store.saveAction(.walk, source: frames(1, marker: marker)[0], frames: frames(4, marker: marker),
                             excluded: excluded, scale: 1.0, frameCountHint: nil)
    }

    // MARK: - Rule

    func testNoPreviousAttemptAlwaysNeedsAReload() {
        XCTAssertTrue(store.fingerprint().changed(since: nil))
    }

    func testUntouchedFolderIsUnchanged() throws {
        try saveWalk()
        let before = store.fingerprint()
        _ = try store.loadManifest()
        _ = try store.loadFrames(.walk)
        XCTAssertFalse(store.fingerprint().changed(since: before))
    }

    func testMissingManifestIsStableAndDiffersFromASavedOne() throws {
        let empty = store.fingerprint()
        XCTAssertFalse(store.fingerprint().changed(since: empty))
        try saveWalk()
        XCTAssertTrue(store.fingerprint().changed(since: empty))
    }

    // MARK: - Every write path changes it

    func testSavingAnotherActionChangesIt() throws {
        try saveWalk()
        let before = store.fingerprint()
        try store.saveAction(.sleep, source: frames(1)[0], frames: frames(3), excluded: [], scale: 0.8,
                             frameCountHint: nil)
        XCTAssertTrue(store.fingerprint().changed(since: before))
    }

    func testResavingWithAnIdenticalManifestStillChangesIt() throws {
        // Same frame count, exclusions and scale: the manifest bytes match, but the frames are new.
        try saveWalk(marker: 100)
        let before = store.fingerprint()
        try saveWalk(marker: 50)
        XCTAssertTrue(store.fingerprint().changed(since: before))
    }

    func testChangingExclusionsChangesIt() throws {
        try saveWalk()
        let before = store.fingerprint()
        try saveWalk(excluded: [1])
        XCTAssertTrue(store.fingerprint().changed(since: before))
    }

    func testSettingAScaleChangesIt() throws {
        try saveWalk()
        try store.saveAction(.sleep, source: frames(1)[0], frames: frames(3), excluded: [], scale: 0.8,
                             frameCountHint: nil)
        let before = store.fingerprint()
        try store.setScale(0.6, for: .sleep)
        XCTAssertTrue(store.fingerprint().changed(since: before))
    }

    func testRemovingAnActionChangesIt() throws {
        try saveWalk()
        try store.saveAction(.sleep, source: frames(1)[0], frames: frames(3), excluded: [], scale: 0.8,
                             frameCountHint: nil)
        let before = store.fingerprint()
        try store.removeAction(.sleep)
        XCTAssertTrue(store.fingerprint().changed(since: before))
    }

    func testRepairingACorruptManifestChangesIt() throws {
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        try Data("{ not json".utf8).write(to: root.appendingPathComponent("pet.json"))
        let broken = store.fingerprint()
        XCTAssertFalse(store.fingerprint().changed(since: broken))
        try saveWalk()
        XCTAssertTrue(store.fingerprint().changed(since: broken))
    }
}

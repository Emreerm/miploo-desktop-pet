import Foundation
import XCTest
@testable import ScreenPetCore

final class GridImporterTests: XCTestCase {
    private var root: URL!
    private var store: PetStore!

    override func setUpWithError() throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("GridImporterTests-\(UUID().uuidString)", isDirectory: true)
        store = PetStore(root: root)
    }

    override func tearDownWithError() throws {
        if let root, FileManager.default.fileExists(atPath: root.path) {
            try FileManager.default.removeItem(at: root)
        }
    }

    /// A 4x4 image whose top-left pixel encodes `marker`, so frames can be told apart after a round trip.
    private func image(_ marker: UInt8) -> RGBAImage {
        var img = RGBAImage(width: 4, height: 4, fill: (0, 0, 0, 0))
        img.setPixel(0, 0, (marker, 10, 20, 255))
        return img
    }

    private func row(_ action: PetAction, frames count: Int, marker: UInt8) -> GridRow {
        let frames = (0..<count).map { image(marker &+ UInt8($0)) }
        let sheet = ProcessedSheet(frames: frames, detectedCount: count, usedEqualSplit: false)
        return GridRow(action: action, source: image(marker &+ 200), result: .success(sheet))
    }

    private func failedRow(_ action: PetAction, _ error: SpriteSheetError) -> GridRow {
        GridRow(action: action, source: image(1), result: .failure(error))
    }

    // MARK: - skipReason

    func testSkipReasonIsNilWhenTwoFramesStay() {
        XCTAssertNil(GridImporter.skipReason(for: row(.walk, frames: 6, marker: 10), excluded: [0, 1, 2, 3]))
    }

    func testSkipReasonForTooFewKeptFrames() {
        XCTAssertEqual(GridImporter.skipReason(for: row(.walk, frames: 6, marker: 10), excluded: [0, 1, 2, 3, 4]),
                       .tooFewFrames)
    }

    func testSkipReasonForFailedRow() {
        XCTAssertEqual(GridImporter.skipReason(for: failedRow(.fall, .noBackground), excluded: []),
                       .unreadableRow(.noBackground))
        XCTAssertEqual(GridImporter.skipReason(for: failedRow(.fall, .noFrames), excluded: []),
                       .unreadableRow(.noFrames))
    }

    // MARK: - save

    func testPreparedRowsSaveTheSameAndSkipRowsThatCannotBeSaved() throws {
        let walk = row(.walk, frames: 6, marker: 10)
        let run = row(.run, frames: 6, marker: 50)
        let fall = failedRow(.fall, .noFrames)
        let excluded: [PetAction: Set<Int>] = [.run: [1, 4]]
        let prepared = GridImporter.prepare([walk, run, fall], excluded: excluded, store: store)
        XCTAssertEqual(Set(prepared.encoded.keys), [.walk, .run])

        let outcome = GridImporter.save([walk, run, fall], excluded: excluded, to: store, prepared: prepared)
        XCTAssertEqual(outcome.saved, [.walk, .run])
        XCTAssertEqual(try store.loadAllFrames(.run), try XCTUnwrap(try? run.result.get()).frames)
        XCTAssertEqual(try store.loadManifest().actions["run"]?.excludedFrames, [1, 4])
    }

    func testSaveStoresEachRowLikeTheCLI() throws {
        let walk = row(.walk, frames: 6, marker: 10)
        let run = row(.run, frames: 6, marker: 50)
        let outcome = GridImporter.save([walk, run], excluded: [.run: [1, 4]], to: store)

        XCTAssertEqual(outcome.saved, [.walk, .run])
        XCTAssertEqual(outcome.skipped, [])
        XCTAssertEqual(outcome.kept, [])
        let manifest = try store.loadManifest()
        for (gridRow, excluded) in [(walk, [Int]()), (run, [1, 4])] {
            let action = gridRow.action
            let entry = try XCTUnwrap(manifest.actions[action.rawValue], "\(action)")
            XCTAssertEqual(entry.scale, 1.0, "\(action)")
            XCTAssertEqual(entry.frameCountHint, PetAction.gridFrameCount, "\(action)")
            XCTAssertEqual(entry.excludedFrames, excluded, "\(action)")
            XCTAssertEqual(entry.fps, action.defaultFPS, "\(action)")
            XCTAssertEqual(try store.loadAllFrames(action), try gridRow.result.get().frames, "\(action)")
            XCTAssertEqual(try store.loadSource(action), gridRow.source, "\(action)")
        }
    }

    func testSaveSkipsFailedAndTooFewRowsAndKeepsTheOthers() throws {
        let rows = [
            row(.walk, frames: 6, marker: 10),
            row(.run, frames: 6, marker: 50),
            failedRow(.fall, .noFrames),
            row(.petted, frames: 6, marker: 90),
        ]
        let outcome = GridImporter.save(rows, excluded: [.run: [0, 1, 2, 3, 4]], to: store)

        XCTAssertEqual(outcome.saved, [.walk, .petted])
        XCTAssertEqual(outcome.skipped, [
            GridSkip(action: .run, reason: .tooFewFrames),
            GridSkip(action: .fall, reason: .unreadableRow(.noFrames)),
        ])
        XCTAssertEqual(Set(try store.loadManifest().actions.keys), ["walk", "petted"])
    }

    func testSaveDoesNotTouchAnActionItSkips() throws {
        let stored = row(.run, frames: 4, marker: 120)
        try store.saveAction(.run, source: stored.source, frames: try stored.result.get().frames,
                             excluded: [], scale: 1.3, frameCountHint: nil)

        let outcome = GridImporter.save([row(.run, frames: 6, marker: 50)], excluded: [.run: [0, 1, 2, 3, 4, 5]],
                                        to: store)

        XCTAssertEqual(outcome.saved, [])
        XCTAssertEqual(outcome.kept, [.run])
        let entry = try XCTUnwrap(try store.loadManifest().actions["run"])
        XCTAssertEqual(entry.frameCount, 4)
        XCTAssertEqual(entry.scale, 1.3)
    }

    func testWriteFailureIsReportedPerAction() throws {
        // A plain file where the store's folder should be: every write fails.
        try Data().write(to: root)
        let outcome = GridImporter.save([row(.walk, frames: 6, marker: 10)], excluded: [:], to: store)

        XCTAssertEqual(outcome.saved, [])
        XCTAssertEqual(outcome.skipped, [GridSkip(action: .walk, reason: .saveFailed)])
    }

    func testWriteFailureIsPassedToTheCaller() throws {
        try Data().write(to: root)
        var failed: [PetAction] = []
        _ = GridImporter.save([row(.walk, frames: 6, marker: 10), row(.run, frames: 6, marker: 50)], excluded: [:],
                              to: store) { action, _ in failed.append(action) }
        XCTAssertEqual(failed, [.walk, .run])
    }

    func testExclusionsForOtherActionsAreIgnored() throws {
        let outcome = GridImporter.save([row(.walk, frames: 6, marker: 10)], excluded: [.run: [0, 1, 2, 3, 4, 5]],
                                        to: store)
        XCTAssertEqual(outcome.saved, [.walk])
        XCTAssertEqual(try store.loadManifest().actions["walk"]?.excludedFrames, [])
    }

    func testSaveRowThrowsForAFailedRowAndWritesNothing() {
        XCTAssertThrowsError(try GridImporter.saveRow(failedRow(.fall, .noFrames), excluded: [], to: store)) { error in
            XCTAssertEqual(error as? SpriteSheetError, .noFrames)
        }
        XCTAssertNil(try store.loadManifest().actions["fall"])
    }

    func testSaveRowThrowsWhenTooFewFramesStay() {
        XCTAssertThrowsError(try GridImporter.saveRow(row(.walk, frames: 6, marker: 10), excluded: [0, 1, 2, 3, 4],
                                                      to: store)) { error in
            XCTAssertEqual(error as? PetStoreError, .tooFewFrames)
        }
    }

    // MARK: - Actions left over from before

    /// A frame with an opaque `width` x `height` block, so the scale estimate has content to measure.
    private func block(width: Int, height: Int, marker: UInt8) -> RGBAImage {
        var img = RGBAImage(width: width + 4, height: height + 4, fill: (0, 0, 0, 0))
        for y in 2..<(2 + height) {
            for x in 2..<(2 + width) {
                img.setPixel(x, y, (marker, 10, 20, 255))
            }
        }
        return img
    }

    private func blockFrames(width: Int, height: Int, count: Int = 6) -> [RGBAImage] {
        (0..<count).map { block(width: width, height: height, marker: UInt8(10 + $0)) }
    }

    private func blockRow(_ action: PetAction, width: Int, height: Int) -> GridRow {
        let frames = blockFrames(width: width, height: height)
        let sheet = ProcessedSheet(frames: frames, detectedCount: frames.count, usedEqualSplit: false)
        return GridRow(action: action, source: image(200), result: .success(sheet))
    }

    private func storeAction(_ action: PetAction, width: Int, height: Int, scale: Double) throws {
        try store.saveAction(action, source: image(201), frames: blockFrames(width: width, height: height),
                             excluded: [], scale: scale, frameCountHint: nil)
    }

    func testLeftoverActionsAreKeptAndReportedInActionOrder() throws {
        try storeAction(.walk, width: 30, height: 20, scale: 1.0)
        try storeAction(.sleep, width: 30, height: 10, scale: 1.3)
        try storeAction(.run, width: 30, height: 20, scale: 0.9)
        try storeAction(.fall, width: 20, height: 20, scale: 1.0)

        let outcome = GridImporter.save([blockRow(.walk, width: 30, height: 20), blockRow(.run, width: 30, height: 20)],
                                        excluded: [:], to: store)

        XCTAssertEqual(outcome.saved, [.walk, .run])
        XCTAssertEqual(outcome.kept, [.sleep, .fall])
        let manifest = try store.loadManifest()
        XCTAssertEqual(Set(manifest.actions.keys), ["walk", "run", "sleep", "fall"])
        XCTAssertEqual(try store.loadAllFrames(.sleep), blockFrames(width: 30, height: 10))
    }

    func testSavingWalkRescalesKeptActionsAgainstTheNewWalk() throws {
        try storeAction(.walk, width: 30, height: 20, scale: 1.0)
        try storeAction(.sleep, width: 30, height: 10, scale: 1.1)
        try storeAction(.fall, width: 20, height: 20, scale: 1.0)
        let newWalk = blockRow(.walk, width: 60, height: 40)

        let outcome = GridImporter.save([newWalk, blockRow(.run, width: 30, height: 20)], excluded: [:], to: store)

        XCTAssertEqual(outcome.kept, [.sleep, .fall])
        let manifest = try store.loadManifest()
        let walkFrames = try newWalk.result.get().frames
        XCTAssertEqual(try XCTUnwrap(manifest.actions["sleep"]).scale,
                       ScaleEstimator.suggestedScale(for: .sleep, frames: blockFrames(width: 30, height: 10),
                                                     walkFrames: walkFrames), accuracy: 1e-9)
        XCTAssertEqual(try XCTUnwrap(manifest.actions["sleep"]).scale, 40.0 / 10.0 * 0.55, accuracy: 1e-9)
        XCTAssertEqual(try XCTUnwrap(manifest.actions["fall"]).scale, (60.0 * 40.0 / (20.0 * 20.0)).squareRoot(),
                       accuracy: 1e-9)
        // Rows saved with this walk keep the size they were drawn at.
        XCTAssertEqual(manifest.actions["run"]?.scale, 1.0)
        XCTAssertEqual(manifest.actions["walk"]?.scale, 1.0)
    }

    func testPreparedSaveRescalesKeptActionsTheSameWithoutDecodingUnderTheLock() throws {
        try storeAction(.walk, width: 30, height: 20, scale: 1.0)
        try storeAction(.sleep, width: 30, height: 10, scale: 1.1)
        let newWalk = blockRow(.walk, width: 60, height: 40)
        let prepared = GridImporter.prepare([newWalk], excluded: [:], store: store)
        // The stored frames are gone by the time the save runs: the scale must come from `prepare`.
        try FileManager.default.removeItem(at: root.appendingPathComponent("sleep/frame-00.png"))

        let outcome = GridImporter.save([newWalk], excluded: [:], to: store, prepared: prepared)

        XCTAssertEqual(outcome.kept, [.sleep])
        XCTAssertEqual(try store.loadManifest().actions["sleep"]?.scale ?? 0, 40.0 / 10.0 * 0.55, accuracy: 1e-9)
    }

    func testRescaleUsesTheNewWalksVisibleFrames() throws {
        try storeAction(.sleep, width: 30, height: 10, scale: 1.0)
        var frames = blockFrames(width: 60, height: 40)
        frames[0] = block(width: 60, height: 80, marker: 99)
        frames[1] = block(width: 60, height: 80, marker: 98)
        frames[2] = block(width: 60, height: 80, marker: 97)
        frames[3] = block(width: 60, height: 80, marker: 96)
        let sheet = ProcessedSheet(frames: frames, detectedCount: 6, usedEqualSplit: false)
        let walk = GridRow(action: .walk, source: image(200), result: .success(sheet))

        _ = GridImporter.save([walk], excluded: [.walk: [0, 1, 2, 3]], to: store)

        XCTAssertEqual(try store.loadManifest().actions["sleep"]?.scale ?? 0, 40.0 / 10.0 * 0.55, accuracy: 1e-9)
    }

    func testRowsSavedWithoutWalkAreScaledAgainstTheStoredWalk() throws {
        try storeAction(.walk, width: 30, height: 20, scale: 1.0)
        let failedWalk = failedRow(.walk, .noFrames)

        let outcome = GridImporter.save([failedWalk, blockRow(.run, width: 60, height: 40),
                                         blockRow(.fall, width: 60, height: 40)], excluded: [:], to: store)

        XCTAssertEqual(outcome.saved, [.run, .fall])
        XCTAssertEqual(outcome.kept, [.walk])
        let manifest = try store.loadManifest()
        XCTAssertEqual(try XCTUnwrap(manifest.actions["run"]).scale, 20.0 / 40.0 * 0.95, accuracy: 1e-9)
        XCTAssertEqual(try XCTUnwrap(manifest.actions["fall"]).scale, 0.5, accuracy: 1e-9)
        XCTAssertEqual(try store.loadAllFrames(.walk), blockFrames(width: 30, height: 20))
    }

    func testRowsSavedWithoutAnyWalkStayAtOne() throws {
        let outcome = GridImporter.save([blockRow(.run, width: 60, height: 40)], excluded: [:], to: store)
        XCTAssertEqual(outcome.saved, [.run])
        XCTAssertEqual(outcome.kept, [])
        XCTAssertEqual(try store.loadManifest().actions["run"]?.scale, 1.0)
    }

    /// The walk row is saved first even when `--rows` puts it later, so earlier rows do not get a scale
    /// measured against the walk that is about to be replaced.
    func testWalkLaterInTheRowsStillSetsTheSize() throws {
        try storeAction(.walk, width: 30, height: 20, scale: 1.0)
        let outcome = GridImporter.save([blockRow(.run, width: 60, height: 40), blockRow(.walk, width: 60, height: 40)],
                                        excluded: [:], to: store)
        XCTAssertEqual(outcome.saved, [.run, .walk])
        XCTAssertEqual(outcome.kept, [])
        XCTAssertEqual(try store.loadManifest().actions["run"]?.scale, 1.0)
    }

    // MARK: - Routing a dropped sheet

    private func fixture(_ name: String) throws -> RGBAImage {
        let url = try XCTUnwrap(Bundle.module.url(forResource: name, withExtension: "png", subdirectory: "Fixtures"))
        return try RGBAImage(contentsOf: url)
    }

    /// Magenta sheet with `rowCount` rows of six 25 px fur blobs, rows 30 px tall and 5 px apart.
    private func syntheticGrid(rowCount: Int) -> RGBAImage {
        var img = RGBAImage(width: 215, height: 5 + rowCount * 35, fill: (255, 0, 255, 255))
        for row in 0..<rowCount {
            for y in (5 + row * 35)..<(35 + row * 35) {
                for frame in 0..<6 {
                    for x in (5 + frame * 35)..<(30 + frame * 35) {
                        img.setPixel(x, y, (230, 190, 150, 255))
                    }
                }
            }
        }
        return img
    }

    func testSingleRowSheetTakesTheSingleActionFlow() throws {
        guard case .single(let sheet) = try ImportedSheet.process(fixture("sample-walk")) else {
            return XCTFail("expected a single-action sheet")
        }
        XCTAssertEqual(sheet.frames.count, 8)
    }

    func testEightRowSheetTakesTheGridFlow() throws {
        guard case .grid(let rows) = try ImportedSheet.process(fixture("sample-grid8")) else {
            return XCTFail("expected a grid sheet")
        }
        XCTAssertEqual(rows.map(\.action), PetAction.gridOrder)
    }

    func testOtherRowCountsAreAMismatch() {
        for count in [2, 7] {
            XCTAssertThrowsError(try ImportedSheet.process(syntheticGrid(rowCount: count)), "\(count)") { error in
                XCTAssertEqual(error as? SpriteSheetError, .rowCountMismatch(found: count, expected: 8))
            }
        }
    }

    func testPhotoIsRejectedAsNoBackground() {
        let photo = RGBAImage(width: 120, height: 80, fill: (90, 120, 80, 255))
        XCTAssertThrowsError(try ImportedSheet.process(photo)) { error in
            XCTAssertEqual(error as? SpriteSheetError, .noBackground)
        }
    }
}

import XCTest
@testable import ScreenPetCore

final class UnsavedChangesTests: XCTestCase {
    func testNothingLoadedNeedsNoConfirmation() {
        let changes = UnsavedChanges()
        XCTAssertNil(changes.loss)
        XCTAssertFalse(changes.needsConfirmation)
    }

    func testFreshImageNeedsConfirmation() {
        let changes = UnsavedChanges(hasFreshImage: true, marks: [.walk: []], savedMarks: [:])
        XCTAssertEqual(changes.loss, .image)
        XCTAssertTrue(changes.needsConfirmation)
    }

    func testStoredSheetWithTheSameMarksNeedsNoConfirmation() {
        let changes = UnsavedChanges(hasFreshImage: false, marks: [.walk: [1, 3]], savedMarks: [.walk: [3, 1]])
        XCTAssertFalse(changes.needsConfirmation)
    }

    func testChangedMarksNeedConfirmationEvenWithTheSameCount() {
        let changes = UnsavedChanges(hasFreshImage: false, marks: [.walk: [2]], savedMarks: [.walk: [1]])
        XCTAssertEqual(changes.loss, .frameMarks)
    }

    func testAddedOrClearedMarksNeedConfirmation() {
        XCTAssertTrue(UnsavedChanges(marks: [.sit: [0]], savedMarks: [:]).needsConfirmation)
        XCTAssertTrue(UnsavedChanges(marks: [.sit: []], savedMarks: [.sit: [0]]).needsConfirmation)
    }

    func testAnActionWithNoMarksEqualsAMissingOne() {
        XCTAssertFalse(UnsavedChanges(marks: [.walk: [], .run: []], savedMarks: [:]).needsConfirmation)
    }

    func testGridWithMarksNeedsConfirmation() {
        let changes = UnsavedChanges(hasFreshImage: true, marks: [.walk: [0], .sleep: [5]], savedMarks: [:])
        XCTAssertEqual(changes.loss, .image)
    }

    func testGridWithoutMarksButUnsavedNeedsConfirmation() {
        XCTAssertEqual(UnsavedChanges(hasFreshImage: true, marks: [:], savedMarks: [:]).loss, .image)
    }

    func testSavedGridIsCleanUntilItsMarksChange() {
        let saved: [PetAction: Set<Int>] = [.walk: [0]]
        XCTAssertFalse(UnsavedChanges(hasFreshImage: false, marks: saved, savedMarks: saved).needsConfirmation)
        XCTAssertEqual(UnsavedChanges(hasFreshImage: false, marks: [.walk: [0, 1]], savedMarks: saved).loss,
                       .frameMarks)
    }

    // MARK: - Scale (fix round 1, M3)

    func testChangedScaleOnAStoredActionNeedsConfirmation() {
        let changes = UnsavedChanges(marks: [.sit: []], savedMarks: [.sit: []], scale: 0.8, savedScale: 0.6)
        XCTAssertEqual(changes.loss, .scale)
    }

    func testScaleWithinDisplayPrecisionIsUnchanged() {
        XCTAssertFalse(UnsavedChanges(scale: 0.601, savedScale: 0.6).needsConfirmation)
        XCTAssertTrue(UnsavedChanges(scale: 0.61, savedScale: 0.6).needsConfirmation)
    }

    func testScaleWithoutAStoredScaleCountsForNothing() {
        XCTAssertFalse(UnsavedChanges(scale: 0.8, savedScale: nil).needsConfirmation)
        XCTAssertFalse(UnsavedChanges(scale: nil, savedScale: 0.8).needsConfirmation)
    }

    func testMarksAreReportedBeforeScale() {
        XCTAssertEqual(UnsavedChanges(marks: [.sit: [1]], savedMarks: [:], scale: 0.8, savedScale: 0.6).loss,
                       .frameMarks)
    }

    // MARK: - Switching the action tab (fix round 1, M2)

    func testSwitchingActionOnAStoredSheetWithChangesAsks() {
        let changes = UnsavedChanges(marks: [.walk: [2]], savedMarks: [.walk: []])
        XCTAssertTrue(changes.needsConfirmationToShowAnotherAction(keepsSheet: false))
    }

    func testSwitchingActionKeepsALoadedFileOrGridSoItDoesNotAsk() {
        let changes = UnsavedChanges(hasFreshImage: true, marks: [.walk: [2]], savedMarks: [:])
        XCTAssertFalse(changes.needsConfirmationToShowAnotherAction(keepsSheet: true))
    }

    func testSwitchingActionAfterAReSplitOfAStoredSheetAsks() {
        let changes = UnsavedChanges(hasFreshImage: true, marks: [.walk: []], savedMarks: [.walk: []])
        XCTAssertTrue(changes.needsConfirmationToShowAnotherAction(keepsSheet: false))
    }

    func testSwitchingActionWithNothingChangedDoesNotAsk() {
        XCTAssertFalse(UnsavedChanges(marks: [.walk: [1]], savedMarks: [.walk: [1]])
            .needsConfirmationToShowAnotherAction(keepsSheet: false))
    }
}

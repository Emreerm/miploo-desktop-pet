import XCTest
@testable import ScreenPetCore

final class FrameCountNoticeTests: XCTestCase {
    func testFreshSheetWhoseCountDiffersShowsTheNotice() {
        XCTAssertTrue(FrameCountNotice.shows(for: .walk, detected: 6, origin: .fresh))
        XCTAssertTrue(FrameCountNotice.shows(for: .walk, detected: 7, origin: .fresh))
        XCTAssertTrue(FrameCountNotice.shows(for: .idle, detected: 8, origin: .fresh))
    }

    func testSheetWithTheActionsCountShowsNothing() {
        for action in PetAction.allCases {
            for origin in [FrameCountNotice.Origin.fresh, .stored(frameCountHint: nil), .stored(frameCountHint: 8)] {
                XCTAssertFalse(FrameCountNotice.shows(for: action, detected: action.expectedFrameCount, origin: origin),
                               "\(action) \(origin)")
            }
        }
    }

    func testNothingDetectedShowsNothing() {
        XCTAssertFalse(FrameCountNotice.shows(for: .walk, detected: 0, origin: .fresh))
        XCTAssertFalse(FrameCountNotice.shows(for: .walk, detected: 0, origin: .stored(frameCountHint: nil)))
    }

    func testActionSavedFromAGridShowsNothingWhateverReDetectionFinds() {
        for action in [PetAction.walk, .run, .stretch] {
            for detected in [5, 6, 7] {
                XCTAssertFalse(FrameCountNotice.shows(for: action, detected: detected,
                                                      origin: .stored(frameCountHint: PetAction.gridFrameCount)),
                               "\(action) \(detected)")
            }
        }
    }

    // Changed in round 1: was testStoredSheetWhoseDetectionMatchesWhatWasSavedShowsNothing (expected false).
    // A stored single-action sheet keeps the notice, because the stepper lives only inside it.
    func testStoredSingleSheetWhoseCountDiffersKeepsTheNotice() {
        XCTAssertTrue(FrameCountNotice.shows(for: .walk, detected: 7, origin: .stored(frameCountHint: nil)))
        XCTAssertTrue(FrameCountNotice.shows(for: .walk, detected: 7, origin: .stored(frameCountHint: 8)))
        XCTAssertTrue(FrameCountNotice.shows(for: .idle, detected: 5, origin: .stored(frameCountHint: nil)))
    }
}

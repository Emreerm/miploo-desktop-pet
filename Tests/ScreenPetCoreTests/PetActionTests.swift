import XCTest
@testable import ScreenPetCore

final class PetActionTests: XCTestCase {
    func testGridOrderIsFixed() {
        XCTAssertEqual(PetAction.gridOrder, [.walk, .run, .idle, .sit, .stretch, .sleep, .fall, .petted])
    }

    func testGridOrderContainsEveryCaseExactlyOnce() {
        XCTAssertEqual(PetAction.gridOrder.count, PetAction.allCases.count)
        XCTAssertEqual(Set(PetAction.gridOrder), Set(PetAction.allCases))
    }

    func testGridFrameCountIsSix() {
        XCTAssertEqual(PetAction.gridFrameCount, 6)
    }

    func testOnlyFallAndPettedAreReactive() {
        for action in PetAction.allCases {
            XCTAssertEqual(action.isReactive, action == .fall || action == .petted, "\(action)")
        }
    }

    func testFallTiming() {
        XCTAssertEqual(PetAction.fall.rawValue, "fall")
        XCTAssertEqual(PetAction.fall.expectedFrameCount, 6)
        XCTAssertEqual(PetAction.fall.defaultFPS, 10)
        XCTAssertTrue(PetAction.fall.loops)
    }

    func testPettedTiming() {
        XCTAssertEqual(PetAction.petted.rawValue, "petted")
        XCTAssertEqual(PetAction.petted.expectedFrameCount, 6)
        XCTAssertEqual(PetAction.petted.defaultFPS, 8)
        XCTAssertTrue(PetAction.petted.loops)
    }

    func testOriginalActionsKeepTheirTiming() {
        let expected: [PetAction: (Int, Double, Bool)] = [
            .idle: (6, 5, true), .sit: (6, 5, true), .walk: (8, 9, true),
            .run: (8, 12, true), .stretch: (8, 8, false), .sleep: (6, 3, true),
        ]
        for (action, (frames, fps, loops)) in expected {
            XCTAssertEqual(action.expectedFrameCount, frames, "\(action)")
            XCTAssertEqual(action.defaultFPS, fps, "\(action)")
            XCTAssertEqual(action.loops, loops, "\(action)")
        }
    }
}

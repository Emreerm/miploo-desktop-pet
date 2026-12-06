import XCTest
@testable import ScreenPetCore

final class DragRulesTests: XCTestCase {
    func testThresholdIsThreePoints() {
        XCTAssertEqual(DragRules.dragThreshold, 3)
    }

    func testDragStartsOnlyOnceTheCursorMovedThreePoints() {
        XCTAssertFalse(DragRules.passesThreshold(dx: 0, dy: 0))
        XCTAssertFalse(DragRules.passesThreshold(dx: 2, dy: 2))
        XCTAssertTrue(DragRules.passesThreshold(dx: 3, dy: 0))
        XCTAssertTrue(DragRules.passesThreshold(dx: 0, dy: -3))
        XCTAssertTrue(DragRules.passesThreshold(dx: -2.2, dy: 2.2))
    }

    func testNonFiniteMovementDoesNotStartADrag() {
        XCTAssertFalse(DragRules.passesThreshold(dx: .nan, dy: 0))
        XCTAssertFalse(DragRules.passesThreshold(dx: .infinity, dy: 0))
    }

    func testDropHeightIsTheFeetAboveTheFloor() {
        XCTAssertEqual(DragRules.dropHeight(feetY: 250, floorY: 50), 200)
    }

    func testDropHeightBelowOnePointIsZero() {
        XCTAssertEqual(DragRules.dropDeadZone, 1)
        XCTAssertEqual(DragRules.dropHeight(feetY: 50.9, floorY: 50), 0)
        XCTAssertEqual(DragRules.dropHeight(feetY: 51, floorY: 50), 1)
        XCTAssertEqual(DragRules.dropHeight(feetY: 20, floorY: 50), 0)
    }

    func testNonFiniteDropHeightIsZero() {
        XCTAssertEqual(DragRules.dropHeight(feetY: .nan, floorY: 0), 0)
        XCTAssertEqual(DragRules.dropHeight(feetY: .infinity, floorY: 0), 0)
    }

    func testDemoDropIsClampedToTheScreenHeight() {
        XCTAssertEqual(DragRules.demoDropHeight(5000, screenHeight: 1080), 1080)
        XCTAssertEqual(DragRules.demoDropHeight(400, screenHeight: 1080), 400)
    }
}

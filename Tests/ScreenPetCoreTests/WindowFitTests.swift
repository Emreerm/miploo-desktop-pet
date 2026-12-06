import XCTest
@testable import ScreenPetCore

final class WindowFitTests: XCTestCase {
    private let ideal = 764.0
    private let minimum = 480.0

    func testFitsKeepsTheIdealHeight() {
        // 13-inch MacBook Air: 900 pt screen, ~869 visible below the menu bar, 28 pt title bar.
        XCTAssertEqual(WindowFit.contentHeight(ideal: ideal, minimum: minimum, visibleHeight: 869, titleBarHeight: 28), ideal)
        XCTAssertEqual(WindowFit.contentHeight(ideal: ideal, minimum: minimum, visibleHeight: 1400, titleBarHeight: 28), ideal)
    }

    func testExactFitKeepsTheIdealHeight() {
        let visible = ideal + 28 + WindowFit.screenMargin
        XCTAssertEqual(WindowFit.contentHeight(ideal: ideal, minimum: minimum, visibleHeight: visible, titleBarHeight: 28), ideal)
    }

    func testShortScreenIsCappedToVisibleHeightLessTitleBarAndMargin() {
        let height = WindowFit.contentHeight(ideal: ideal, minimum: minimum, visibleHeight: 700, titleBarHeight: 28)
        XCTAssertEqual(height, 700 - 28 - WindowFit.screenMargin)
        XCTAssertLessThan(height, ideal)
    }

    func testNeverBelowTheMinimum() {
        XCTAssertEqual(WindowFit.contentHeight(ideal: ideal, minimum: minimum, visibleHeight: 300, titleBarHeight: 28), minimum)
        XCTAssertEqual(WindowFit.contentHeight(ideal: ideal, minimum: minimum, visibleHeight: 0, titleBarHeight: 28), minimum)
    }

    func testUnknownScreenKeepsTheIdealHeight() {
        XCTAssertEqual(WindowFit.contentHeight(ideal: ideal, minimum: minimum, visibleHeight: nil, titleBarHeight: 28), ideal)
        XCTAssertEqual(WindowFit.contentHeight(ideal: ideal, minimum: minimum, visibleHeight: .nan, titleBarHeight: 28), ideal)
    }
}

import XCTest
@testable import ScreenPetCore

final class ScaleEstimatorTests: XCTestCase {
    /// A transparent frame with an opaque column `contentHeight` pixels tall.
    private func frame(contentHeight: Int) -> RGBAImage {
        var img = RGBAImage(width: 8, height: contentHeight + 10, fill: (0, 0, 0, 0))
        for y in 5..<(5 + contentHeight) {
            img.setPixel(3, y, (200, 150, 100, 255))
        }
        return img
    }

    func testSuggestedScaleIsOneForWalk() {
        let walk = [frame(contentHeight: 100), frame(contentHeight: 100)]
        XCTAssertEqual(ScaleEstimator.suggestedScale(for: .walk, frames: walk, walkFrames: walk), 1.0)
    }

    func testSuggestedScaleMatchesWalkHeight() {
        let walk = [frame(contentHeight: 100), frame(contentHeight: 100), frame(contentHeight: 100)]
        let sit = [frame(contentHeight: 200), frame(contentHeight: 200)]
        XCTAssertEqual(
            ScaleEstimator.suggestedScale(for: .sit, frames: sit, walkFrames: walk),
            0.575,
            accuracy: 1e-9
        )
    }

    func testSuggestedScaleIsOneWithoutWalk() {
        let sit = [frame(contentHeight: 200)]
        XCTAssertEqual(ScaleEstimator.suggestedScale(for: .sit, frames: sit, walkFrames: nil), 1.0)
    }

    func testEffectiveScalePinsWalkToOne() {
        XCTAssertEqual(ScaleEstimator.effectiveScale(for: .walk, requested: 1.4), 1.0)
        XCTAssertEqual(ScaleEstimator.effectiveScale(for: .walk, requested: 0.3), 1.0)
    }

    func testEffectiveScaleKeepsRequestedForOtherActions() {
        for action in PetAction.allCases where action != .walk {
            XCTAssertEqual(ScaleEstimator.effectiveScale(for: action, requested: 1.4), 1.4, "\(action)")
        }
    }
}

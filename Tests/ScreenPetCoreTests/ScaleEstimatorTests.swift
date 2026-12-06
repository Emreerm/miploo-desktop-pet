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

    /// A transparent frame with an opaque `width` x `height` block.
    private func frame(width: Int, height: Int) -> RGBAImage {
        var img = RGBAImage(width: width + 10, height: height + 10, fill: (0, 0, 0, 0))
        for y in 5..<(5 + height) {
            for x in 5..<(5 + width) {
                img.setPixel(x, y, (200, 150, 100, 255))
            }
        }
        return img
    }

    private func gridRowFrames(_ action: PetAction) throws -> [RGBAImage] {
        let url = try XCTUnwrap(Bundle.module.url(forResource: "sample-grid8", withExtension: "png",
                                                  subdirectory: "Fixtures"))
        let rows = try GridSheetProcessor.process(try RGBAImage(contentsOf: url))
        let row = try XCTUnwrap(rows.first { $0.action == action })
        return try row.result.get().frames
    }

    /// Fall is matched by area, not height: a fall pose drawn at twice the walk's pixel density
    /// (twice as wide and twice as tall) is drawn at half scale.
    func testFallDrawnAtTwiceTheDensityGetsHalfScale() {
        let walk = [frame(width: 60, height: 40), frame(width: 60, height: 40), frame(width: 60, height: 40)]
        let fall = [frame(width: 80, height: 100), frame(width: 80, height: 100)]
        let reference = ScaleEstimator.suggestedScale(for: .fall, frames: fall, walkFrames: walk)
        let doubled = [frame(width: 160, height: 200), frame(width: 160, height: 200)]
        XCTAssertEqual(ScaleEstimator.suggestedScale(for: .fall, frames: doubled, walkFrames: walk),
                       reference / 2, accuracy: 1e-9)
        XCTAssertEqual(reference, (60.0 * 40.0 / (80.0 * 100.0)).squareRoot(), accuracy: 1e-9)
    }

    func testFallIsOneWithoutWalk() {
        XCTAssertEqual(ScaleEstimator.suggestedScale(for: .fall, frames: [frame(width: 80, height: 100)],
                                                     walkFrames: nil), 1.0)
    }

    /// The fixture's walk and fall rows were drawn at the same scale, so a fall imported on its own over that
    /// walk should keep about the same size: within 10 % of 1.0 (measured 1.03; the height rule gives 0.85).
    func testFallRowFromTheGridFixtureKeepsItsSizeAgainstTheWalkRow() throws {
        let scale = ScaleEstimator.suggestedScale(for: .fall, frames: try gridRowFrames(.fall),
                                                  walkFrames: try gridRowFrames(.walk))
        XCTAssertEqual(scale, 1.0, accuracy: 0.1)
        XCTAssertNotEqual(scale, 1.0, "fall must be estimated, not pinned")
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

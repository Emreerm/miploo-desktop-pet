import Foundation
import XCTest
@testable import ScreenPetCore

final class RGBAImageTests: XCTestCase {
    private var tempURL: URL!

    override func setUpWithError() throws {
        tempURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("RGBAImageTests-\(UUID().uuidString).png")
    }

    override func tearDownWithError() throws {
        try? FileManager.default.removeItem(at: tempURL)
    }

    func testPNGRoundTripKeepsOpaqueAndTransparentPixels() throws {
        let img = RGBAImage(width: 2, height: 1, pixels: [255, 0, 255, 255, 0, 0, 0, 0])
        try img.writePNG(to: tempURL)
        XCTAssertEqual(try RGBAImage(contentsOf: tempURL), img)
    }

    func testCropAndOpaqueBounds() {
        var img = RGBAImage(width: 4, height: 4, fill: (0, 0, 0, 0))
        img.setPixel(1, 2, (10, 20, 30, 255))
        img.setPixel(2, 3, (40, 50, 60, 255))
        let bounds = img.opaqueBounds()
        XCTAssertEqual(bounds, PixelRect(x: 1, y: 2, width: 2, height: 2))

        let cropped = img.cropped(to: PixelRect(x: 1, y: 2, width: 2, height: 2))
        XCTAssertEqual(cropped.width, 2)
        XCTAssertEqual(cropped.height, 2)
        XCTAssertTrue(cropped.pixel(0, 0) == (10, 20, 30, 255))
        XCTAssertTrue(cropped.pixel(1, 1) == (40, 50, 60, 255))
        XCTAssertTrue(cropped.pixel(1, 0) == (0, 0, 0, 0))
    }

    func testOpaqueBoundsNilWhenEmpty() {
        let img = RGBAImage(width: 3, height: 3, fill: (255, 255, 255, 127))
        XCTAssertNil(img.opaqueBounds())
    }

    func testFlipHorizontally() {
        let img = RGBAImage(width: 2, height: 1, pixels: [1, 2, 3, 255, 4, 5, 6, 255])
        let flipped = img.flippedHorizontally()
        XCTAssertEqual(flipped.pixels, [4, 5, 6, 255, 1, 2, 3, 255])
    }

    func testUnreadableFileThrows() {
        let missing = URL(fileURLWithPath: "/nonexistent/screenpet/missing.png")
        XCTAssertThrowsError(try RGBAImage(contentsOf: missing)) { error in
            guard case ImageError.unreadable = error else {
                return XCTFail("expected ImageError.unreadable, got \(error)")
            }
        }
    }

    func testFixtureLoads() throws {
        let url = try XCTUnwrap(
            Bundle.module.url(forResource: "sample-walk", withExtension: "png", subdirectory: "Fixtures")
        )
        let img = try RGBAImage(contentsOf: url)
        XCTAssertEqual(img.width, 2172)
        XCTAssertEqual(img.height, 724)
        XCTAssertEqual(img.pixels.count, 2172 * 724 * 4)
    }
}

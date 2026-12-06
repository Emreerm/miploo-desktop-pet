import XCTest
@testable import ScreenPetCore

final class ContactSheetTests: XCTestCase {
    private func solid(_ color: (UInt8, UInt8, UInt8, UInt8)) -> RGBAImage {
        RGBAImage(width: 10, height: 10, fill: color)
    }

    func testContactSheetWidth() {
        let sheet = ContactSheet.render([solid((255, 0, 0, 255)), solid((0, 255, 0, 255)), solid((0, 0, 255, 255))])
        XCTAssertEqual(sheet.width, 3 * 10 + 4 * 8)
        XCTAssertEqual(sheet.height, 10 + 2 * 8)
    }

    func testFramesSitLeftToRightOnDarkBackground() {
        let sheet = ContactSheet.render([solid((255, 0, 0, 255)), solid((0, 255, 0, 255))])
        XCTAssertTrue(sheet.pixel(0, 0) == (30, 32, 40, 255))
        XCTAssertTrue(sheet.pixel(18, 18) == (30, 32, 40, 255), "gutter between frames")
        XCTAssertTrue(sheet.pixel(8, 8) == (255, 0, 0, 255), "first frame")
        XCTAssertTrue(sheet.pixel(26, 8) == (0, 255, 0, 255), "second frame")
    }

    func testTransparentPixelsShowBackground() {
        let sheet = ContactSheet.render([solid((255, 255, 255, 0))])
        XCTAssertTrue(sheet.pixel(12, 12) == (30, 32, 40, 255))
    }

    func testExcludedFramesDrawnAtQuarterOpacity() {
        let sheet = ContactSheet.render([solid((255, 255, 255, 255)), solid((255, 255, 255, 255))], excluded: [1])
        XCTAssertTrue(sheet.pixel(8, 8) == (255, 255, 255, 255))
        // 25% white over (30, 32, 40): 30 + (255 - 30) * 0.25 = 86.25, 32 -> 87.75, 40 -> 93.75
        let dimmed = sheet.pixel(26, 8)
        XCTAssertEqual([dimmed.r, dimmed.g, dimmed.b, dimmed.a], [86, 88, 94, 255])
    }
}

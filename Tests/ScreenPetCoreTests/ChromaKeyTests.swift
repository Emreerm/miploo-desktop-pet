import XCTest
@testable import ScreenPetCore

final class ChromaKeyTests: XCTestCase {
    private typealias Pixel = (UInt8, UInt8, UInt8, UInt8)

    private let magenta: Pixel = (255, 0, 255, 255)
    private let fur: Pixel = (230, 190, 150, 255)
    private let pink: Pixel = (240, 170, 200, 255)
    private let clear: Pixel = (0, 0, 0, 0)

    private func assertPixel(
        _ image: RGBAImage, _ x: Int, _ y: Int, _ expected: Pixel,
        file: StaticString = #filePath, line: UInt = #line
    ) {
        let p = image.pixel(x, y)
        XCTAssertTrue(
            p.r == expected.0 && p.g == expected.1 && p.b == expected.2 && p.a == expected.3,
            "pixel (\(x), \(y)) is \(p), expected \(expected)",
            file: file, line: line
        )
    }

    func testPureMagentaBecomesTransparent() {
        let out = ChromaKey.removeBackground(RGBAImage(width: 1, height: 1, fill: magenta))
        assertPixel(out, 0, 0, clear)
    }

    func testNearMagentaBecomesTransparent() {
        let out = ChromaKey.removeBackground(RGBAImage(width: 1, height: 1, fill: (250, 10, 245, 255)))
        assertPixel(out, 0, 0, clear)
    }

    func testFurIsUnchanged() {
        let out = ChromaKey.removeBackground(RGBAImage(width: 3, height: 3, fill: fur))
        assertPixel(out, 1, 1, fur)
    }

    func testAlreadyTransparentStaysTransparent() {
        let out = ChromaKey.removeBackground(RGBAImage(width: 1, height: 1, fill: (10, 20, 30, 0)))
        assertPixel(out, 0, 0, clear)
    }

    func testEdgePinkIsPulledToFurTone() {
        var img = RGBAImage(width: 5, height: 1, fill: fur)
        img.setPixel(0, 0, magenta)
        img.setPixel(1, 0, magenta)
        img.setPixel(2, 0, pink)
        let out = ChromaKey.removeBackground(img)
        assertPixel(out, 2, 0, (218, 170, 170, 255))
    }

    func testInteriorPinkIsUntouched() {
        var img = RGBAImage(width: 13, height: 13, fill: magenta)
        for y in 2..<11 {
            for x in 2..<11 {
                img.setPixel(x, y, fur)
            }
        }
        img.setPixel(6, 6, pink)
        let out = ChromaKey.removeBackground(img)
        assertPixel(out, 6, 6, pink)
    }

    func testPinkThreePixelsFromBackgroundIsDespilled() {
        var img = RGBAImage(width: 8, height: 1, fill: fur)
        img.setPixel(0, 0, magenta)
        img.setPixel(3, 0, pink)
        let out = ChromaKey.removeBackground(img)
        assertPixel(out, 3, 0, (218, 170, 170, 255))
    }

    func testPinkFourPixelsFromBackgroundIsUnchanged() {
        var img = RGBAImage(width: 9, height: 1, fill: fur)
        img.setPixel(0, 0, magenta)
        img.setPixel(4, 0, pink)
        let out = ChromaKey.removeBackground(img)
        assertPixel(out, 4, 0, pink)
    }
}

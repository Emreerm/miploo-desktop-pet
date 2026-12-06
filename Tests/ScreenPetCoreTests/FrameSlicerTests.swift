import XCTest
@testable import ScreenPetCore

final class FrameSlicerTests: XCTestCase {
    private typealias Pixel = (UInt8, UInt8, UInt8, UInt8)

    private let magenta: Pixel = (255, 0, 255, 255)
    private let fur: Pixel = (230, 190, 150, 255)

    private func fill(_ image: inout RGBAImage, xs: Range<Int>, ys: Range<Int>, _ color: Pixel) {
        for y in ys {
            for x in xs {
                image.setPixel(x, y, color)
            }
        }
    }

    /// 100x20 sheet: three fur blocks and a 3-pixel-wide speck, keyed to transparency.
    private func keyedSyntheticSheet() -> RGBAImage {
        var img = RGBAImage(width: 100, height: 20, fill: magenta)
        fill(&img, xs: 5..<30, ys: 6..<20, fur)
        fill(&img, xs: 40..<65, ys: 10..<20, fur)
        fill(&img, xs: 70..<95, ys: 6..<20, fur)
        fill(&img, xs: 34..<37, ys: 15..<20, fur)
        return ChromaKey.removeBackground(img)
    }

    func testDetectsThreeFramesAndDropsSpeck() {
        let rects = FrameSlicer.detectFrames(in: keyedSyntheticSheet())
        XCTAssertEqual(rects.map { $0.x }, [5, 40, 70])
        XCTAssertEqual(rects.map { $0.width }, [25, 25, 25])
        XCTAssertEqual(rects.map { $0.y }, [0, 0, 0])
        XCTAssertEqual(rects.map { $0.height }, [20, 20, 20])
    }

    func testAlignedFramesShareSizeAndBaseline() throws {
        let keyed = keyedSyntheticSheet()
        let frames = FrameSlicer.align(keyed, rects: FrameSlicer.detectFrames(in: keyed))
        XCTAssertEqual(frames.count, 3)
        for frame in frames {
            XCTAssertEqual(frame.width, 33)
            XCTAssertEqual(frame.height, 22)
            let bounds = try XCTUnwrap(frame.opaqueBounds())
            XCTAssertEqual(bounds.y + bounds.height - 1, 17)
            XCTAssertEqual(bounds.x, 4)
            XCTAssertEqual(bounds.width, 25)
            XCTAssertEqual(frame.width - (bounds.x + bounds.width), bounds.x)
        }
        XCTAssertEqual(try XCTUnwrap(frames[0].opaqueBounds()).height, 14)
        XCTAssertEqual(try XCTUnwrap(frames[1].opaqueBounds()).height, 10)
    }

    func testEqualCellsSplitsMergedBlock() {
        var img = RGBAImage(width: 100, height: 20, fill: magenta)
        fill(&img, xs: 20..<80, ys: 4..<20, fur)
        let keyed = ChromaKey.removeBackground(img)
        XCTAssertEqual(FrameSlicer.detectFrames(in: keyed).count, 1)

        let cells = FrameSlicer.equalCells(in: keyed, count: 2)
        XCTAssertEqual(cells, [
            PixelRect(x: 0, y: 0, width: 50, height: 20),
            PixelRect(x: 50, y: 0, width: 50, height: 20),
        ])
        let frames = FrameSlicer.align(keyed, rects: cells)
        XCTAssertEqual(frames.count, 2)
    }

    func testAlignSkipsEmptyCells() {
        let keyed = keyedSyntheticSheet()
        let rects = [
            PixelRect(x: 5, y: 0, width: 25, height: 20),
            PixelRect(x: 30, y: 0, width: 4, height: 20),
            PixelRect(x: 70, y: 0, width: 25, height: 20),
        ]
        XCTAssertEqual(FrameSlicer.align(keyed, rects: rects).count, 2)
    }
}

import Foundation
import XCTest
@testable import ScreenPetCore

final class GridSheetProcessorTests: XCTestCase {
    private typealias Pixel = (UInt8, UInt8, UInt8, UInt8)

    private let magenta: Pixel = (255, 0, 255, 255)
    private let fur: Pixel = (230, 190, 150, 255)

    private func fixture(_ name: String) throws -> RGBAImage {
        let url = try XCTUnwrap(Bundle.module.url(forResource: name, withExtension: "png", subdirectory: "Fixtures"))
        return try RGBAImage(contentsOf: url)
    }

    private func fill(_ image: inout RGBAImage, xs: Range<Int>, ys: Range<Int>, _ color: Pixel) {
        for y in ys {
            for x in xs {
                image.setPixel(x, y, color)
            }
        }
    }

    private static let rowHeight = 30
    private static let rowGap = 5
    private static let sheetWidth = 215

    /// Magenta sheet with `rowCount` rows of six 25 px wide blobs, rows 30 px tall and 5 px apart.
    /// The row at `badRow` instead holds 19 px wide blobs (narrower than the frame minimum) one pixel apart.
    /// That row fails on background share (`.noBackground`): with a hint, too-narrow blobs alone would just be
    /// equal-split, exactly as single-action import does.
    private func syntheticGrid(rowCount: Int, badRow: Int? = nil) -> RGBAImage {
        let height = Self.rowGap + rowCount * (Self.rowHeight + Self.rowGap)
        var img = RGBAImage(width: Self.sheetWidth, height: height, fill: magenta)
        for row in 0..<rowCount {
            let y0 = Self.rowGap + row * (Self.rowHeight + Self.rowGap)
            let ys = y0..<(y0 + Self.rowHeight)
            if row == badRow {
                for x0 in stride(from: 0, to: Self.sheetWidth, by: 20) {
                    fill(&img, xs: x0..<min(x0 + 19, Self.sheetWidth), ys: ys, fur)
                }
            } else {
                for frame in 0..<6 {
                    let x0 = 5 + frame * 35
                    fill(&img, xs: x0..<(x0 + 25), ys: ys, fur)
                }
            }
        }
        return img
    }

    // MARK: - detectRows

    func testDetectRowsFindsBandsSeparatedByFivePixels() {
        var img = RGBAImage(width: 40, height: 80, fill: (0, 0, 0, 0))
        fill(&img, xs: 3..<10, ys: 2..<22, fur)
        fill(&img, xs: 20..<30, ys: 27..<50, fur)
        fill(&img, xs: 0..<40, ys: 55..<78, fur)
        let rects = FrameSlicer.detectRows(in: img)
        XCTAssertEqual(rects, [
            PixelRect(x: 0, y: 2, width: 40, height: 20),
            PixelRect(x: 0, y: 27, width: 40, height: 23),
            PixelRect(x: 0, y: 55, width: 40, height: 23),
        ])
    }

    func testDetectRowsDropsSpecks() {
        var img = RGBAImage(width: 40, height: 60, fill: (0, 0, 0, 0))
        fill(&img, xs: 5..<35, ys: 2..<8, fur)
        fill(&img, xs: 5..<35, ys: 20..<50, fur)
        XCTAssertEqual(FrameSlicer.detectRows(in: img), [PixelRect(x: 0, y: 20, width: 40, height: 30)])
    }

    // MARK: - Real sheet

    func testRealGridFixtureYieldsEightRowsOfSixFrames() throws {
        let rows = try GridSheetProcessor.process(fixture("sample-grid8"))
        XCTAssertEqual(rows.map(\.action), PetAction.gridOrder)
        for row in rows {
            let sheet = try row.result.get()
            XCTAssertEqual(sheet.frames.count, 6, "\(row.action)")
            XCTAssertEqual(sheet.detectedCount, 6, "\(row.action)")
            XCTAssertFalse(sheet.usedEqualSplit, "\(row.action)")
        }
    }

    func testRowSourcesDoNotLeakNeighbors() throws {
        let source = try fixture("sample-grid8")
        let bands = FrameSlicer.detectRows(in: ChromaKey.removeBackground(source))
        let rows = try GridSheetProcessor.process(source)
        XCTAssertEqual(bands.count, rows.count)
        for (band, row) in zip(bands, rows) {
            XCTAssertEqual(row.source.width, source.width)
            XCTAssertLessThanOrEqual(row.source.height, band.height + 4, "\(row.action)")
            let alone = try SpriteSheetProcessor.process(row.source, frameCountHint: PetAction.gridFrameCount)
            XCTAssertEqual(alone.frames, try row.result.get().frames, "\(row.action)")
        }
    }

    // MARK: - Row count

    func testWrongRowCountThrows() throws {
        let sheet = syntheticGrid(rowCount: 7)
        XCTAssertThrowsError(try GridSheetProcessor.process(sheet)) { error in
            XCTAssertEqual(error as? SpriteSheetError, .rowCountMismatch(found: 7, expected: 8))
        }
        let explicit = Array(PetAction.gridOrder.prefix(7))
        let rows = try GridSheetProcessor.process(sheet, rows: explicit)
        XCTAssertEqual(rows.map(\.action), explicit)
        for row in rows {
            XCTAssertEqual(try row.result.get().frames.count, 6, "\(row.action)")
        }
    }

    func testOneBadRowDoesNotFailOthers() throws {
        let rows = try GridSheetProcessor.process(syntheticGrid(rowCount: 8, badRow: 3))
        XCTAssertEqual(rows.count, 8)
        for (index, row) in rows.enumerated() {
            if index == 3 {
                XCTAssertThrowsError(try row.result.get(), "\(row.action)") { error in
                    XCTAssertEqual(error as? SpriteSheetError, .noBackground)
                }
            } else {
                XCTAssertEqual(try row.result.get().frames.count, 6, "\(row.action)")
            }
        }
    }

    // MARK: - Crop bounds

    /// Six 22 px wide fur blobs across the full height of each band in `bands`, on magenta.
    private func bandedSheet(height: Int, bands: [Range<Int>]) -> RGBAImage {
        var img = RGBAImage(width: Self.sheetWidth, height: height, fill: magenta)
        for ys in bands {
            for frame in 0..<6 {
                let x0 = 5 + frame * 35
                fill(&img, xs: x0..<(x0 + 22), ys: ys, fur)
            }
        }
        return img
    }

    private func assertRows(
        _ rows: [GridRow], of source: RGBAImage, cropYs expected: [Range<Int>],
        file: StaticString = #filePath, line: UInt = #line
    ) throws {
        XCTAssertEqual(rows.count, expected.count, file: file, line: line)
        for (row, ys) in zip(rows, expected) {
            let rect = PixelRect(x: 0, y: ys.lowerBound, width: source.width, height: ys.count)
            XCTAssertEqual(row.source, source.cropped(to: rect), "\(row.action) crop", file: file, line: line)
            let alone = try SpriteSheetProcessor.process(row.source, frameCountHint: PetAction.gridFrameCount)
            XCTAssertEqual(alone.frames, try row.result.get().frames, "\(row.action) frames", file: file, line: line)
            XCTAssertEqual(alone.frames.count, 6, "\(row.action)", file: file, line: line)
        }
    }

    func testCropBoundsAtImageEdgesAndNarrowGaps() throws {
        // Band 0 starts at y = 0, a 1 px gap, band 1, a 2 px gap, band 2 ends at the image height.
        let source = bandedSheet(height: 78, bands: [0..<25, 26..<51, 53..<78])
        let rows = try GridSheetProcessor.process(source, rows: [.walk, .run, .idle])
        try assertRows(rows, of: source, cropYs: [0..<26, 25..<53, 51..<78])
    }

    func testCropMarginStopsBeforeDroppedSpeck() throws {
        // A 3 px tall speck (dropped by detectRows) sits 1 px above band 1 and 4 px below band 0's crop.
        var source = bandedSheet(height: 100, bands: [5..<35, 45..<75])
        fill(&source, xs: 10..<20, ys: 41..<44, fur)
        let rows = try GridSheetProcessor.process(source, rows: [.walk, .run])
        try assertRows(rows, of: source, cropYs: [3..<37, 44..<77])
        let frame = try XCTUnwrap(try rows[1].result.get().frames.first)
        XCTAssertEqual(frame.height, 30 + 2 * 4, "speck leaked into the frames")
    }

    func testTouchingRowsAreCountedAsOne() {
        var sheet = syntheticGrid(rowCount: 8)
        let gapStart = Self.rowGap + 4 * (Self.rowHeight + Self.rowGap) - Self.rowGap
        fill(&sheet, xs: 5..<30, ys: gapStart..<(gapStart + Self.rowGap), fur)
        XCTAssertThrowsError(try GridSheetProcessor.process(sheet)) { error in
            XCTAssertEqual(error as? SpriteSheetError, .rowCountMismatch(found: 7, expected: 8))
        }
    }

    func testRowCountOfSingleRowSheetIsOne() throws {
        XCTAssertEqual(GridSheetProcessor.rowCount(of: try fixture("sample-walk")), 1)
    }

    func testPhotoIsRejected() {
        var photo = RGBAImage(width: 300, height: 200, fill: (90, 120, 80, 255))
        fill(&photo, xs: 0..<300, ys: 100..<104, magenta)
        XCTAssertThrowsError(try GridSheetProcessor.process(photo)) { error in
            XCTAssertEqual(error as? SpriteSheetError, .noBackground)
        }
    }
}

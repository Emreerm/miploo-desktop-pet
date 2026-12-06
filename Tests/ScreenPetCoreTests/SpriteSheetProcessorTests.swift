import Foundation
import XCTest
@testable import ScreenPetCore

final class SpriteSheetProcessorTests: XCTestCase {
    private typealias Pixel = (UInt8, UInt8, UInt8, UInt8)

    private let magenta: Pixel = (255, 0, 255, 255)
    private let fur: Pixel = (230, 190, 150, 255)

    private func fixture() throws -> RGBAImage {
        let url = try XCTUnwrap(
            Bundle.module.url(forResource: "sample-walk", withExtension: "png", subdirectory: "Fixtures")
        )
        return try RGBAImage(contentsOf: url)
    }

    private func syntheticSheet(background: Pixel) -> RGBAImage {
        var img = RGBAImage(width: 100, height: 20, fill: background)
        for (xs, ys) in [(5..<30, 6..<20), (40..<65, 10..<20), (70..<95, 6..<20), (34..<37, 15..<20)] {
            for y in ys {
                for x in xs {
                    img.setPixel(x, y, fur)
                }
            }
        }
        return img
    }

    func testFixtureYieldsEightCleanFrames() throws {
        let sheet = try SpriteSheetProcessor.process(fixture())
        XCTAssertEqual(sheet.frames.count, 8)
        XCTAssertFalse(sheet.usedEqualSplit)
        XCTAssertEqual(sheet.detectedCount, 8)

        let first = try XCTUnwrap(sheet.frames.first)
        XCTAssertTrue((250...262).contains(first.width), "frame width \(first.width)")
        for frame in sheet.frames {
            XCTAssertEqual(frame.width, first.width)
            XCTAssertEqual(frame.height, first.height)
            var magentaLeft = 0
            for i in stride(from: 0, to: frame.pixels.count, by: 4) where frame.pixels[i + 3] >= 128 {
                let r = Int(frame.pixels[i]), g = Int(frame.pixels[i + 1]), b = Int(frame.pixels[i + 2])
                if min(r, b) - g >= 70 { magentaLeft += 1 }
            }
            XCTAssertEqual(magentaLeft, 0)
        }
    }

    func testHintMatchingDetectionKeepsDetectedFrames() throws {
        let sheet = try SpriteSheetProcessor.process(fixture(), frameCountHint: 8)
        XCTAssertEqual(sheet.frames.count, 8)
        XCTAssertFalse(sheet.usedEqualSplit)
    }

    func testHintDifferentFromDetectionUsesEqualSplit() throws {
        let sheet = try SpriteSheetProcessor.process(fixture(), frameCountHint: 4)
        XCTAssertEqual(sheet.frames.count, 4)
        XCTAssertTrue(sheet.usedEqualSplit)
        XCTAssertEqual(sheet.detectedCount, 8)
    }

    func testOpaqueNonMagentaImageThrowsNoBackground() {
        let white = RGBAImage(width: 50, height: 50, fill: (255, 255, 255, 255))
        XCTAssertThrowsError(try SpriteSheetProcessor.process(white)) { error in
            XCTAssertEqual(error as? SpriteSheetError, .noBackground)
        }
    }

    /// A photo, not a sheet: a small magenta patch in an opaque image must not become a 1-frame "pet".
    func testPhotoWithSmallMagentaPatchThrowsNoBackground() {
        var photo = RGBAImage(width: 300, height: 200, fill: (90, 120, 80, 255))
        for y in 50..<56 {
            for x in 100..<106 {
                photo.setPixel(x, y, magenta)
            }
        }
        XCTAssertThrowsError(try SpriteSheetProcessor.process(photo)) { error in
            XCTAssertEqual(error as? SpriteSheetError, .noBackground)
        }
    }

    /// An image whose left `percent` columns are magenta and the rest opaque fur.
    private func image(backgroundPercent percent: Int) -> RGBAImage {
        var img = RGBAImage(width: 100, height: 10, fill: fur)
        for y in 0..<10 {
            for x in 0..<percent {
                img.setPixel(x, y, magenta)
            }
        }
        return img
    }

    func testBackgroundShareBelowMinimumThrowsNoBackground() {
        XCTAssertEqual(SpriteSheetProcessor.minimumBackgroundShare, 0.25)
        XCTAssertThrowsError(try SpriteSheetProcessor.process(image(backgroundPercent: 24))) { error in
            XCTAssertEqual(error as? SpriteSheetError, .noBackground)
        }
        XCTAssertNoThrow(try SpriteSheetProcessor.process(image(backgroundPercent: 25)))
    }

    func testFixtureAndSyntheticSheetsClearTheBackgroundShareComfortably() throws {
        let fixtureShare = SpriteSheetProcessor.backgroundShare(ChromaKey.removeBackground(try fixture()))
        let syntheticShare = SpriteSheetProcessor.backgroundShare(
            ChromaKey.removeBackground(syntheticSheet(background: magenta))
        )
        XCTAssertGreaterThan(fixtureShare, 2 * SpriteSheetProcessor.minimumBackgroundShare, "fixture \(fixtureShare)")
        XCTAssertGreaterThan(syntheticShare, 2 * SpriteSheetProcessor.minimumBackgroundShare,
                             "synthetic \(syntheticShare)")
    }

    func testAllMagentaImageThrowsNoFrames() {
        let allMagenta = RGBAImage(width: 50, height: 50, fill: magenta)
        XCTAssertThrowsError(try SpriteSheetProcessor.process(allMagenta)) { error in
            XCTAssertEqual(error as? SpriteSheetError, .noFrames)
        }
    }

    func testTransparentPNGInputIsAccepted() throws {
        let sheet = try SpriteSheetProcessor.process(syntheticSheet(background: (0, 0, 0, 0)))
        XCTAssertEqual(sheet.frames.count, 3)
        XCTAssertEqual(sheet.detectedCount, 3)
        XCTAssertFalse(sheet.usedEqualSplit)
    }

    func testFixtureProcessesQuickly() throws {
        let source = try fixture()
        let start = Date()
        _ = try SpriteSheetProcessor.process(source)
        let elapsed = Date().timeIntervalSince(start)
        XCTAssertLessThan(elapsed, 3.0, "process took \(elapsed) s")
    }
}

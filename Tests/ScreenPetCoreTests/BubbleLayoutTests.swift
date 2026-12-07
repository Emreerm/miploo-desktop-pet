import CoreGraphics
import XCTest
@testable import ScreenPetCore

final class BubbleLayoutTests: XCTestCase {
    private let screen = CGRect(x: 0, y: 0, width: 1440, height: 900)
    private let size = CGSize(width: 120, height: 40)
    private let tailWidth: CGFloat = 8
    private let inset: CGFloat = 6
    private let gap: CGFloat = 2

    private func place(_ pet: CGRect, size: CGSize? = nil, screen: CGRect? = nil) -> BubbleLayout.Placement {
        BubbleLayout.place(petRect: pet, bubbleSize: size ?? self.size, tailWidth: tailWidth,
                           bodyInset: inset, gap: gap, screen: screen ?? self.screen)
    }

    /// Bubble fully inside the screen, tail inside the caps.
    private func assertOnScreen(_ placement: BubbleLayout.Placement, size: CGSize? = nil, screen: CGRect? = nil,
                                file: StaticString = #filePath, line: UInt = #line) {
        let size = size ?? self.size
        let screen = screen ?? self.screen
        let frame = CGRect(origin: placement.origin, size: size)
        XCTAssertTrue(screen.contains(frame), "\(frame) not in \(screen)", file: file, line: line)
        XCTAssertGreaterThanOrEqual(placement.tailX, inset, file: file, line: line)
        XCTAssertLessThanOrEqual(placement.tailX, size.width - inset - tailWidth, file: file, line: line)
    }

    /// The tail's screen span lies over the pet.
    private func assertTailOverPet(_ placement: BubbleLayout.Placement, _ pet: CGRect,
                                   file: StaticString = #filePath, line: UInt = #line) {
        let tailMinX = placement.origin.x + placement.tailX
        XCTAssertGreaterThanOrEqual(tailMinX, pet.minX, file: file, line: line)
        XCTAssertLessThanOrEqual(tailMinX + tailWidth, pet.maxX, file: file, line: line)
    }

    func testCentersTheTailOverThePetAboveItsTop() {
        let pet = CGRect(x: 600, y: 0, width: 64, height: 64)
        let placement = place(pet)
        XCTAssertEqual(placement, BubbleLayout.Placement(origin: CGPoint(x: 572, y: 66), tailX: 56))
        XCTAssertEqual(placement.origin.x + placement.tailX + tailWidth / 2, pet.midX)
        assertOnScreen(placement)
    }

    func testLeftEdgeSlidesTheBubbleInAndKeepsTheTailOverThePet() {
        let pet = CGRect(x: 0, y: 0, width: 64, height: 64)
        let placement = place(pet)
        XCTAssertEqual(placement.origin.x, 0)
        XCTAssertEqual(placement.tailX, 28)
        assertOnScreen(placement)
        assertTailOverPet(placement, pet)
    }

    func testPetPartlyOffTheLeftEdgeClampsTheTailToTheCap() {
        let pet = CGRect(x: -50, y: 0, width: 64, height: 64)
        let placement = place(pet)
        XCTAssertEqual(placement.origin.x, 0)
        XCTAssertEqual(placement.tailX, inset)
        assertOnScreen(placement)
        assertTailOverPet(placement, pet)
    }

    func testRightEdgeSlidesTheBubbleInAndKeepsTheTailOverThePet() {
        let pet = CGRect(x: 1376, y: 0, width: 64, height: 64)
        let placement = place(pet)
        XCTAssertEqual(placement.origin.x, 1320)
        XCTAssertEqual(placement.tailX, 84)
        assertOnScreen(placement)
        assertTailOverPet(placement, pet)
    }

    func testPetWiderThanTheBubble() {
        let pet = CGRect(x: 500, y: 0, width: 300, height: 100)
        let placement = place(pet)
        XCTAssertEqual(placement, BubbleLayout.Placement(origin: CGPoint(x: 590, y: 102), tailX: 56))
        assertOnScreen(placement)
        assertTailOverPet(placement, pet)
    }

    func testPetNearTheTopLowersTheBubble() {
        let pet = CGRect(x: 600, y: 850, width: 64, height: 40)
        let placement = place(pet)
        XCTAssertEqual(placement.origin.y, 860)
        assertOnScreen(placement)
        assertTailOverPet(placement, pet)
    }

    func testBubbleWiderThanTheScreenAlignsToItsLeft() {
        let narrow = CGRect(x: 200, y: 0, width: 100, height: 900)
        let pet = CGRect(x: 220, y: 0, width: 64, height: 64)
        let placement = place(pet, screen: narrow)
        XCTAssertEqual(placement.origin.x, 200)
        XCTAssertGreaterThanOrEqual(placement.tailX, inset)
        XCTAssertLessThanOrEqual(placement.tailX, size.width - inset - tailWidth)
    }

    func testSecondScreenWithOffsetOrigin() {
        let second = CGRect(x: 1440, y: -200, width: 1920, height: 1080)
        let pet = CGRect(x: 3300, y: -200, width: 64, height: 64)
        let placement = place(pet, screen: second)
        assertOnScreen(placement, screen: second)
        assertTailOverPet(placement, pet)
        XCTAssertEqual(placement.origin.y, -134)
    }

    func testPlacementIsOnWholePoints() {
        let pet = CGRect(x: 600.3, y: 10.6, width: 63.5, height: 64.2)
        let placement = place(pet)
        XCTAssertEqual(placement.origin.x, placement.origin.x.rounded())
        XCTAssertEqual(placement.origin.y, placement.origin.y.rounded())
        XCTAssertEqual(placement.tailX, placement.tailX.rounded())
        assertOnScreen(placement)
    }

    // MARK: - Head

    func testHeadIsTheHalfOfThePetItFaces() {
        let pet = CGRect(x: 100, y: 50, width: 80, height: 60)
        XCTAssertEqual(BubbleLayout.headArea(of: pet, facing: .right), CGRect(x: 140, y: 50, width: 40, height: 60))
        XCTAssertEqual(BubbleLayout.headArea(of: pet, facing: .left), CGRect(x: 100, y: 50, width: 40, height: 60))
    }

    func testTailPointsAtTheHeadOfAPetFacingRight() {
        let pet = CGRect(x: 600, y: 0, width: 80, height: 60)
        let placement = place(BubbleLayout.headArea(of: pet, facing: .right))
        let tailCenter = placement.origin.x + placement.tailX + tailWidth / 2
        XCTAssertEqual(tailCenter, 660, accuracy: 1)
    }

    func testEmptyPetRectIsItsOwnHead() {
        XCTAssertEqual(BubbleLayout.headArea(of: .zero, facing: .right), .zero)
    }
}

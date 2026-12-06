import XCTest
@testable import ScreenPetCore

final class SpawnLayoutTests: XCTestCase {
    func testOnePetStartsInTheMiddle() {
        XCTAssertEqual(SpawnLayout.startPositions(count: 1, minX: 0, maxX: 1000), [500])
    }

    func testTwoPetsSplitTheRangeInThirds() {
        let positions = SpawnLayout.startPositions(count: 2, minX: 100, maxX: 400)
        XCTAssertEqual(positions, [200, 300])
    }

    func testFivePetsAreDistinctAndStrictlyInside() {
        let positions = SpawnLayout.startPositions(count: 5, minX: 0, maxX: 1440)
        XCTAssertEqual(positions.count, 5)
        XCTAssertEqual(Set(positions).count, 5)
        for x in positions {
            XCTAssertGreaterThan(x, 0)
            XCTAssertLessThan(x, 1440)
        }
        XCTAssertEqual(positions, positions.sorted())
    }

    func testEveryCountUpToFiveStaysInsideAndDistinct() {
        for count in 1...5 {
            let positions = SpawnLayout.startPositions(count: count, minX: -800, maxX: 600)
            XCTAssertEqual(positions.count, count)
            XCTAssertEqual(Set(positions).count, count, "count \(count)")
            XCTAssertTrue(positions.allSatisfy { $0 > -800 && $0 < 600 }, "count \(count)")
        }
    }

    func testDegenerateRangeReturnsTheMiddle() {
        XCTAssertEqual(SpawnLayout.startPositions(count: 3, minX: 50, maxX: 50), [50, 50, 50])
        XCTAssertEqual(SpawnLayout.startPositions(count: 2, minX: 300, maxX: 100), [200, 200])
    }

    func testNonFiniteRangeFallsBackToZero() {
        XCTAssertEqual(SpawnLayout.startPositions(count: 2, minX: .nan, maxX: 100), [0, 0])
        XCTAssertEqual(SpawnLayout.startPositions(count: 1, minX: 0, maxX: .infinity), [0])
    }

    func testZeroOrNegativeCountIsEmpty() {
        XCTAssertEqual(SpawnLayout.startPositions(count: 0, minX: 0, maxX: 100), [])
        XCTAssertEqual(SpawnLayout.startPositions(count: -2, minX: 0, maxX: 100), [])
    }

    // MARK: - New pets next to running ones

    func testNewPetsWithNothingRunningUseTheEvenSpread() {
        XCTAssertEqual(SpawnLayout.positions(forNew: 2, occupied: [], minX: 100, maxX: 400), [200, 300])
    }

    func testNewPetAvoidsTheRunningOne() {
        // One pet runs in the middle; the new one takes a free slot of the two-pet spread, not the middle.
        let positions = SpawnLayout.positions(forNew: 1, occupied: [500], minX: 0, maxX: 1000)
        XCTAssertEqual(positions.count, 1)
        XCTAssertGreaterThanOrEqual(abs(positions[0] - 500), 150)
    }

    func testNewPetsTakeTheSlotsFarthestFromRunningPets() {
        // Slots for 4 pets over 0…1000: 200, 400, 600, 800. Pets run at 200 and 400.
        let positions = SpawnLayout.positions(forNew: 2, occupied: [200, 400], minX: 0, maxX: 1000)
        XCTAssertEqual(Set(positions), [600, 800])
    }

    func testNewPetsNeverStackOnRunningOnesOrEachOther() {
        let occupied: [Double] = [130, 900]
        let positions = SpawnLayout.positions(forNew: 3, occupied: occupied, minX: 0, maxX: 1200)
        XCTAssertEqual(positions.count, 3)
        XCTAssertEqual(Set(positions).count, 3)
        for x in positions {
            XCTAssertFalse(occupied.contains(x))
            XCTAssertTrue(x > 0 && x < 1200)
        }
    }

    func testNoNewPetsIsEmpty() {
        XCTAssertEqual(SpawnLayout.positions(forNew: 0, occupied: [10], minX: 0, maxX: 100), [])
    }

    func testNonFiniteOccupiedPositionsAreIgnored() {
        XCTAssertEqual(SpawnLayout.positions(forNew: 1, occupied: [.nan], minX: 0, maxX: 1000), [500])
    }
}

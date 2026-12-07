import XCTest
@testable import ScreenPetCore

final class DayPartTests: XCTestCase {
    func testEdgeHoursMapToTheRightPart() {
        let expected: [Int: DayPart] = [
            5: .night, 6: .morning, 10: .morning, 11: .day, 17: .day,
            18: .evening, 22: .evening, 23: .night, 0: .night,
        ]
        for (hour, part) in expected {
            XCTAssertEqual(DayPart(hour: hour), part, "hour \(hour)")
        }
    }

    func testEveryHourHasExactlyTheSpecifiedPart() {
        for hour in 0..<24 {
            let part: DayPart
            switch hour {
            case 6..<11: part = .morning
            case 11..<18: part = .day
            case 18..<23: part = .evening
            default: part = .night
            }
            XCTAssertEqual(DayPart(hour: hour), part, "hour \(hour)")
        }
    }

    func testOutOfRangeHoursWrap() {
        XCTAssertEqual(DayPart(hour: 24), .night)
        XCTAssertEqual(DayPart(hour: 30), .morning)
        XCTAssertEqual(DayPart(hour: -1), .night)
        XCTAssertEqual(DayPart(hour: -12), .day)
        XCTAssertEqual(DayPart(hour: 48 + 19), .evening)
        XCTAssertEqual(DayPart(hour: Int.min), DayPart(hour: Int.min % 24 + 24))
        XCTAssertEqual(DayPart(hour: Int.max), DayPart(hour: Int.max % 24))
    }

    func testLunchIsTwelveAndThirteen() {
        for hour in 0..<24 {
            XCTAssertEqual(DayPart.isLunch(hour: hour), hour == 12 || hour == 13, "hour \(hour)")
        }
        XCTAssertTrue(DayPart.isLunch(hour: 36))
        XCTAssertTrue(DayPart.isLunch(hour: -11))
        XCTAssertFalse(DayPart.isLunch(hour: 14))
    }
}

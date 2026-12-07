import XCTest
@testable import ScreenPetCore

final class PresenceRulesTests: XCTestCase {
    func testConstants() {
        XCTAssertEqual(PresenceRules.awayAfter, 300)
        XCTAssertEqual(PresenceRules.backBelow, 5)
        XCTAssertFalse(PresenceRules().isAway)
    }

    func testHysteresis() {
        var rules = PresenceRules()
        XCTAssertEqual(rules.update(idleSeconds: 299), .none)
        XCTAssertFalse(rules.isAway)
        XCTAssertEqual(rules.update(idleSeconds: 300), .wentAway)
        XCTAssertTrue(rules.isAway)
        XCTAssertEqual(rules.update(idleSeconds: 400), .none)
        XCTAssertEqual(rules.update(idleSeconds: 6), .none)
        XCTAssertTrue(rules.isAway, "6 s while away: still away")
        XCTAssertEqual(rules.update(idleSeconds: 5), .none, "back only below 5 s")
        XCTAssertEqual(rules.update(idleSeconds: 4), .cameBack)
        XCTAssertFalse(rules.isAway)
        XCTAssertEqual(rules.update(idleSeconds: 0), .none)
        XCTAssertEqual(rules.update(idleSeconds: 299.9), .none)
        XCTAssertEqual(rules.update(idleSeconds: 301), .wentAway)
    }

    /// A user typing or watching with occasional input stays present however long they work.
    func testSteadyInputNeverCountsAsAway() {
        var rules = PresenceRules()
        for second in 0..<3_600 {
            XCTAssertEqual(rules.update(idleSeconds: Double(second % 120)), .none)
        }
        XCTAssertFalse(rules.isAway)
    }

    func testInvalidInputChangesNothing() {
        for value in [-1.0, -400, .nan, .infinity, -.infinity] {
            var present = PresenceRules()
            XCTAssertEqual(present.update(idleSeconds: value), .none, "\(value)")
            XCTAssertFalse(present.isAway)

            var away = PresenceRules()
            _ = away.update(idleSeconds: 300)
            XCTAssertEqual(away.update(idleSeconds: value), .none, "\(value)")
            XCTAssertTrue(away.isAway)
        }
    }
}

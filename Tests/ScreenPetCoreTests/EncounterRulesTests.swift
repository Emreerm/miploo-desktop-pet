import XCTest
@testable import ScreenPetCore

/// Which two pets meet: close enough, both free, neither greeted lately, the pair not greeted lately.
final class EncounterRulesTests: XCTestCase {
    private func pet(_ id: String, _ minX: Double, _ maxX: Double, can: Bool = true) -> EncounterCandidate {
        EncounterCandidate(id: id, opaqueMinX: minX, opaqueMaxX: maxX, canEncounter: can)
    }

    private func names(_ pair: (left: String, right: String)?) -> [String]? {
        pair.map { [$0.left, $0.right] }
    }

    func testValues() {
        XCTAssertEqual(EncounterRules.maxGap, 24)
        XCTAssertEqual(EncounterRules.petCooldown, 60)
        XCTAssertEqual(EncounterRules.pairCooldown, 180)
    }

    func testGapOfExactly24DoesNotMeet() {
        let rules = EncounterRules()
        XCTAssertNil(rules.pair(among: [pet("a", 0, 80), pet("b", 104, 184)], now: 0, isUserAway: false))
    }

    func testGapJustUnder24Meets() {
        let rules = EncounterRules()
        let pair = rules.pair(among: [pet("a", 0, 80), pet("b", 103.9, 183.9)], now: 0, isUserAway: false)
        XCTAssertEqual(names(pair), ["a", "b"])
    }

    func testOverlapByOnePointDoesNotMeet() {
        let rules = EncounterRules()
        XCTAssertNil(rules.pair(among: [pet("a", 0, 80), pet("b", 79, 159)], now: 0, isUserAway: false))
        XCTAssertNil(rules.pair(among: [pet("b", 50, 130), pet("a", 0, 80)], now: 0, isUserAway: false))
    }

    func testTouchingPetsMeetLeftFirst() {
        let rules = EncounterRules()
        let pair = rules.pair(among: [pet("b", 80, 160), pet("a", 0, 80)], now: 0, isUserAway: false)
        XCTAssertEqual(names(pair), ["a", "b"], "gap 0 meets; the pet on the left comes first, whatever the order given")
    }

    func testNearerOverlappingPairDoesNotBlockAFartherValidPair() {
        let rules = EncounterRules()
        // a–b overlap by 30 (nearest, but skipped), b–c gap 10, a–c gap 60.
        let pets = [pet("a", 0, 80), pet("b", 50, 130), pet("c", 140, 220)]
        XCTAssertEqual(names(rules.pair(among: pets, now: 0, isUserAway: false)), ["b", "c"])
    }

    func testIneligiblePetNeverMeets() {
        let rules = EncounterRules()
        XCTAssertNil(rules.pair(among: [pet("a", 0, 80), pet("b", 90, 170, can: false)], now: 0, isUserAway: false))
        XCTAssertNil(rules.pair(among: [pet("a", 0, 80, can: false), pet("b", 90, 170)], now: 0, isUserAway: false))
    }

    func testAwayUserMeansNoEncounter() {
        let rules = EncounterRules()
        XCTAssertNil(rules.pair(among: [pet("a", 0, 80), pet("b", 90, 170)], now: 0, isUserAway: true))
    }

    func testFewerThanTwoPetsOrSameIdNeverMeet() {
        let rules = EncounterRules()
        XCTAssertNil(rules.pair(among: [], now: 0, isUserAway: false))
        XCTAssertNil(rules.pair(among: [pet("a", 0, 80)], now: 0, isUserAway: false))
        XCTAssertNil(rules.pair(among: [pet("a", 0, 80), pet("a", 10, 90)], now: 0, isUserAway: false))
    }

    func testNonFiniteAreaNeverMeets() {
        let rules = EncounterRules()
        XCTAssertNil(rules.pair(among: [pet("a", 0, .nan), pet("b", 90, 170)], now: 0, isUserAway: false))
        XCTAssertNil(rules.pair(among: [pet("a", 0, 80), pet("b", -.infinity, 170)], now: 0, isUserAway: false))
    }

    func testClosestPairWinsAmongThree() {
        let rules = EncounterRules()
        // a–b gap 20, b–c gap 5, a–c far.
        let pets = [pet("a", 0, 80), pet("b", 100, 180), pet("c", 185, 265)]
        XCTAssertEqual(names(rules.pair(among: pets, now: 0, isUserAway: false)), ["b", "c"])
    }

    func testPairDoesNotRecord() {
        let rules = EncounterRules()
        let pets = [pet("a", 0, 80), pet("b", 90, 170)]
        XCTAssertNotNil(rules.pair(among: pets, now: 0, isUserAway: false))
        XCTAssertNotNil(rules.pair(among: pets, now: 1, isUserAway: false))
    }

    func testPetCooldownIsSixtySeconds() {
        var rules = EncounterRules()
        rules.record("a", "b", now: 100)
        // a meets c: the pair a–c is new, but a greeted 59.9 s ago.
        let pets = [pet("a", 0, 80), pet("c", 90, 170)]
        XCTAssertNil(rules.pair(among: pets, now: 159.9, isUserAway: false))
        XCTAssertEqual(names(rules.pair(among: pets, now: 160, isUserAway: false)), ["a", "c"])
        let other = [pet("c", 0, 80), pet("b", 90, 170)]
        XCTAssertNil(rules.pair(among: other, now: 159.9, isUserAway: false), "b greeted too")
        XCTAssertNotNil(rules.pair(among: other, now: 160, isUserAway: false))
    }

    func testPairCooldownIs180SecondsWhicheverOrder() {
        for (first, second) in [("a", "b"), ("b", "a")] {
            var rules = EncounterRules()
            rules.record(first, second, now: 100)
            let pets = [pet("a", 0, 80), pet("b", 90, 170)]
            XCTAssertNil(rules.pair(among: pets, now: 279.9, isUserAway: false), "recorded \(first)-\(second)")
            XCTAssertEqual(names(rules.pair(among: pets, now: 280, isUserAway: false)), ["a", "b"])
            let swapped = [pet("b", 0, 80), pet("a", 90, 170)]
            XCTAssertNil(rules.pair(among: swapped, now: 279.9, isUserAway: false), "positions swapped")
            XCTAssertEqual(names(rules.pair(among: swapped, now: 280, isUserAway: false)), ["b", "a"])
        }
    }

    func testCooledDownPairGivesWayToTheNextClosest() {
        var rules = EncounterRules()
        rules.record("b", "c", now: 0)
        // Gaps: a–b 20, b–c 5, c–d 15.
        let pets = [pet("a", 0, 80), pet("b", 100, 180), pet("c", 185, 265), pet("d", 280, 360)]
        XCTAssertNil(rules.pair(among: pets, now: 30, isUserAway: false), "b and c both greeted 30 s ago")
        XCTAssertEqual(names(rules.pair(among: pets, now: 60, isUserAway: false)), ["c", "d"],
                       "b–c waits for its pair cooldown; c–d is closer than a–b")
    }

    func testKeepOnlyForgetsRemovedPets() {
        var rules = EncounterRules()
        rules.record("a", "b", now: 100)
        rules.keep(only: ["b", "c"])
        XCTAssertNotNil(rules.pair(among: [pet("a", 0, 80), pet("c", 90, 170)], now: 101, isUserAway: false),
                        "a was forgotten: no pet cooldown")
        XCTAssertNil(rules.pair(among: [pet("b", 0, 80), pet("c", 90, 170)], now: 101, isUserAway: false),
                     "b is kept and still cooling down")
        XCTAssertNotNil(rules.pair(among: [pet("a", 0, 80), pet("b", 90, 170)], now: 160, isUserAway: false),
                        "the a–b pair was forgotten with a")
    }
}

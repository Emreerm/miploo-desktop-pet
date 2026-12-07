import XCTest
@testable import ScreenPetCore

/// Lines by time of day: morning greetings only in the morning, part lines only in their part, lunch at noon.
final class SpeechDayPartTests: XCTestCase {
    private let languages = ["en-US", "tr-TR"]

    private func lines(_ event: SpeechEvent, _ language: String, hour: Int, first: Bool = false) -> [String] {
        SpeechLines.lines(for: event, language: language, hour: hour, isFirstReturnToday: first)
    }

    private func isMorningGreeting(_ line: String) -> Bool {
        let lower = line.lowercased(with: Locale(identifier: "tr"))
        return lower.contains("günaydın") || lower.contains("morning")
    }

    func testEnoughPartLines() {
        for language in languages {
            for part in DayPart.allCases {
                let ambient = SpeechLines.partAmbient(part, language: language)
                XCTAssertGreaterThanOrEqual(ambient.count, 4, "\(part) \(language)")
                XCTAssertEqual(Set(ambient).count, ambient.count, "duplicate in \(part) \(language)")
            }
            XCTAssertGreaterThanOrEqual(SpeechLines.lunchLines(language: language).count, 2, language)
            XCTAssertGreaterThanOrEqual(SpeechLines.morningWoke(language: language).count, 3, language)
            XCTAssertGreaterThanOrEqual(SpeechLines.morningWelcome(language: language).count, 3, language)
        }
    }

    /// Every hour's ambient pool is the general pool, its own part's lines, and lunch lines at 12 and 13 only.
    func testAmbientPoolHoldsOnlyItsOwnPartsLines() {
        for language in languages {
            let general = SpeechLines.lines(for: .ambient, language: language)
            let lunch = SpeechLines.lunchLines(language: language)
            for hour in 0..<24 {
                let part = DayPart(hour: hour)
                var expected = general + SpeechLines.partAmbient(part, language: language)
                if hour == 12 || hour == 13 { expected += lunch }
                let pool = lines(.ambient, language, hour: hour)
                XCTAssertEqual(Set(pool), Set(expected), "hour \(hour) \(language)")
                XCTAssertEqual(Set(pool).count, pool.count, "duplicate at hour \(hour) \(language)")
                for other in DayPart.allCases where other != part {
                    let foreign = Set(SpeechLines.partAmbient(other, language: language))
                    XCTAssertTrue(foreign.isDisjoint(with: pool), "\(other) line at hour \(hour) \(language)")
                }
                if hour != 12, hour != 13 {
                    XCTAssertTrue(Set(lunch).isDisjoint(with: pool), "lunch at hour \(hour) \(language)")
                }
            }
        }
    }

    func testPartPoolsShareNoLines() {
        for language in languages {
            var seen = Set(SpeechLines.lines(for: .ambient, language: language))
            let pools = DayPart.allCases.map { SpeechLines.partAmbient($0, language: language) }
                + [SpeechLines.lunchLines(language: language)]
            for pool in pools {
                XCTAssertTrue(seen.isDisjoint(with: pool), "\(pool) \(language)")
                seen.formUnion(pool)
            }
        }
    }

    func testMorningGreetingsOnlyInTheMorning() {
        for language in languages {
            for hour in 0..<24 {
                let morning = DayPart(hour: hour) == .morning
                for event in SpeechEvent.allCases {
                    for first in [false, true] {
                        let pool = lines(event, language, hour: hour, first: first)
                        if !morning {
                            XCTAssertFalse(pool.contains(where: isMorningGreeting),
                                           "\(event) at hour \(hour) \(language)")
                        }
                    }
                }
            }
        }
    }

    func testGeneralPoolsHaveNoMorningGreeting() {
        for language in languages {
            for event in SpeechEvent.allCases {
                XCTAssertFalse(SpeechLines.lines(for: event, language: language).contains(where: isMorningGreeting),
                               "\(event) \(language)")
            }
        }
    }

    func testWokeAddsMorningGreetingsInTheMorning() {
        for language in languages {
            let general = SpeechLines.lines(for: .woke, language: language)
            let greetings = SpeechLines.morningWoke(language: language)
            XCTAssertTrue(greetings.allSatisfy(isMorningGreeting), language)
            for hour in 0..<24 {
                let expected = DayPart(hour: hour) == .morning ? general + greetings : general
                XCTAssertEqual(Set(lines(.woke, language, hour: hour)), Set(expected), "hour \(hour) \(language)")
            }
        }
    }

    func testWelcomeBackSaysGoodMorningOnlyOnTheFirstMorningReturn() {
        for language in languages {
            let general = SpeechLines.lines(for: .welcomedBack, language: language)
            let morning = SpeechLines.morningWelcome(language: language)
            XCTAssertTrue(morning.allSatisfy(isMorningGreeting), language)
            for hour in 0..<24 {
                XCTAssertEqual(lines(.welcomedBack, language, hour: hour, first: false), general,
                               "hour \(hour) \(language)")
                let firstMorning = DayPart(hour: hour) == .morning
                XCTAssertEqual(lines(.welcomedBack, language, hour: hour, first: true),
                               firstMorning ? morning : general, "first return, hour \(hour) \(language)")
            }
        }
    }

    private func isNightWording(_ line: String) -> Bool {
        let lower = line.lowercased(with: Locale(identifier: "tr"))
        return ["gece", "akşam", "night", "evening"].contains { lower.contains($0) }
    }

    func testFallingAsleepSaysGoodNightOnlyInTheEveningAndAtNight() {
        for language in languages {
            let general = SpeechLines.lines(for: .fellAsleep, language: language)
            let night = SpeechLines.nightSleep(language: language)
            XCTAssertGreaterThanOrEqual(general.count, 3, language)
            XCTAssertGreaterThanOrEqual(night.count, 3, language)
            XCTAssertFalse(general.contains(where: isNightWording), language)
            XCTAssertTrue(Set(general).isDisjoint(with: night), language)
            for hour in 0..<24 {
                let late = [.evening, .night].contains(DayPart(hour: hour))
                let pool = lines(.fellAsleep, language, hour: hour)
                XCTAssertEqual(Set(pool), Set(late ? general + night : general), "hour \(hour) \(language)")
                XCTAssertGreaterThanOrEqual(pool.count, 3, "hour \(hour) \(language)")
                if !late { XCTAssertFalse(pool.contains(where: isNightWording), "hour \(hour) \(language)") }
            }
        }
    }

    func testNoGeneralPoolHasNightWording() {
        for language in languages {
            for event in SpeechEvent.allCases {
                XCTAssertFalse(SpeechLines.lines(for: event, language: language).contains(where: isNightWording),
                               "\(event) \(language)")
            }
        }
    }

    func testOtherEventsIgnoreTheHour() {
        for language in languages {
            for event in [SpeechEvent.petted, .pickedUp, .landed, .greeting, .greetingReply] {
                for hour in 0..<24 {
                    XCTAssertEqual(lines(event, language, hour: hour), SpeechLines.lines(for: event, language: language),
                                   "\(event) hour \(hour) \(language)")
                }
            }
        }
    }

    func testHourOutsideTheDayWraps() {
        XCTAssertEqual(lines(.ambient, "en", hour: 24 + 12), lines(.ambient, "en", hour: 12))
        XCTAssertEqual(lines(.woke, "tr", hour: -16), lines(.woke, "tr", hour: 8))
    }

    func testLanguagesDifferPerPart() {
        for part in DayPart.allCases {
            XCTAssertNotEqual(SpeechLines.partAmbient(part, language: "en"), SpeechLines.partAmbient(part, language: "tr"))
        }
        XCTAssertNotEqual(SpeechLines.lunchLines(language: "en"), SpeechLines.lunchLines(language: "tr"))
    }
}

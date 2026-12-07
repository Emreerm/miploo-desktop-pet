import XCTest
@testable import ScreenPetCore

/// The greeting deck: every eligible exchange once before any comes again, never the same twice in a row,
/// day-part exchanges only in their part, and a language or hour change does not bring one back early.
final class GreetingDeckTests: XCTestCase {
    private typealias Deck = GreetingDeck<SplitMix64>
    private let languages = ["en-US", "tr-TR"]
    private let seeds: [UInt64] = [1, 2, 3, 7, 42]
    /// One hour per day part.
    private let hours = [9, 15, 20, 2]

    private func eligibleIds(_ language: String, hour: Int) -> Set<String> {
        Set(GreetingExchange.all(language: language).filter { $0.isEligible(hour: hour) }.map(\.id))
    }

    private func draws(_ deck: inout Deck, _ count: Int, language: String, hour: Int) -> [String] {
        (0..<count).map { _ in deck.draw(language: language, hour: hour).id }
    }

    func testEachRoundDealsEveryEligibleExchangeOnce() {
        for seed in seeds {
            for language in languages {
                for hour in hours {
                    var deck = Deck(rng: SplitMix64(seed: seed))
                    let eligible = eligibleIds(language, hour: hour)
                    let dealt = draws(&deck, 2000, language: language, hour: hour)
                    for start in stride(from: 0, to: dealt.count - eligible.count + 1, by: eligible.count) {
                        let round = dealt[start..<(start + eligible.count)]
                        XCTAssertEqual(Set(round), eligible, "seed \(seed) \(language) \(hour) round at \(start)")
                    }
                }
            }
        }
    }

    func testNeverTheSameTwiceInARowAndNotAgainWithinHalfADeck() {
        for seed in seeds {
            for language in languages {
                for hour in hours {
                    var deck = Deck(rng: SplitMix64(seed: seed))
                    let window = eligibleIds(language, hour: hour).count / 2 + 1
                    let dealt = draws(&deck, 2000, language: language, hour: hour)
                    assertNoRepeat(in: dealt, window: window, "seed \(seed) \(language) \(hour)")
                }
            }
        }
    }

    /// Hours wander through the day, a few meetings at a time: day-part exchanges only in their part, and the
    /// half-deck window still holds.
    func testWanderingHoursKeepDayPartsAndTheWindow() {
        for seed in seeds {
            for language in languages {
                var deck = Deck(rng: SplitMix64(seed: seed))
                var picker = SplitMix64(seed: seed &+ 99)
                let smallest = (0..<24).map { eligibleIds(language, hour: $0).count }.min() ?? 0
                var dealt: [String] = []
                var hour = 0
                for index in 0..<2000 {
                    if index % 5 == 0 { hour = Int.random(in: 0..<24, using: &picker) }
                    let exchange = deck.draw(language: language, hour: hour)
                    XCTAssertTrue(exchange.isEligible(hour: hour), "\(exchange.id) at \(hour), seed \(seed)")
                    dealt.append(exchange.id)
                }
                assertNoRepeat(in: dealt, window: smallest / 2 + 1, "seed \(seed) \(language)")
            }
        }
    }

    /// Twenty morning meetings, then the day: the general exchanges the morning used stay used, so the day
    /// first deals everything it has not heard yet.
    func testChangingTheDayPartMidDeckDealsTheUnheardFirst() {
        for seed in seeds {
            for language in languages {
                var deck = Deck(rng: SplitMix64(seed: seed))
                let morning = Set(draws(&deck, 20, language: language, hour: 9))
                let unheard = eligibleIds(language, hour: 15).subtracting(morning)
                let day = draws(&deck, unheard.count, language: language, hour: 15)
                XCTAssertEqual(Set(day), unheard, "seed \(seed) \(language)")
                XCTAssertEqual(day.count, unheard.count, "no repeat inside, seed \(seed) \(language)")
            }
        }
    }

    /// Languages keep separate decks: interleaving them keeps each language's rounds whole.
    func testSwitchingLanguagesKeepsEachDeck() {
        for seed in seeds {
            var deck = Deck(rng: SplitMix64(seed: seed))
            var picker = SplitMix64(seed: seed &+ 7)
            var dealt: [String: [String]] = [:]
            for _ in 0..<2000 {
                let language = languages[Int.random(in: 0..<2, using: &picker)]
                dealt[language, default: []].append(deck.draw(language: language, hour: 15).id)
            }
            for language in languages {
                let eligible = eligibleIds(language, hour: 15)
                let ids = dealt[language] ?? []
                XCTAssertGreaterThan(ids.count, eligible.count * 3, language)
                for start in stride(from: 0, to: ids.count - eligible.count + 1, by: eligible.count) {
                    XCTAssertEqual(Set(ids[start..<(start + eligible.count)]), eligible, "seed \(seed) \(language)")
                }
                assertNoRepeat(in: ids, window: eligible.count / 2 + 1, "seed \(seed) \(language)")
            }
        }
    }

    func testSameSeedSameDeal() {
        var first = Deck(rng: SplitMix64(seed: 5))
        var second = Deck(rng: SplitMix64(seed: 5))
        var other = Deck(rng: SplitMix64(seed: 6))
        var a: [String] = []
        var b: [String] = []
        var c: [String] = []
        for index in 0..<300 {
            let language = languages[index % 2]
            let hour = (index / 7) % 24
            a.append(first.draw(language: language, hour: hour).id)
            b.append(second.draw(language: language, hour: hour).id)
            c.append(other.draw(language: language, hour: hour).id)
        }
        XCTAssertEqual(a, b)
        XCTAssertNotEqual(a, c, "the seed matters")
    }

    func testDealIsShuffled() {
        var orders = Set<[String]>()
        for seed in seeds {
            var deck = Deck(rng: SplitMix64(seed: seed))
            orders.insert(draws(&deck, 10, language: "en", hour: 15))
        }
        XCTAssertEqual(orders.count, seeds.count)
    }

    private func assertNoRepeat(in dealt: [String], window: Int, _ message: String,
                                file: StaticString = #filePath, line: UInt = #line) {
        var last: [String: Int] = [:]
        for (index, id) in dealt.enumerated() {
            if let previous = last[id] {
                XCTAssertGreaterThanOrEqual(index - previous, window, "\(id) at \(index), \(message)",
                                            file: file, line: line)
            }
            last[id] = index
        }
    }
}

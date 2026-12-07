import XCTest
@testable import ScreenPetCore

/// Greetings between two pets: named when the name fits and can be drawn, never truncated.
final class SpeechGreetingTests: XCTestCase {
    private let languages = ["en-US", "tr-TR"]

    private func greetings(reply: Bool, name: String?, _ language: String,
                           canDraw: (String) -> Bool = { _ in true }) -> [String] {
        SpeechLines.greetingLines(reply: reply, otherName: name, language: language, canDraw: canDraw)
    }

    func testEnoughGreetingsAndReplies() {
        for language in languages {
            for reply in [false, true] {
                let unnamed = greetings(reply: reply, name: nil, language)
                XCTAssertGreaterThanOrEqual(unnamed.count, 6, "reply \(reply) \(language)")
                XCTAssertEqual(Set(unnamed).count, unnamed.count, "duplicate, reply \(reply) \(language)")
                let named = greetings(reply: reply, name: "Bo", language)
                XCTAssertGreaterThanOrEqual(named.count, 6, "named, reply \(reply) \(language)")
                XCTAssertEqual(Set(named).count, named.count, "duplicate named, reply \(reply) \(language)")
            }
        }
    }

    func testGreetingsAndRepliesDiffer() {
        for language in languages {
            for name in [nil, "Bo"] {
                let hello = Set(greetings(reply: false, name: name, language))
                let reply = Set(greetings(reply: true, name: name, language))
                XCTAssertTrue(hello.isDisjoint(with: reply), "\(language) \(name ?? "unnamed")")
            }
        }
    }

    func testNamedLinesWhenTheNameFits() {
        for language in languages {
            for name in ["Tarçın", "Furby"] {
                for reply in [false, true] {
                    let lines = greetings(reply: reply, name: name, language)
                    XCTAssertFalse(lines.isEmpty)
                    XCTAssertTrue(lines.allSatisfy { $0.contains(name) }, "\(name) reply \(reply) \(language)")
                }
            }
        }
    }

    func testTheEventsPoolIsTheUnnamedOne() {
        for language in languages {
            XCTAssertEqual(SpeechLines.lines(for: .greeting, language: language),
                           greetings(reply: false, name: nil, language))
            XCTAssertEqual(SpeechLines.lines(for: .greetingReply, language: language),
                           greetings(reply: true, name: nil, language))
        }
    }

    func testTwentyCharacterNameGivesOnlyUnnamedLines() {
        let name = "Bartholomew Whiskers"
        XCTAssertEqual(name.count, 20)
        for language in languages {
            for reply in [false, true] {
                XCTAssertEqual(greetings(reply: reply, name: name, language), greetings(reply: reply, name: nil, language))
            }
        }
    }

    func testThirtyCharacterNameIsNeverTruncated() {
        let name = String(repeating: "Ab", count: 15)
        for language in languages {
            for reply in [false, true] {
                let lines = greetings(reply: reply, name: name, language)
                XCTAssertEqual(lines, greetings(reply: reply, name: nil, language))
                XCTAssertFalse(lines.contains { $0.contains("Ab") }, "no piece of the name")
            }
        }
    }

    func testUndrawableNameGivesOnlyUnnamedLines() {
        for language in languages {
            for reply in [false, true] {
                var asked: [String] = []
                let lines = greetings(reply: reply, name: "Bo", language) { asked.append($0); return false }
                XCTAssertEqual(lines, greetings(reply: reply, name: nil, language))
                XCTAssertEqual(asked, ["Bo"], "canDraw decides on the name")
            }
        }
    }

    func testEmptyOrBlankNameGivesOnlyUnnamedLines() {
        for language in languages {
            for name in ["", "   "] {
                XCTAssertEqual(greetings(reply: false, name: name, language), greetings(reply: false, name: nil, language))
            }
        }
    }

    func testNamesOfEveryLengthStayWithinTheLimit() {
        for language in languages {
            for reply in [false, true] {
                let unnamed = Set(greetings(reply: reply, name: nil, language))
                for length in 1...30 {
                    let name = String(repeating: "W", count: length)
                    for line in greetings(reply: reply, name: name, language) {
                        XCTAssertLessThanOrEqual(line.count, SpeechLines.maxLength, line)
                        XCTAssertTrue(unnamed.contains(line) || line.contains(name), "whole name: \(line)")
                    }
                }
            }
        }
    }

    /// A name that fits two or more named lines keeps just those; fewer than two, and the unnamed lines join.
    func testNamedLinesThatFitAndTheUnnamedWhenFewerThanTwo() {
        for language in languages {
            for reply in [false, true] {
                let unnamed = greetings(reply: reply, name: nil, language)
                for length in 1...30 {
                    let name = String(repeating: "W", count: length)
                    let lines = greetings(reply: reply, name: name, language)
                    let named = lines.filter { $0.contains(name) }
                    XCTAssertTrue(lines.allSatisfy { $0.count <= SpeechLines.maxLength })
                    if named.count >= 2 {
                        XCTAssertEqual(lines, named, "\(length) reply \(reply) \(language)")
                    } else {
                        XCTAssertEqual(lines, named + unnamed, "\(length) reply \(reply) \(language)")
                    }
                }
            }
        }
    }

    func testNineteenCharacterNameFitsOneLineAndStillSpeaksTwiceInARow() throws {
        let name = "Bartholomew Whisker"
        XCTAssertEqual(name.count, 19)
        for language in languages {
            let pool = greetings(reply: false, name: name, language)
            XCTAssertEqual(pool.filter { $0.contains(name) }.count, 1, language)
            for seed in UInt64(0)..<100 {
                var rules = SpeechRules(now: 0, rng: SplitMix64(seed: seed))
                for now in [10.0, 11] {
                    let line = rules.line(for: .greeting, now: now, language: language, hour: 12,
                                          isFirstReturnToday: false, pool: pool)
                    XCTAssertNotNil(line, "\(language) seed \(seed) at \(now)")
                }
            }
        }
    }

    func testNameIsTrimmed() {
        for language in languages {
            for reply in [false, true] {
                XCTAssertEqual(greetings(reply: reply, name: " Tarçın\n", language),
                               greetings(reply: reply, name: "Tarçın", language))
                XCTAssertEqual(greetings(reply: reply, name: " \n\t", language),
                               greetings(reply: reply, name: nil, language))
            }
        }
    }
}

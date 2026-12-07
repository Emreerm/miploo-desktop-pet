import XCTest
@testable import ScreenPetCore

/// The exchange tables: enough of them, each line fits a bubble and the font, named forms are sound.
final class GreetingExchangeTests: XCTestCase {
    private let languages = ["en-US", "tr-TR"]
    private let sampleNames = ["Tarçın", "Bo", "Furby", "Pamuk Şeker"]
    private let placeholder = GreetingExchange.namePlaceholder

    private func lines(_ exchange: GreetingExchange) -> [GreetingExchange.Line] {
        [exchange.opener, exchange.reply]
    }

    /// Every text a pet can say from the exchanges: unnamed, and named with each sample name.
    private func everyText(_ language: String) -> [String] {
        var texts: [String] = []
        for exchange in GreetingExchange.all(language: language) {
            for line in lines(exchange) {
                texts.append(line.unnamed)
                for name in sampleNames {
                    texts.append(line.text(addressing: name, canDraw: { _ in true }))
                }
            }
        }
        return texts
    }

    func testEveryTextFitsOneLineAndTheFont() throws {
        let characters = try SpeechLinesTests.fontCharacters()
        for language in languages {
            for text in everyText(language) {
                XCTAssertFalse(text.isEmpty, language)
                XCTAssertLessThanOrEqual(text.count, SpeechLines.maxLength, text)
                XCTAssertFalse(text.contains { $0.isNewline }, text)
                XCTAssertFalse(text.contains("..."), "use the one-character ellipsis: \(text)")
                XCTAssertFalse(text.contains(placeholder), text)
                for scalar in text.unicodeScalars {
                    XCTAssertTrue(characters.contains(scalar), "\(text): U+\(String(scalar.value, radix: 16))")
                }
            }
        }
    }

    func testEnoughExchangesPerLanguageAndDayPart() {
        for language in languages {
            let all = GreetingExchange.all(language: language)
            XCTAssertGreaterThanOrEqual(all.count, 40, language)
            for part in DayPart.allCases {
                let tied = all.filter { $0.dayParts == [part] }
                XCTAssertGreaterThanOrEqual(tied.count, 4, "\(part) \(language)")
            }
            XCTAssertTrue(all.allSatisfy { $0.dayParts == nil || $0.dayParts?.count == 1 }, language)
            let named = all.filter { $0.opener.named != nil || $0.reply.named != nil }
            XCTAssertGreaterThanOrEqual(named.count * 2, all.count, "half named, \(language)")
        }
    }

    /// The two-pet simulation meets about 34 times in two hours: every hour must offer more than that.
    func testEveryHourOffersMoreExchangesThanTwoHoursOfMeetings() {
        for language in languages {
            for hour in 0..<24 {
                let eligible = GreetingExchange.all(language: language).filter { $0.isEligible(hour: hour) }
                XCTAssertGreaterThanOrEqual(eligible.count, 40, "hour \(hour) \(language)")
            }
        }
    }

    func testIdsAndTextsAreUnique() {
        for language in languages {
            let all = GreetingExchange.all(language: language)
            XCTAssertEqual(Set(all.map(\.id)).count, all.count, "ids \(language)")
            let openers = all.map(\.opener.unnamed)
            XCTAssertEqual(Set(openers).count, openers.count, "openers \(language)")
            let replies = all.map(\.reply.unnamed)
            XCTAssertEqual(Set(replies).count, replies.count, "replies \(language)")
            XCTAssertTrue(Set(openers).isDisjoint(with: replies), language)
            let named = all.flatMap { [$0.opener.named, $0.reply.named] }.compactMap { $0 }
            XCTAssertEqual(Set(named).count, named.count, "named forms \(language)")
        }
    }

    /// A pet never says an exchange line it may just have said for another event, so the no-repeat rule
    /// of `SpeechRules` never swallows an exchange line.
    func testExchangeTextsDifferFromEveryOtherLine() {
        for language in languages {
            var others = Set<String>()
            for event in SpeechEvent.allCases where event != .greeting && event != .greetingReply {
                for hour in 0..<24 {
                    for first in [false, true] {
                        others.formUnion(SpeechLines.lines(for: event, language: language, hour: hour,
                                                           isFirstReturnToday: first))
                    }
                }
            }
            for text in everyText(language) {
                XCTAssertFalse(others.contains(text), "\(text) \(language)")
            }
        }
    }

    func testNamedFormsHoldTheNameOnceAndFitATypicalName() {
        for language in languages {
            for exchange in GreetingExchange.all(language: language) {
                for named in lines(exchange).compactMap(\.named) {
                    XCTAssertEqual(named.components(separatedBy: placeholder).count, 2, named)
                    for name in ["Tarçın", "Furby"] {
                        let filled = named.replacingOccurrences(of: placeholder, with: name)
                        XCTAssertLessThanOrEqual(filled.count, SpeechLines.maxLength, filled)
                    }
                }
            }
        }
    }

    /// Turkish never inflects the name: what follows it is the end, a space or punctuation, never a letter
    /// or an apostrophe.
    func testTurkishNamedFormsPutNoSuffixOnTheName() {
        let allowed: Set<Character> = [" ", ",", "!", "?", ".", "…"]
        for exchange in GreetingExchange.all(language: "tr") {
            for named in lines(exchange).compactMap(\.named) {
                guard let range = named.range(of: placeholder) else { XCTFail(named); continue }
                let after = named[range.upperBound...].first
                XCTAssertTrue(after.map { allowed.contains($0) } ?? true, named)
            }
        }
    }

    func testTurkishLinesSayPetNotHayvan() {
        for text in everyText("tr") {
            XCTAssertFalse(text.lowercased().contains("hayvan"), text)
        }
    }

    func testLanguageRuleMatchesL10n() {
        XCTAssertEqual(GreetingExchange.all(language: "TR-tr"), GreetingExchange.all(language: "tr"))
        XCTAssertEqual(GreetingExchange.all(language: "de-DE"), GreetingExchange.all(language: "en-US"))
        XCTAssertNotEqual(GreetingExchange.all(language: "tr"), GreetingExchange.all(language: "en"))
    }

    func testEligibilityFollowsTheDayParts() {
        for language in languages {
            for exchange in GreetingExchange.all(language: language) {
                for hour in 0..<24 {
                    let expected = exchange.dayParts?.contains(DayPart(hour: hour)) ?? true
                    XCTAssertEqual(exchange.isEligible(hour: hour), expected, "\(exchange.id) at \(hour)")
                }
            }
        }
    }

    /// The general pools for the greeting events are the exchanges' unnamed openers and replies.
    func testGreetingEventPoolsAreTheGeneralExchanges() {
        for language in languages {
            let general = GreetingExchange.all(language: language).filter { $0.dayParts == nil }
            XCTAssertEqual(SpeechLines.lines(for: .greeting, language: language), general.map(\.opener.unnamed))
            XCTAssertEqual(SpeechLines.lines(for: .greetingReply, language: language), general.map(\.reply.unnamed))
        }
    }
}

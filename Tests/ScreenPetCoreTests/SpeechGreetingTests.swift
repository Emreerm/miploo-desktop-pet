import XCTest
@testable import ScreenPetCore

/// Resolving an exchange for two pets: named when the name fits and can be drawn, never truncated.
final class SpeechGreetingTests: XCTestCase {
    private let languages = ["en-US", "tr-TR"]
    private let drawable: (String) -> Bool = { _ in true }

    private func exchanges() -> [GreetingExchange] {
        languages.flatMap { GreetingExchange.all(language: $0) }
    }

    func testNamedFormWhenTheNameFits() {
        let hello = line("Hello!", named: "Hello, {name}!")
        XCTAssertEqual(hello.text(addressing: "Tarçın", canDraw: drawable), "Hello, Tarçın!")
        XCTAssertEqual(hello.text(addressing: nil, canDraw: drawable), "Hello!")
        XCTAssertEqual(line("Hi!", named: nil).text(addressing: "Bo", canDraw: drawable), "Hi!", "no named form")
    }

    private func line(_ unnamed: String, named: String?) -> GreetingExchange.Line {
        GreetingExchange.Line(unnamed, named: named)
    }

    func testTwentySixCharactersFitAndTwentySevenFallBack() {
        let hello = line("Hello!", named: "Hello, {name}!")   // 8 characters around the name
        let fits = String(repeating: "W", count: 18)
        XCTAssertEqual(hello.text(addressing: fits, canDraw: drawable), "Hello, \(fits)!")
        let tooLong = String(repeating: "W", count: 19)
        XCTAssertEqual(hello.text(addressing: tooLong, canDraw: drawable), "Hello!")
    }

    func testTooLongNameIsNeverTruncated() {
        let name = String(repeating: "Ab", count: 15)
        for exchange in exchanges() {
            let texts = exchange.texts(openerAddressee: name, replyAddressee: name, canDraw: drawable)
            XCTAssertEqual(texts.opener, exchange.opener.unnamed)
            XCTAssertEqual(texts.reply, exchange.reply.unnamed)
            XCTAssertFalse(texts.opener.contains("Ab") || texts.reply.contains("Ab"), "no piece of the name")
        }
    }

    func testUndrawableNameGivesTheUnnamedForms() {
        for exchange in exchanges() {
            var asked: Set<String> = []
            let texts = exchange.texts(openerAddressee: "Bo", replyAddressee: "Bo") { asked.insert($0); return false }
            XCTAssertEqual(texts.opener, exchange.opener.unnamed)
            XCTAssertEqual(texts.reply, exchange.reply.unnamed)
            XCTAssertTrue(asked.isSubset(of: ["Bo"]), "canDraw decides on the name")
        }
    }

    func testBlankNamesGiveTheUnnamedForms() {
        for exchange in exchanges() {
            for name in [nil, "", "   ", " \n\t"] {
                let texts = exchange.texts(openerAddressee: name, replyAddressee: name, canDraw: drawable)
                XCTAssertEqual(texts.opener, exchange.opener.unnamed)
                XCTAssertEqual(texts.reply, exchange.reply.unnamed)
            }
        }
    }

    func testNameIsTrimmedAndKeepsItsInnerSpace() {
        let hello = line("Hello!", named: "Hello, {name}!")
        XCTAssertEqual(hello.text(addressing: " Tarçın\n", canDraw: drawable), "Hello, Tarçın!")
        XCTAssertEqual(hello.text(addressing: "Pamuk Şeker", canDraw: drawable), "Hello, Pamuk Şeker!")
        var asked: [String] = []
        _ = hello.text(addressing: "  Pamuk Şeker ", canDraw: { asked.append($0); return true })
        XCTAssertEqual(asked, ["Pamuk Şeker"], "canDraw sees the trimmed name")
    }

    /// Each side addresses its own listener: the opener names the right pet, the reply the left one.
    func testEachSideNamesItsOwnListener() throws {
        let exchange = try XCTUnwrap(exchanges().first { $0.opener.named != nil && $0.reply.named != nil })
        let texts = exchange.texts(openerAddressee: "Bo", replyAddressee: "Furby", canDraw: drawable)
        XCTAssertTrue(texts.opener.contains("Bo") && !texts.opener.contains("Furby"), texts.opener)
        XCTAssertTrue(texts.reply.contains("Furby") && !texts.reply.contains("Bo"), texts.reply)
    }

    func testNamesOfEveryLengthStayWithinTheLimitAndWhole() {
        for exchange in exchanges() {
            for length in 1...30 {
                let name = String(repeating: "W", count: length)
                for side in [exchange.opener, exchange.reply] {
                    let text = side.text(addressing: name, canDraw: drawable)
                    XCTAssertLessThanOrEqual(text.count, SpeechLines.maxLength, text)
                    XCTAssertTrue(text == side.unnamed || text.contains(name), "whole name: \(text)")
                }
            }
        }
    }

    func testTwentyCharacterNameGivesOnlyUnnamedForms() {
        let name = "Bartholomew Whiskers"
        XCTAssertEqual(name.count, 20)
        for exchange in exchanges() {
            let texts = exchange.texts(openerAddressee: name, replyAddressee: name, canDraw: drawable)
            XCTAssertEqual(texts.opener, exchange.opener.unnamed, exchange.id)
            XCTAssertEqual(texts.reply, exchange.reply.unnamed, exchange.id)
        }
    }
}

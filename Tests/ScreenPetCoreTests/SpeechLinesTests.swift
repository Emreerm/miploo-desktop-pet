import CoreText
import XCTest
@testable import ScreenPetCore

final class SpeechLinesTests: XCTestCase {
    private let languages = ["en-US", "tr-TR"]

    /// The bundled font's character set, read from the repo with CoreText.
    private func fontCharacters() throws -> CharacterSet {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let url = root.appendingPathComponent("Sources/ScreenPet/Resources/PixelifySans.ttf")
        let descriptors = try XCTUnwrap(
            CTFontManagerCreateFontDescriptorsFromURL(url as CFURL) as? [CTFontDescriptor], "font at \(url.path)"
        )
        let descriptor = try XCTUnwrap(descriptors.first)
        let font = CTFontCreateWithFontDescriptor(descriptor, 12, nil)
        return CTFontCopyCharacterSet(font) as CharacterSet
    }

    /// Every line any pool can give: the general pools, every hour's pools with and without a first return,
    /// and the named greetings and replies with sample names.
    private func everyLine(_ language: String) -> Set<String> {
        var lines = Set<String>()
        for event in SpeechEvent.allCases {
            lines.formUnion(SpeechLines.lines(for: event, language: language))
            for hour in 0..<24 {
                for first in [false, true] {
                    lines.formUnion(SpeechLines.lines(for: event, language: language, hour: hour,
                                                      isFirstReturnToday: first))
                }
            }
        }
        for name in ["Tarçın", "Bo", "Furby", "Pamuk Şeker"] {
            for reply in [false, true] {
                lines.formUnion(SpeechLines.greetingLines(reply: reply, otherName: name, language: language,
                                                          canDraw: { _ in true }))
            }
        }
        return lines
    }

    func testEveryLineFitsOneLineAndTheFont() throws {
        let characters = try fontCharacters()
        for language in languages {
            for line in everyLine(language) {
                XCTAssertLessThanOrEqual(line.count, SpeechLines.maxLength, "\(line)")
                XCTAssertFalse(line.isEmpty)
                XCTAssertFalse(line.contains { $0.isNewline }, "\(line)")
                XCTAssertFalse(line.contains("..."), "use the one-character ellipsis: \(line)")
                for scalar in line.unicodeScalars {
                    XCTAssertTrue(characters.contains(scalar), "\(line): U+\(String(scalar.value, radix: 16))")
                }
            }
        }
    }

    func testEveryNamedGreetingTemplateIsUsedWithAShortName() {
        for language in languages {
            for reply in [false, true] {
                let named = SpeechLines.greetingLines(reply: reply, otherName: "Bo", language: language,
                                                      canDraw: { _ in true })
                XCTAssertEqual(named.count, SpeechLines.namedGreetingCount(reply: reply, language: language),
                               "reply \(reply) \(language)")
            }
        }
    }

    func testFontCoversTurkishAndEllipsis() throws {
        let characters = try fontCharacters()
        for scalar in "çÇğĞıİöÖşŞüÜ…".unicodeScalars {
            XCTAssertTrue(characters.contains(scalar), "U+\(String(scalar.value, radix: 16))")
        }
    }

    func testEnoughLinesPerEventAndLanguage() {
        for language in languages {
            for event in SpeechEvent.allCases {
                let minimum = event == .fellAsleep ? 3 : 6
                let lines = SpeechLines.lines(for: event, language: language)
                XCTAssertGreaterThanOrEqual(lines.count, minimum, "\(event) \(language)")
                XCTAssertEqual(Set(lines).count, lines.count, "duplicate in \(event) \(language)")
            }
        }
    }

    func testTurkishLinesSayPetNotHayvan() {
        for line in everyLine("tr-TR") {
            XCTAssertFalse(line.lowercased().contains("hayvan"), line)
        }
    }

    func testLanguagesDiffer() {
        for event in SpeechEvent.allCases {
            XCTAssertNotEqual(SpeechLines.lines(for: event, language: "en-US"),
                              SpeechLines.lines(for: event, language: "tr-TR"), "\(event)")
        }
    }

    func testLanguageRuleMatchesL10n() {
        XCTAssertEqual(SpeechLines.lines(for: .woke, language: "tr"), SpeechLines.lines(for: .woke, language: "tr-TR"))
        XCTAssertEqual(SpeechLines.lines(for: .woke, language: "TR-tr"), SpeechLines.lines(for: .woke, language: "tr-TR"))
        XCTAssertEqual(SpeechLines.lines(for: .woke, language: "de-DE"), SpeechLines.lines(for: .woke, language: "en-US"))
        XCTAssertEqual(SpeechLines.lines(for: .woke, language: ""), SpeechLines.lines(for: .woke, language: "en-US"))
    }
}

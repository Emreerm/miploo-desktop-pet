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

    func testEveryLineFitsOneLineAndTheFont() throws {
        let characters = try fontCharacters()
        for language in languages {
            for event in SpeechEvent.allCases {
                for line in SpeechLines.lines(for: event, language: language) {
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
        for event in SpeechEvent.allCases {
            for line in SpeechLines.lines(for: event, language: "tr-TR") {
                XCTAssertFalse(line.lowercased().contains("hayvan"), line)
            }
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

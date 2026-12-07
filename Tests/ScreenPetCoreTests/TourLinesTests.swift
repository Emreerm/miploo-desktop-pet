import XCTest
@testable import ScreenPetCore

final class TourLinesTests: XCTestCase {
    private let languages = ["en-US", "tr-TR"]
    private let actionSteps: [TourStep] = [.petMe, .liftMe, .dropMe]

    private func line(_ step: TourStep, _ language: String) -> String {
        line(step, "Boncuk", language)
    }

    private func line(_ step: TourStep, _ name: String, _ language: String,
                      canDraw: (String) -> Bool = { _ in true }) -> String {
        TourLines.line(for: step, guideName: name, language: language, canDraw: canDraw)
    }

    func testTurkishStepLinesMatchTheSpec() {
        XCTAssertEqual(line(.hello, "tr-TR"), "Merhaba! Ben Boncuk.")
        XCTAssertEqual(line(.petMe, "tr-TR"), "Üstüme gel, sev beni!")
        XCTAssertEqual(line(.liftMe, "tr-TR"), "Şimdi tut ve kaldır!")
        XCTAssertEqual(line(.dropMe, "tr-TR"), "Bırak, düşeyim!")
        XCTAssertEqual(line(.lookUp, "tr-TR"), "Yukarıdaki patiye bak!")
        XCTAssertEqual(line(.makeYourOwn, "tr-TR"), "Hadi, kendi petini yap!")
    }

    func testEnglishStepLinesMatchTheSpec() {
        XCTAssertEqual(line(.hello, "en-US"), "Hi! I'm Boncuk.")
        XCTAssertEqual(line(.petMe, "en-US"), "Hover over me to pet me!")
        XCTAssertEqual(line(.liftMe, "en-US"), "Now grab me and lift!")
        XCTAssertEqual(line(.dropMe, "en-US"), "Let go, I'll drop!")
        XCTAssertEqual(line(.lookUp, "en-US"), "Look at the paw up top!")
        XCTAssertEqual(line(.makeYourOwn, "en-US"), "Go on, make your own pet!")
    }

    func testHelloNamesAnotherGuide() {
        XCTAssertEqual(line(.hello, "Tarçın", "tr-TR"), "Merhaba! Ben Tarçın.")
        XCTAssertEqual(line(.hello, "Tarçın", "en-US"), "Hi! I'm Tarçın.")
        XCTAssertEqual(line(.hello, "  Tarçın ", "en-US"), "Hi! I'm Tarçın.", "the name is trimmed")
    }

    func testHelloFallsBackWhenTheNameDoesNotFit() {
        let long = String(repeating: "a", count: 30)
        XCTAssertEqual(line(.hello, long, "tr-TR"), "Merhaba!")
        XCTAssertEqual(line(.hello, long, "en-US"), "Hi there!")
    }

    func testHelloFallsBackForAnUndrawableName() {
        XCTAssertEqual(line(.hello, "Boncuk", "tr-TR", canDraw: { _ in false }), "Merhaba!")
        XCTAssertEqual(line(.hello, "Boncuk", "en-US", canDraw: { _ in false }), "Hi there!")
        let drawable: (String) -> Bool = { !$0.contains("🐶") }
        XCTAssertEqual(line(.hello, "Bon🐶", "en-US", canDraw: drawable), "Hi there!")
    }

    func testHelloFallsBackForANameWithAControlCharacter() {
        for name in ["Bon\ncuk", "Bon\tcuk", "Bon\u{7}cuk", "Bon\u{2028}cuk"] {
            XCTAssertEqual(line(.hello, name, "tr-TR"), "Merhaba!", name.debugDescription)
            XCTAssertEqual(line(.hello, name, "en-US"), "Hi there!", name.debugDescription)
        }
    }

    func testHelloFallsBackForABlankName() {
        for name in ["", "   ", "\n"] {
            XCTAssertEqual(line(.hello, name, "tr-TR"), "Merhaba!")
            XCTAssertEqual(line(.hello, name, "en-US"), "Hi there!")
        }
    }

    func testEveryLineFitsOneLineAndTheFont() throws {
        let characters = try SpeechLinesTests.fontCharacters()
        for language in languages {
            var lines = TourStep.allCases.flatMap { TourLines.cheers(for: $0, language: language) }
            lines += TourStep.allCases.map { line($0, language) }
            lines += [line(.hello, "", language)]
            for line in lines {
                XCTAssertFalse(line.isEmpty)
                XCTAssertLessThanOrEqual(line.count, SpeechLines.maxLength, line)
                XCTAssertFalse(line.contains { $0.isNewline }, line)
                XCTAssertFalse(line.contains("..."), "use the one-character ellipsis: \(line)")
                for scalar in line.unicodeScalars {
                    XCTAssertTrue(characters.contains(scalar), "\(line): U+\(String(scalar.value, radix: 16))")
                }
            }
        }
    }

    func testCheersOnlyForActionSteps() {
        for language in languages {
            for step in TourStep.allCases {
                let cheers = TourLines.cheers(for: step, language: language)
                if actionSteps.contains(step) {
                    XCTAssertGreaterThanOrEqual(cheers.count, 3, "\(step) \(language)")
                    XCTAssertEqual(Set(cheers).count, cheers.count, "duplicate in \(step) \(language)")
                } else {
                    XCTAssertTrue(cheers.isEmpty, "\(step) \(language)")
                }
            }
        }
    }

    func testCheersDifferFromEverySpeechLineAndStepLine() {
        for language in languages {
            let others = existingLines(language).union(TourStep.allCases.map { line($0, language) })
            for step in actionSteps {
                for cheer in TourLines.cheers(for: step, language: language) {
                    XCTAssertFalse(others.contains(cheer), "\(cheer) is already a line")
                }
            }
            let all = actionSteps.flatMap { TourLines.cheers(for: $0, language: language) }
            XCTAssertEqual(Set(all).count, all.count, "a cheer repeats across steps in \(language)")
        }
    }

    func testLanguagesDifferAndFollowL10n() {
        for step in TourStep.allCases {
            XCTAssertNotEqual(line(step, "en-US"), line(step, "tr-TR"), "\(step)")
            XCTAssertEqual(line(step, "tr"), line(step, "tr-TR"))
            XCTAssertEqual(line(step, "de-DE"), line(step, "en-US"))
        }
        for step in actionSteps {
            XCTAssertNotEqual(TourLines.cheers(for: step, language: "en-US"),
                              TourLines.cheers(for: step, language: "tr-TR"))
        }
    }

    /// Every line a pet may say outside the tour: the event pools at every hour and every exchange, named
    /// and unnamed.
    private func existingLines(_ language: String) -> Set<String> {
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
        for exchange in GreetingExchange.all(language: language) {
            for name in [nil, "Boncuk", "Tarçın"] {
                let texts = exchange.texts(openerAddressee: name, replyAddressee: name, canDraw: { _ in true })
                lines.formUnion([texts.opener, texts.reply])
            }
        }
        return lines
    }
}

import XCTest
@testable import ScreenPetCore

final class TourTextTests: XCTestCase {
    func testEveryKeyHasEnglishAndTurkish() {
        for key in L10n.TourKey.allCases {
            let english = L10n.string(key, language: "en-US")
            let turkish = L10n.string(key, language: "tr-TR")
            XCTAssertFalse(english.isEmpty, "\(key) has no English string")
            XCTAssertFalse(turkish.isEmpty, "\(key) has no Turkish string")
            XCTAssertNotEqual(english, turkish, "\(key) is not translated")
            XCTAssertFalse(english.contains("%") || turkish.contains("%"), "\(key) has a placeholder")
        }
    }

    func testMenuItemsAndButtonsMatchTheSpec() {
        let expected: [(L10n.TourKey, String, String)] = [
            (.showTour, "Show Tour", "Tanıtım Turu"),
            (.skipTour, "Skip Tour", "Turu Atla"),
            (.copyPrompt, "Copy Prompt", "Prompt Kopyala"),
            (.stepCopy, "Copy the prompt", "Prompt’u kopyala"),
            (.stepCopyDetail, "It asks for all eight actions in one image.", "Sekiz hareketin hepsini tek görselde ister."),
            (.copied, "Copied", "Kopyalandı"),
            (.importImage, "Import…", "İçe Aktar…"),
            (.done, "Done", "Bitir"),
        ]
        for (key, english, turkish) in expected {
            XCTAssertEqual(L10n.string(key, language: "en"), english)
            XCTAssertEqual(L10n.string(key, language: "tr"), turkish)
        }
    }

    func testStepTwoSaysPhotoPasteAndFullSize() {
        let english = L10n.string(.stepMakeDetail, language: "en").lowercased()
        for word in ["chatgpt", "photo", "paste", "full size"] {
            XCTAssertTrue(english.contains(word) || L10n.string(.stepMake, language: "en").lowercased().contains(word),
                          "step 2 (English) does not mention \(word)")
        }
        let turkish = L10n.string(.stepMakeDetail, language: "tr").lowercased(with: Locale(identifier: "tr"))
        for word in ["fotoğraf", "prompt’u yapıştır", "tam boyut"] {
            XCTAssertTrue(turkish.contains(word), "step 2 (Turkish) does not mention \(word)")
        }
    }

    /// The title and the step numbers are drawn in the bundled pixel font.
    func testTitleIsDrawableInThePixelFont() throws {
        let font = try SpeechLinesTests.fontCharacters()
        for language in ["en", "tr"] {
            let title = L10n.string(.cardTitle, language: language)
            XCTAssertTrue(title.unicodeScalars.allSatisfy(font.contains), "\(language) title: \(title)")
        }
        XCTAssertTrue("123".unicodeScalars.allSatisfy(font.contains))
    }

    /// The card says "prompt" like the menu's Prompt Kopyala, with the same apostrophe as the other strings.
    func testTurkishCardUsesTheMenusTermAndApostrophe() {
        XCTAssertEqual(L10n.string(L10n.TourKey.copyPrompt, language: "tr"), "Prompt Kopyala")
        for key in L10n.TourKey.allCases {
            let text = L10n.string(key, language: "tr")
            XCTAssertFalse(text.contains("'"), "\(key) uses a straight apostrophe")
            XCTAssertFalse(text.lowercased(with: Locale(identifier: "tr")).contains("istem"), "\(key) says istem")
        }
    }

    func testTurkishLocaleSelectsTurkish() {
        XCTAssertEqual(L10n.string(.showTour, language: "tr-TR"), "Tanıtım Turu")
        XCTAssertEqual(L10n.string(.showTour, language: "de-DE"), "Show Tour")
    }
}

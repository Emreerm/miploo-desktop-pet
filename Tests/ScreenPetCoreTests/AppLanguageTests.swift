import XCTest
@testable import ScreenPetCore

final class AppLanguageTests: XCTestCase {
    private var savedChoice: AppLanguage = .system

    override func setUp() {
        super.setUp()
        savedChoice = L10n.languageChoice
    }

    /// The language is process-wide: every test that sets it puts it back, so the suite stays order-independent.
    override func tearDown() {
        L10n.setLanguage(savedChoice)
        super.tearDown()
    }

    // MARK: - Code resolution

    func testSystemUsesTheFirstSystemLanguage() {
        XCTAssertEqual(AppLanguage.system.code(systemLanguages: ["tr-TR", "en-US"]), "tr-TR")
        XCTAssertEqual(AppLanguage.system.code(systemLanguages: ["de-DE", "tr-TR"]), "de-DE")
    }

    func testSystemWithNoSystemLanguageIsEnglish() {
        XCTAssertEqual(AppLanguage.system.code(systemLanguages: []), "en")
    }

    func testExplicitChoicesIgnoreTheSystem() {
        XCTAssertEqual(AppLanguage.turkish.code(systemLanguages: ["en-US"]), "tr")
        XCTAssertEqual(AppLanguage.english.code(systemLanguages: ["tr-TR"]), "en")
        XCTAssertEqual(AppLanguage.turkish.code(systemLanguages: []), "tr")
        XCTAssertEqual(AppLanguage.english.code(systemLanguages: []), "en")
    }

    func testRawValuesAreStableForStoredPreferences() {
        XCTAssertEqual(AppLanguage.allCases, [.system, .turkish, .english])
        XCTAssertEqual(AppLanguage(rawValue: "system"), .system)
        XCTAssertEqual(AppLanguage(rawValue: "tr"), .turkish)
        XCTAssertEqual(AppLanguage(rawValue: "en"), .english)
        XCTAssertNil(AppLanguage(rawValue: "de"))
    }

    // MARK: - Display names

    func testLanguageNamesAreNotTranslated() {
        for language in ["en-US", "tr-TR"] {
            XCTAssertEqual(AppLanguage.turkish.displayName(language: language), "Türkçe")
            XCTAssertEqual(AppLanguage.english.displayName(language: language), "English")
        }
    }

    func testSystemNameIsLocalized() {
        XCTAssertEqual(AppLanguage.system.displayName(language: "en-US"), "System")
        XCTAssertEqual(AppLanguage.system.displayName(language: "tr-TR"), "Sistem")
    }

    func testLanguageMenuTitleShowsBothWordsInBothLanguages() {
        XCTAssertEqual(L10n.string(.language, language: "en-US"), "Language / Dil")
        XCTAssertEqual(L10n.string(.language, language: "tr-TR"), "Language / Dil")
    }

    // MARK: - Process-wide language

    func testStringsFollowTheChosenLanguage() {
        L10n.setLanguage(.turkish)
        XCTAssertEqual(L10n.languageChoice, .turkish)
        XCTAssertEqual(L10n.currentLanguage, "tr")
        XCTAssertEqual(L10n.string(.speechBubbles), "Konuşma Balonları")
        XCTAssertEqual(L10n.format(.importMismatch, 8, 6), "8 bulundu, 6 bekleniyordu")
        XCTAssertEqual(PetNameProblem.tooLong(max: 30).message(), "En fazla 30 karakter kullanın.")
        XCTAssertEqual(AppLanguage.system.displayName(), "Sistem")

        L10n.setLanguage(.english)
        XCTAssertEqual(L10n.currentLanguage, "en")
        XCTAssertEqual(L10n.string(.speechBubbles), "Speech Bubbles")
        XCTAssertEqual(L10n.format(.importMismatch, 8, 6), "8 found, 6 expected")
        XCTAssertEqual(PetNameProblem.tooLong(max: 30).message(), "Use at most 30 characters.")
    }

    func testSystemChoiceFollowsTheSystemAgain() {
        L10n.setLanguage(.turkish)
        L10n.setLanguage(.system)
        XCTAssertEqual(L10n.languageChoice, .system)
        XCTAssertEqual(L10n.currentLanguage, AppLanguage.system.code(systemLanguages: Locale.preferredLanguages))
        XCTAssertEqual(L10n.string(.speechBubbles),
                       L10n.string(.speechBubbles, language: Locale.preferredLanguages.first ?? "en"))
    }

    func testExplicitLanguageArgumentStillWins() {
        L10n.setLanguage(.turkish)
        XCTAssertEqual(L10n.string(.speechBubbles, language: "en-US"), "Speech Bubbles")
        L10n.setLanguage(.english)
        XCTAssertEqual(L10n.string(.speechBubbles, language: "tr-TR"), "Konuşma Balonları")
    }

    func testCurrentLanguageCanBeReadFromManyThreads() {
        L10n.setLanguage(.turkish)
        DispatchQueue.concurrentPerform(iterations: 200) { index in
            if index % 50 == 0 { L10n.setLanguage(.turkish) }
            XCTAssertEqual(L10n.currentLanguage, "tr")
        }
    }

    // MARK: - Localized text kept for later

    func testLocalizedTextRendersInTheLanguageCurrentWhenShown() {
        let notice = LocalizedText.key(.petRemovedElsewhere, .text("Rex"))
        XCTAssertEqual(notice.string(language: "en-US"), "“Rex” was deleted outside this window.")
        XCTAssertEqual(notice.string(language: "tr-TR"), "“Rex” bu pencerenin dışında silindi.")
        L10n.setLanguage(.turkish)
        XCTAssertEqual(notice.string(), "“Rex” bu pencerenin dışında silindi.")
        L10n.setLanguage(.english)
        XCTAssertEqual(notice.string(), "“Rex” was deleted outside this window.")
    }

    func testLocalizedTextFormatsNumbersAndKeepsVerbatimText() {
        XCTAssertEqual(LocalizedText.key(.importErrorRowCount, .int(7), .int(8)).string(language: "tr-TR"),
                       L10n.format(.importErrorRowCount, 7, 8, language: "tr-TR"))
        XCTAssertEqual(LocalizedText.key(.importStoredSheet).string(language: "en-US"), "Saved sheet")
        XCTAssertEqual(LocalizedText.verbatim("walk%d.png").string(language: "tr-TR"), "walk%d.png")
        XCTAssertEqual(LocalizedText.key(.importStoredSheet), LocalizedText.key(.importStoredSheet))
        XCTAssertNotEqual(LocalizedText.key(.importStoredSheet), LocalizedText.verbatim("Saved sheet"))
    }
}

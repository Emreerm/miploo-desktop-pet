import XCTest
@testable import ScreenPetCore

final class L10nTests: XCTestCase {
    func testEveryKeyHasEnglishAndTurkish() {
        for key in L10n.Key.allCases {
            XCTAssertFalse(L10n.string(key, language: "en-US").isEmpty, "\(key) has no English string")
            XCTAssertFalse(L10n.string(key, language: "tr-TR").isEmpty, "\(key) has no Turkish string")
        }
    }

    func testFallAndPettedHaveBothLanguages() {
        XCTAssertEqual(L10n.string(.actionFall, language: "en-US"), "Fall")
        XCTAssertEqual(L10n.string(.actionFall, language: "tr-TR"), "Düşme")
        XCTAssertEqual(L10n.string(.actionPetted, language: "en-US"), "Petted")
        XCTAssertEqual(L10n.string(.actionPetted, language: "tr-TR"), "Sevilme")
    }

    func testTurkishLocaleSelectsTurkish() {
        XCTAssertNotEqual(
            L10n.string(.importSpriteSheet, language: "tr-TR"),
            L10n.string(.importSpriteSheet, language: "en-US")
        )
    }

    func testFormatStringsHaveSamePlaceholdersInBothLanguages() {
        for key in L10n.Key.allCases {
            let english = L10n.string(key, language: "en-US")
            let turkish = L10n.string(key, language: "tr-TR")
            XCTAssertEqual(placeholders(in: english), placeholders(in: turkish), "\(key) placeholders differ")
        }
    }

    func testGridImportStringsInBothLanguages() {
        XCTAssertEqual(L10n.string(.copyPromptGrid, language: "en-US"), "All Actions (One Image)")
        XCTAssertEqual(L10n.string(.copyPromptGrid, language: "tr-TR"), "Tüm Hareketler (Tek Görsel)")
        XCTAssertTrue(L10n.format(.importErrorRowCount, 7, 8, language: "en-US").hasPrefix("Found 7 rows. A sheet with all actions has 8 rows; a single-action sheet has 1."))
        XCTAssertTrue(L10n.format(.importErrorRowCount, 7, 8, language: "tr-TR").hasPrefix("7 satır bulundu. Tüm hareketleri içeren bir sayfada 8 satır"))
        XCTAssertEqual(L10n.format(.importGridRowPosition, 1, 8, language: "tr-TR"), "Satır 1 / 8")
        let gridKeys: [L10n.Key] = [
            .importGridFoundRows, .importGridRowPosition, .importGridEqualSplitHint, .importGridRowFailed,
            .importGridRowSkippedHint, .importStepReview, .importGridReviewHint, .importGridKept,
            .importGridWontSave, .importGridSaved, .importGridSkipped, .importGridReasonNoBackground,
            .importGridReasonNoFrames, .importGridReasonUnreadable, .importGridReasonTooFew,
            .importGridReasonSaveFailed, .importGridKeptFromBefore,
        ]
        for key in gridKeys {
            XCTAssertNotEqual(L10n.string(key, language: "en-US"), L10n.string(key, language: "tr-TR"), "\(key)")
        }
    }

    func testKeptFromBeforeInBothLanguages() {
        XCTAssertEqual(L10n.format(.importGridKeptFromBefore, "Sleep", language: "en-US"), "Kept from before: Sleep")
        XCTAssertEqual(L10n.format(.importGridKeptFromBefore, "Uyku", language: "tr-TR"), "Önceden kalan: Uyku")
    }

    func testMismatchNoticeShowsBothCounts() {
        XCTAssertEqual(L10n.format(.importMismatch, 8, 6, language: "en-US"), "8 found, 6 expected")
        XCTAssertEqual(L10n.format(.importMismatch, 8, 6, language: "tr-TR"), "8 bulundu, 6 bekleniyordu")
    }

    func testNoBackgroundErrorNamesMagentaAndTransparent() {
        let english = L10n.string(.importErrorNoBackground, language: "en-US")
        XCTAssertTrue(english.contains("magenta"))
        XCTAssertTrue(english.contains("transparent"))
        let turkish = L10n.string(.importErrorNoBackground, language: "tr-TR")
        XCTAssertTrue(turkish.contains("macenta"))
        XCTAssertTrue(turkish.contains("saydam"))
    }

    func testTurkishUsesPetLoanword() {
        XCTAssertEqual(L10n.string(.petSize, language: "tr-TR"), "Pet Boyutu")
        XCTAssertEqual(L10n.string(.hidePet, language: "tr-TR"), "Peti Gizle")
        XCTAssertEqual(L10n.string(.showPet, language: "tr-TR"), "Peti Göster")
        XCTAssertEqual(L10n.string(.launchAtLogin, language: "tr-TR"), "Girişte Başlat")
        for key in L10n.Key.allCases {
            XCTAssertFalse(L10n.string(key, language: "tr-TR").lowercased().contains("hayvan"), "\(key)")
        }
    }

    private func placeholders(in text: String) -> [String] {
        let regex = try? NSRegularExpression(pattern: "%(\\d\\$)?[@dlf]+")
        let range = NSRange(text.startIndex..., in: text)
        return (regex?.matches(in: text, range: range) ?? []).compactMap {
            Range($0.range, in: text).map { String(text[$0]) }
        }.sorted()
    }

    func testUnknownLanguageFallsBackToEnglish() {
        for key in L10n.Key.allCases {
            XCTAssertEqual(L10n.string(key, language: "de-DE"), L10n.string(key, language: "en-US"))
        }
    }
}

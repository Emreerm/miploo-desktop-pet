import XCTest
@testable import ScreenPetCore

final class L10nTests: XCTestCase {
    func testEveryKeyHasEnglishAndTurkish() {
        for key in L10n.Key.allCases {
            XCTAssertFalse(L10n.string(key, language: "en-US").isEmpty, "\(key) has no English string")
            XCTAssertFalse(L10n.string(key, language: "tr-TR").isEmpty, "\(key) has no Turkish string")
        }
    }

    func testTurkishLocaleSelectsTurkish() {
        XCTAssertNotEqual(
            L10n.string(.importSpriteSheet, language: "tr-TR"),
            L10n.string(.importSpriteSheet, language: "en-US")
        )
    }

    func testUnknownLanguageFallsBackToEnglish() {
        for key in L10n.Key.allCases {
            XCTAssertEqual(L10n.string(key, language: "de-DE"), L10n.string(key, language: "en-US"))
        }
    }
}

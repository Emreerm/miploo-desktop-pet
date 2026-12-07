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

    func testOneImageControlInBothLanguages() {
        XCTAssertEqual(L10n.string(.importOneImageTitle, language: "en-US"), "Every action in one image")
        XCTAssertEqual(L10n.string(.importOneImageTitle, language: "tr-TR"), "Tek görselde tüm hareketler")
        XCTAssertEqual(L10n.string(.importOneImageDetail, language: "en-US"),
                       "One ChatGPT image with all eight actions, one per row.")
        XCTAssertEqual(L10n.string(.importOneImageDetail, language: "tr-TR"),
                       "Sekiz hareketin hepsi tek bir ChatGPT görselinde, her satırda bir hareket.")
        XCTAssertEqual(L10n.string(.importOneImageButton, language: "en-US"), "Import All Actions…")
        XCTAssertEqual(L10n.string(.importOneImageButton, language: "tr-TR"), "Tüm Hareketleri İçe Aktar…")
        // The control uses the empty state's wording for the one-image sheet.
        XCTAssertTrue(L10n.string(.importDropSubtitle, language: "en-US").contains("every action in one image"))
        XCTAssertTrue(L10n.string(.importDropSubtitle, language: "tr-TR").contains("tek görselde tüm hareketler"))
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

    func testSpeechBubblesMenuStringInBothLanguages() {
        XCTAssertEqual(L10n.string(.speechBubbles, language: "en-US"), "Speech Bubbles")
        XCTAssertEqual(L10n.string(.speechBubbles, language: "tr-TR"), "Konuşma Balonları")
    }

    func testMultiPetMenuStringsInBothLanguages() {
        XCTAssertEqual(L10n.string(.menuPets, language: "en-US"), "Pets")
        XCTAssertEqual(L10n.string(.menuPets, language: "tr-TR"), "Petler")
        XCTAssertEqual(L10n.string(.hideAllPets, language: "en-US"), "Hide All Pets")
        XCTAssertEqual(L10n.string(.hideAllPets, language: "tr-TR"), "Tüm Petleri Gizle")
        XCTAssertEqual(L10n.string(.showAllPets, language: "en-US"), "Show All Pets")
        XCTAssertEqual(L10n.string(.showAllPets, language: "tr-TR"), "Tüm Petleri Göster")
        XCTAssertEqual(L10n.string(.petLibraryUnreadable, language: "en-US"), "Can’t read the pet list")
        XCTAssertEqual(L10n.string(.petLibraryUnreadable, language: "tr-TR"), "Pet listesi okunamıyor")
        for key: L10n.Key in [.menuPets, .hideAllPets, .showAllPets, .petLibraryUnreadable] {
            XCTAssertFalse(L10n.string(key, language: "en-US").contains("%"), "\(key) must not be a format")
        }
    }

    func testPetStripStringsInBothLanguages() {
        XCTAssertEqual(L10n.string(.petNew, language: "en-US"), "New Pet")
        XCTAssertEqual(L10n.string(.petNew, language: "tr-TR"), "Yeni Pet")
        XCTAssertEqual(L10n.string(.petRename, language: "en-US"), "Rename")
        XCTAssertEqual(L10n.string(.petRename, language: "tr-TR"), "Yeniden Adlandır")
        XCTAssertEqual(L10n.string(.petDelete, language: "en-US"), "Delete Pet…")
        XCTAssertEqual(L10n.string(.petDelete, language: "tr-TR"), "Peti Sil…")
        XCTAssertEqual(L10n.format(.petNewLimit, 5, language: "en-US"),
                       "You can have up to 5 pets. Delete one to add another.")
        XCTAssertEqual(L10n.format(.petNewLimit, 5, language: "tr-TR"),
                       "En fazla 5 pet olabilir. Yenisini eklemek için birini silin.")
        // Followed by the pet's name, which is truncated on its own so the words stay readable.
        XCTAssertEqual(L10n.string(.importSaveTarget, language: "en-US"), "Saves to")
        XCTAssertEqual(L10n.string(.importSaveTarget, language: "tr-TR"), "Kaydedilecek pet:")
        // Name problems each have their own message.
        let nameKeys: [L10n.Key] = [.petNameEmpty, .petNameTooLong, .petNameDuplicate]
        XCTAssertEqual(Set(nameKeys.map { L10n.string($0, language: "en-US") }).count, 3)
        XCTAssertEqual(Set(nameKeys.map { L10n.string($0, language: "tr-TR") }).count, 3)
    }

    func testDeleteConfirmationNamesThePetAndTheTrash() {
        XCTAssertEqual(L10n.format(.petDeleteTitle, "Şirin", language: "en-US"), "Delete “Şirin”?")
        XCTAssertEqual(L10n.format(.petDeleteTitle, "Şirin", language: "tr-TR"), "“Şirin” silinsin mi?")
        XCTAssertTrue(L10n.string(.petDeleteDetail, language: "en-US").contains("Trash"))
        XCTAssertTrue(L10n.string(.petDeleteDetail, language: "en-US").contains("put"))
        XCTAssertTrue(L10n.string(.petDeleteDetail, language: "tr-TR").contains("Çöp Sepeti"))
        XCTAssertTrue(L10n.string(.petDeleteDetail, language: "tr-TR").contains("geri"))
        XCTAssertTrue(L10n.format(.petDeleteFailed, "Rex", language: "en-US").contains("Rex"))
    }

    func testDiscardConfirmationSaysWhatIsLost() {
        XCTAssertEqual(L10n.string(.discardConfirm, language: "en-US"), "Discard Changes")
        XCTAssertEqual(L10n.string(.discardCancel, language: "tr-TR"), "Vazgeç")
        XCTAssertTrue(L10n.format(.discardImageDetail, "Rex", language: "en-US").contains("sprite sheet"))
        XCTAssertTrue(L10n.format(.discardMarksDetail, "Rex", language: "en-US").contains("frames"))
        XCTAssertTrue(L10n.format(.discardMarksDetail, "Rex", language: "tr-TR").contains("kare"))
    }

    func testPetStripKeysDifferBetweenLanguages() {
        let keys: [L10n.Key] = [
            .petNew, .petNewLimit, .petRename, .petNameField, .petDelete, .petDeleteTitle, .petDeleteDetail,
            .petDeleteConfirm, .petDeleteFailed, .petHidden, .petHiddenHelp, .petRenameCancel, .petsEmpty, .discardScaleDetail, .petNoWalkHelp, .petNameEmpty, .petNameTooLong,
            .petNameDuplicate, .petAddFailed, .petRenameFailed, .petRemovedElsewhere, .petRemovedChangesDropped,
            .petLibraryNewer, .petLibraryLocked, .petLibraryPaused, .importSaveTarget, .importPetGone, .discardTitle,
            .discardImageDetail, .discardMarksDetail, .discardConfirm, .discardCancel,
        ]
        for key in keys {
            XCTAssertNotEqual(L10n.string(key, language: "en-US"), L10n.string(key, language: "tr-TR"), "\(key)")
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

    func testHiddenSaveBusyAndNameCharacterStringsInBothLanguages() {
        XCTAssertEqual(L10n.format(.importSavedHidden, "Kedi", language: "en-US"),
                       "Saved. “Kedi” is hidden; show it from the menu.")
        XCTAssertEqual(L10n.format(.importSavedHidden, "Kedi", language: "tr-TR"),
                       "Kaydedildi. “Kedi” gizli; menüden gösterebilirsiniz.")
        XCTAssertEqual(L10n.format(.importPetHidden, "Kedi", language: "en-US"), "“Kedi” is hidden; show it from the menu.")
        XCTAssertEqual(L10n.format(.importPetHidden, "Kedi", language: "tr-TR"), "“Kedi” gizli; menüden gösterebilirsiniz.")
        XCTAssertEqual(L10n.string(.importLibraryBusy, language: "en-US"),
                       "The pet list is busy, so nothing was saved. Try again.")
        XCTAssertEqual(L10n.string(.importLibraryBusy, language: "tr-TR"),
                       "Pet listesi meşgul, bu yüzden hiçbir şey kaydedilmedi. Yeniden deneyin.")
        for key: L10n.Key in [.importSavedHidden, .importPetHidden, .importLibraryBusy, .petNameInvalidCharacters] {
            XCTAssertNotEqual(L10n.string(key, language: "en-US"), L10n.string(key, language: "tr-TR"), "\(key)")
        }
    }
}

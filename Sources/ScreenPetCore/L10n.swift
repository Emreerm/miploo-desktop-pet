import Foundation

/// Every user-facing app string in English and Turkish. Prompts are English only and live in `Prompts`.
public enum L10n {
    public enum Key: String, CaseIterable, Sendable {
        case importSpriteSheet
        case copyPrompt
        case copyPromptHint
        case copyPromptGrid
        case fullPromptSuffix
        case petSize
        case sizeSmall, sizeMedium, sizeLarge
        case hidePet, showPet
        // Several pets: the menu's Pets section
        case menuPets, hideAllPets, showAllPets, petLibraryUnreadable
        case speechBubbles
        // The language submenu; its title names both languages, so it can be found in either
        case language, languageSystem
        case launchAtLogin
        case quit
        case actionIdle, actionSit, actionWalk, actionRun, actionStretch, actionSleep, actionFall, actionPetted
        case importPanelMessage
        case importPanelButton
        case importFailedTitle
        case importErrorUnreadable
        case importErrorNoBackground
        case importErrorNoFrames
        case importErrorSaveFailed
        // Import window
        case importWindowTitle
        case importActionLabel
        case importActionImported
        case importStepSheet
        case importStepFrames
        case importStepSize
        case importDropTitle
        case importDropSubtitle
        case importDropAccessibility
        case importChooseFile
        case importChooseAnother
        case importProcessing
        case importFoundFrames
        case importFramesHint
        case importMismatch
        case importMismatchHint
        case importFrameCount
        case importFrameLabel
        case importFrameKept
        case importFrameExcluded
        case importKeptCount
        case importNeedTwoFrames
        case importSizeHintWalk
        case importSizeHintMatch
        case importSizeHintNoWalk
        case importSizeWalkMenu
        case importScale
        case importResetScale
        case importPreviewLabel
        case importNeedsWalk
        case importSave
        case importSaved
        case importSavedNeedsWalk
        case importStoredSheet
        case importOneImageTitle
        case importOneImageDetail
        case importOneImageButton
        // Grid import: one sheet, one action per row
        case importErrorRowCount
        case importGridFoundRows
        case importGridRowPosition
        case importGridEqualSplitHint
        case importGridRowFailed
        case importGridRowSkippedHint
        case importStepReview
        case importGridReviewHint
        case importGridKept
        case importGridWontSave
        case importGridSaved
        case importGridSkipped
        case importGridKeptFromBefore
        case importGridReasonNoBackground
        case importGridReasonNoFrames
        case importGridReasonUnreadable
        case importGridReasonTooFew
        case importGridReasonSaveFailed
        // Import window: the pet strip, the save target and the discard confirmation
        case petNew, petNewLimit, petRename, petNameField, petDelete
        case petDeleteTitle, petDeleteDetail, petDeleteConfirm, petDeleteFailed
        case petHidden, petHiddenHelp, petNoWalkHelp, petRenameCancel, petsEmpty
        case petNameEmpty, petNameTooLong, petNameDuplicate, petNameInvalidCharacters
        case petAddFailed, petRenameFailed, petRemovedElsewhere, petRemovedChangesDropped
        case petLibraryNewer, petLibraryLocked, petLibraryPaused
        case importSaveTarget, importPetGone, importLibraryBusy
        // A save into a pet that is not on the desktop
        case importSavedHidden, importPetHidden
        case discardTitle, discardImageDetail, discardMarksDetail, discardScaleDetail, discardConfirm, discardCancel
    }

    /// The language every string is built in unless a `language:` argument says otherwise: the menu's choice,
    /// or the first system language while that choice is `system`. Safe to read from any thread.
    public static var currentLanguage: String {
        LanguageSetting.shared.code
    }

    /// The choice behind `currentLanguage`; `system` until the app applies its setting.
    public static var languageChoice: AppLanguage {
        LanguageSetting.shared.choice
    }

    /// Changes the language for every string built from now on, in this process.
    public static func setLanguage(_ choice: AppLanguage) {
        LanguageSetting.shared.choice = choice
    }

    /// `"tr…"` selects Turkish; anything else selects English.
    public static func string(_ key: Key, language: String = currentLanguage) -> String {
        isTurkish(language) ? turkish(key) : english(key)
    }

    /// The language rule every localized table shares: `"tr…"` is Turkish, anything else English.
    static func isTurkish(_ language: String) -> Bool {
        language.lowercased().hasPrefix("tr")
    }

    /// `string(key)` with `%d` / `%@` placeholders filled in order.
    public static func format(_ key: Key, _ arguments: CVarArg...,
                              language: String = currentLanguage) -> String {
        String(format: string(key, language: language), arguments: arguments)
    }

    private static func english(_ key: Key) -> String {
        switch key {
        case .importSpriteSheet: return "Import Sprite Sheet…"
        case .copyPrompt: return "Copy Prompt"
        case .copyPromptHint: return "Hold Option for the full prompt"
        case .copyPromptGrid: return "All Actions (One Image)"
        case .fullPromptSuffix: return "(Full Prompt)"
        case .petSize: return "Pet Size"
        case .sizeSmall: return "Small"
        case .sizeMedium: return "Medium"
        case .sizeLarge: return "Large"
        case .hidePet: return "Hide Pet"
        case .showPet: return "Show Pet"
        case .menuPets: return "Pets"
        case .hideAllPets: return "Hide All Pets"
        case .showAllPets: return "Show All Pets"
        case .petLibraryUnreadable: return "Can’t read the pet list"
        case .speechBubbles: return "Speech Bubbles"
        case .language: return "Language / Dil"
        case .languageSystem: return "System"
        case .launchAtLogin: return "Launch at Login"
        case .quit: return "Quit Screen Pet"
        case .actionIdle: return "Idle"
        case .actionSit: return "Sit"
        case .actionWalk: return "Walk"
        case .actionRun: return "Run"
        case .actionStretch: return "Stretch"
        case .actionSleep: return "Sleep"
        case .actionFall: return "Fall"
        case .actionPetted: return "Petted"
        case .importPanelMessage: return "Choose a sprite sheet with a magenta background."
        case .importPanelButton: return "Choose"
        case .importFailedTitle: return "Couldn’t import the sprite sheet"
        case .importErrorUnreadable: return "The file couldn’t be read as an image. Choose a PNG or JPEG file."
        case .importErrorNoBackground:
            return "This image has no magenta or transparent background, so the pet can’t be cut out. "
                + "Generate the sheet with the prompt from Copy Prompt in the menu, then drop it here."
        case .importErrorNoFrames: return "No frames were found in the image. Make sure the pet is on a magenta background."
        case .importErrorSaveFailed: return "The frames couldn’t be saved. Try again."
        case .importWindowTitle: return "Import Sprite Sheet"
        case .importActionLabel: return "Action"
        case .importActionImported: return "Imported"
        case .importStepSheet: return "Sprite sheet"
        case .importStepFrames: return "Check the frames"
        case .importStepSize: return "Match the size"
        case .importDropTitle: return "Drop a sprite sheet here"
        case .importDropSubtitle: return "A PNG from ChatGPT on a magenta background: one action in a row, or every action in one image."
        case .importDropAccessibility: return "Sprite sheet drop area"
        case .importChooseFile: return "Choose File…"
        case .importChooseAnother: return "Choose Another…"
        case .importProcessing: return "Removing the background and finding frames…"
        case .importFoundFrames: return "%d frames found"
        case .importFramesHint: return "Click a frame to leave it out of the animation."
        case .importMismatch: return "%d found, %d expected"
        case .importMismatchHint: return "If frames merged or broke apart, set the count to cut the sheet into equal cells."
        case .importFrameCount: return "Frames"
        case .importFrameLabel: return "Frame %d"
        case .importFrameKept: return "Included"
        case .importFrameExcluded: return "Left out"
        case .importKeptCount: return "%d of %d frames in the animation"
        case .importNeedTwoFrames: return "Keep at least 2 frames to save."
        case .importSizeHintWalk: return "Walk sets the pet’s size. Other actions are matched to it."
        case .importSizeHintMatch: return "Line the pet up with the faded walk frame behind it."
        case .importSizeHintNoWalk: return "Import Walk to compare sizes."
        case .importSizeWalkMenu: return "To make the pet bigger or smaller, use Pet Size in the menu."
        case .importScale: return "Scale"
        case .importResetScale: return "Suggested"
        case .importPreviewLabel: return "Animation preview"
        case .importNeedsWalk: return "The pet appears once Walk is imported."
        case .importSave: return "Save"
        case .importSaved: return "Saved. The pet now uses this animation."
        case .importSavedNeedsWalk: return "Saved. The pet appears once Walk is imported."
        case .importStoredSheet: return "Saved sheet"
        case .importOneImageTitle: return "Every action in one image"
        case .importOneImageDetail: return "One ChatGPT image with all eight actions, one per row."
        case .importOneImageButton: return "Import All Actions…"
        case .importErrorRowCount:
            return "Found %d rows. A sheet with all actions has %d rows; a single-action sheet has 1. "
                + "Generate the sheet with All Actions (One Image) from Copy Prompt in the menu, then drop it here."
        case .importGridFoundRows: return "%d rows found, one action per row"
        case .importGridRowPosition: return "Row %d of %d"
        case .importGridEqualSplitHint: return "The row was cut into equal cells. Leave out any frame that looks wrong."
        case .importGridRowFailed: return "This row can’t be used: %@."
        case .importGridRowSkippedHint: return "Save skips it and keeps the other actions."
        case .importStepReview: return "Review every action"
        case .importGridReviewHint: return "Each action is saved at the size it was drawn. Click one to check its frames."
        case .importGridKept: return "%d frames"
        case .importGridWontSave: return "Won’t be saved"
        case .importGridSaved: return "Saved: %@"
        case .importGridSkipped: return "Skipped: %@"
        case .importGridKeptFromBefore: return "Kept from before: %@"
        case .importGridReasonNoBackground: return "too little magenta background"
        case .importGridReasonNoFrames: return "no frames found"
        case .importGridReasonUnreadable: return "couldn’t be cut into frames"
        case .importGridReasonTooFew: return "fewer than 2 frames kept"
        case .importGridReasonSaveFailed: return "couldn’t be written"
        case .petNew: return "New Pet"
        case .petNewLimit: return "You can have up to %d pets. Delete one to add another."
        case .petRename: return "Rename"
        case .petNameField: return "Pet name"
        case .petDelete: return "Delete Pet…"
        case .petDeleteTitle: return "Delete “%@”?"
        case .petDeleteDetail: return "Its sprite sheets and frames go to the Trash. You can put them back from there."
        case .petDeleteConfirm: return "Move to Trash"
        case .petDeleteFailed: return "“%@” couldn’t be moved to the Trash. Nothing was deleted."
        case .petHidden: return "Hidden"
        case .petRenameCancel: return "Cancel Renaming"
        case .petsEmpty: return "No pets yet. Add one with New Pet."
        case .petHiddenHelp: return "Hidden on the desktop. Show it from the menu."
        case .petNoWalkHelp: return "Not on the desktop until Walk is saved."
        case .petNameEmpty: return "Enter a name."
        case .petNameTooLong: return "Use at most %d characters."
        case .petNameDuplicate: return "Another pet already has this name."
        case .petNameInvalidCharacters: return "This name has characters that can’t be used."
        case .petAddFailed: return "The new pet couldn’t be added. Try again."
        case .petRenameFailed: return "The name couldn’t be saved. Try again."
        case .petRemovedElsewhere: return "“%@” was deleted outside this window."
        case .petRemovedChangesDropped: return "“%@” was deleted outside this window. Its unsaved changes were dropped."
        case .petLibraryNewer: return "The pet list was saved by a newer version of Screen Pet"
        case .petLibraryLocked: return "The pet list is in use and can’t be opened"
        case .petLibraryPaused: return "Adding, renaming, deleting and saving are paused until it can be read."
        case .importSaveTarget: return "Saves to"
        case .importPetGone: return "This pet no longer exists, so nothing was saved."
        case .importLibraryBusy: return "The pet list is busy, so nothing was saved. Try again."
        case .importSavedHidden: return "Saved. “%@” is hidden; show it from the menu."
        case .importPetHidden: return "“%@” is hidden; show it from the menu."
        case .discardTitle: return "Discard unsaved changes?"
        case .discardImageDetail: return "The sprite sheet you loaded for “%@” hasn’t been saved. It will be lost."
        case .discardMarksDetail: return "The frames you left out or put back for “%@” haven’t been saved. These changes will be lost."
        case .discardScaleDetail: return "The scale you set for “%@” hasn’t been saved. It will be lost."
        case .discardConfirm: return "Discard Changes"
        case .discardCancel: return "Cancel"
        }
    }

    private static func turkish(_ key: Key) -> String {
        switch key {
        case .importSpriteSheet: return "Sprite Sayfası İçe Aktar…"
        case .copyPrompt: return "Prompt Kopyala"
        case .copyPromptHint: return "Tam prompt için Option tuşunu basılı tutun"
        case .copyPromptGrid: return "Tüm Hareketler (Tek Görsel)"
        case .fullPromptSuffix: return "(Tam Prompt)"
        case .petSize: return "Pet Boyutu"
        case .sizeSmall: return "Küçük"
        case .sizeMedium: return "Orta"
        case .sizeLarge: return "Büyük"
        case .hidePet: return "Peti Gizle"
        case .showPet: return "Peti Göster"
        case .menuPets: return "Petler"
        case .hideAllPets: return "Tüm Petleri Gizle"
        case .showAllPets: return "Tüm Petleri Göster"
        case .petLibraryUnreadable: return "Pet listesi okunamıyor"
        case .speechBubbles: return "Konuşma Balonları"
        case .language: return "Language / Dil"
        case .languageSystem: return "Sistem"
        case .launchAtLogin: return "Girişte Başlat"
        case .quit: return "Screen Pet’ten Çık"
        case .actionIdle: return "Bekleme"
        case .actionSit: return "Oturma"
        case .actionWalk: return "Yürüme"
        case .actionRun: return "Koşma"
        case .actionStretch: return "Esneme"
        case .actionSleep: return "Uyuma"
        case .actionFall: return "Düşme"
        case .actionPetted: return "Sevilme"
        case .importPanelMessage: return "Macenta arka planlı bir sprite sayfası seçin."
        case .importPanelButton: return "Seç"
        case .importFailedTitle: return "Sprite sayfası içe aktarılamadı"
        case .importErrorUnreadable: return "Dosya görüntü olarak okunamadı. PNG ya da JPEG bir dosya seçin."
        case .importErrorNoBackground:
            return "Bu görüntüde macenta ya da saydam arka plan yok, bu yüzden pet ayrılamıyor. "
                + "Sayfayı menüdeki Prompt Kopyala’dan aldığınız prompt ile oluşturun, sonra buraya bırakın."
        case .importErrorNoFrames: return "Görüntüde kare bulunamadı. Petin macenta arka plan üzerinde olduğundan emin olun."
        case .importErrorSaveFailed: return "Kareler kaydedilemedi. Yeniden deneyin."
        case .importWindowTitle: return "Sprite Sayfası İçe Aktar"
        case .importActionLabel: return "Hareket"
        case .importActionImported: return "İçe aktarıldı"
        case .importStepSheet: return "Sprite sayfası"
        case .importStepFrames: return "Kareleri kontrol edin"
        case .importStepSize: return "Boyutu eşleştirin"
        case .importDropTitle: return "Sprite sayfasını buraya bırakın"
        case .importDropSubtitle: return "ChatGPT’den macenta arka planlı bir PNG: tek satırda bir hareket ya da tek görselde tüm hareketler."
        case .importDropAccessibility: return "Sprite sayfası bırakma alanı"
        case .importChooseFile: return "Dosya Seç…"
        case .importChooseAnother: return "Başka Dosya Seç…"
        case .importProcessing: return "Arka plan kaldırılıyor, kareler bulunuyor…"
        case .importFoundFrames: return "%d kare bulundu"
        case .importFramesHint: return "Animasyondan çıkarmak için bir kareye tıklayın."
        case .importMismatch: return "%d bulundu, %d bekleniyordu"
        case .importMismatchHint: return "Kareler birleştiyse ya da bölündüyse, sayfayı eşit hücrelere bölmek için sayıyı ayarlayın."
        case .importFrameCount: return "Kare sayısı"
        case .importFrameLabel: return "Kare %d"
        case .importFrameKept: return "Kullanılıyor"
        case .importFrameExcluded: return "Çıkarıldı"
        case .importKeptCount: return "Animasyonda %d / %d kare"
        case .importNeedTwoFrames: return "Kaydetmek için en az 2 kare bırakın."
        case .importSizeHintWalk: return "Petin boyutunu Yürüme belirler. Diğer hareketler buna göre eşleştirilir."
        case .importSizeHintMatch: return "Peti arkadaki soluk yürüme karesiyle hizalayın."
        case .importSizeHintNoWalk: return "Boyutları karşılaştırmak için Yürüme’yi içe aktarın."
        case .importSizeWalkMenu: return "Peti büyütmek ya da küçültmek için menüdeki Pet Boyutu’nu kullanın."
        case .importScale: return "Ölçek"
        case .importResetScale: return "Önerilen"
        case .importPreviewLabel: return "Animasyon önizlemesi"
        case .importNeedsWalk: return "Pet, Yürüme içe aktarıldığında görünür."
        case .importSave: return "Kaydet"
        case .importSaved: return "Kaydedildi. Pet artık bu animasyonu kullanıyor."
        case .importSavedNeedsWalk: return "Kaydedildi. Pet, Yürüme içe aktarıldığında görünecek."
        case .importStoredSheet: return "Kayıtlı sayfa"
        case .importOneImageTitle: return "Tek görselde tüm hareketler"
        case .importOneImageDetail: return "Sekiz hareketin hepsi tek bir ChatGPT görselinde, her satırda bir hareket."
        case .importOneImageButton: return "Tüm Hareketleri İçe Aktar…"
        case .importErrorRowCount:
            return "%d satır bulundu. Tüm hareketleri içeren bir sayfada %d satır, tek hareketli bir sayfada 1 satır olur. "
                + "Sayfayı menüdeki Prompt Kopyala’dan Tüm Hareketler (Tek Görsel) ile oluşturun, sonra buraya bırakın."
        case .importGridFoundRows: return "%d satır bulundu, her satırda bir hareket"
        case .importGridRowPosition: return "Satır %d / %d"
        case .importGridEqualSplitHint: return "Satır eşit hücrelere bölündü. Yanlış görünen kareleri çıkarın."
        case .importGridRowFailed: return "Bu satır kullanılamıyor: %@."
        case .importGridRowSkippedHint: return "Kaydet bu satırı atlar, diğer hareketleri kaydeder."
        case .importStepReview: return "Tüm hareketleri gözden geçirin"
        case .importGridReviewHint: return "Her hareket çizildiği boyutta kaydedilir. Karelerini görmek için birine tıklayın."
        case .importGridKept: return "%d kare"
        case .importGridWontSave: return "Kaydedilmez"
        case .importGridSaved: return "Kaydedildi: %@"
        case .importGridSkipped: return "Atlandı: %@"
        case .importGridKeptFromBefore: return "Önceden kalan: %@"
        case .importGridReasonNoBackground: return "macenta arka plan çok az"
        case .importGridReasonNoFrames: return "kare bulunamadı"
        case .importGridReasonUnreadable: return "karelere bölünemedi"
        case .importGridReasonTooFew: return "2’den az kare kaldı"
        case .importGridReasonSaveFailed: return "yazılamadı"
        case .petNew: return "Yeni Pet"
        case .petNewLimit: return "En fazla %d pet olabilir. Yenisini eklemek için birini silin."
        case .petRename: return "Yeniden Adlandır"
        case .petNameField: return "Pet adı"
        case .petDelete: return "Peti Sil…"
        case .petDeleteTitle: return "“%@” silinsin mi?"
        case .petDeleteDetail: return "Sprite sayfaları ve kareleri Çöp Sepeti’ne taşınır. Oradan geri koyabilirsiniz."
        case .petDeleteConfirm: return "Çöp Sepeti’ne Taşı"
        case .petDeleteFailed: return "“%@” Çöp Sepeti’ne taşınamadı. Hiçbir şey silinmedi."
        case .petHidden: return "Gizli"
        case .petRenameCancel: return "Adlandırmadan Vazgeç"
        case .petsEmpty: return "Henüz pet yok. Yeni Pet ile bir tane ekleyin."
        case .petHiddenHelp: return "Masaüstünde gizli. Menüden gösterebilirsiniz."
        case .petNoWalkHelp: return "Yürüme kaydedilene kadar masaüstünde görünmez."
        case .petNameEmpty: return "Bir ad yazın."
        case .petNameTooLong: return "En fazla %d karakter kullanın."
        case .petNameDuplicate: return "Bu ad başka bir pette kullanılıyor."
        case .petNameInvalidCharacters: return "Bu adda kullanılamayan karakterler var."
        case .petAddFailed: return "Yeni pet eklenemedi. Yeniden deneyin."
        case .petRenameFailed: return "Ad kaydedilemedi. Yeniden deneyin."
        case .petRemovedElsewhere: return "“%@” bu pencerenin dışında silindi."
        case .petRemovedChangesDropped: return "“%@” bu pencerenin dışında silindi. Kaydedilmemiş değişiklikleri atıldı."
        case .petLibraryNewer: return "Pet listesi Screen Pet’in daha yeni bir sürümüyle kaydedilmiş"
        case .petLibraryLocked: return "Pet listesi kullanımda, açılamıyor"
        case .petLibraryPaused: return "Liste okunabilene kadar ekleme, adlandırma, silme ve kaydetme durduruldu."
        case .importSaveTarget: return "Kaydedilecek pet:"
        case .importPetGone: return "Bu pet artık yok, bu yüzden hiçbir şey kaydedilmedi."
        case .importLibraryBusy: return "Pet listesi meşgul, bu yüzden hiçbir şey kaydedilmedi. Yeniden deneyin."
        case .importSavedHidden: return "Kaydedildi. “%@” gizli; menüden gösterebilirsiniz."
        case .importPetHidden: return "“%@” gizli; menüden gösterebilirsiniz."
        case .discardTitle: return "Kaydedilmemiş değişiklikler atılsın mı?"
        case .discardImageDetail: return "“%@” için yüklediğiniz sprite sayfası kaydedilmedi. Atılacak."
        case .discardMarksDetail: return "“%@” için çıkardığınız ya da geri aldığınız kareler kaydedilmedi. Bu değişiklikler atılacak."
        case .discardScaleDetail: return "“%@” için ayarladığınız ölçek kaydedilmedi. Atılacak."
        case .discardConfirm: return "Değişiklikleri At"
        case .discardCancel: return "Vazgeç"
        }
    }
}

import Foundation

/// Every user-facing app string in English and Turkish. Prompts are English only and live in `Prompts`.
public enum L10n {
    public enum Key: String, CaseIterable {
        case importSpriteSheet
        case copyPrompt
        case copyPromptHint
        case fullPromptSuffix
        case petSize
        case sizeSmall, sizeMedium, sizeLarge
        case hidePet, showPet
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
    }

    /// `"tr…"` selects Turkish; anything else selects English.
    public static func string(_ key: Key, language: String = Locale.preferredLanguages.first ?? "en") -> String {
        language.lowercased().hasPrefix("tr") ? turkish(key) : english(key)
    }

    /// `string(key)` with `%d` / `%@` placeholders filled in order.
    public static func format(_ key: Key, _ arguments: CVarArg...,
                              language: String = Locale.preferredLanguages.first ?? "en") -> String {
        String(format: string(key, language: language), arguments: arguments)
    }

    private static func english(_ key: Key) -> String {
        switch key {
        case .importSpriteSheet: return "Import Sprite Sheet…"
        case .copyPrompt: return "Copy Prompt"
        case .copyPromptHint: return "Hold Option for the full prompt"
        case .fullPromptSuffix: return "(Full Prompt)"
        case .petSize: return "Pet Size"
        case .sizeSmall: return "Small"
        case .sizeMedium: return "Medium"
        case .sizeLarge: return "Large"
        case .hidePet: return "Hide Pet"
        case .showPet: return "Show Pet"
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
        case .importDropSubtitle: return "A PNG from ChatGPT: the frames in one row on a magenta background."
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
        }
    }

    private static func turkish(_ key: Key) -> String {
        switch key {
        case .importSpriteSheet: return "Sprite Sayfası İçe Aktar…"
        case .copyPrompt: return "Prompt Kopyala"
        case .copyPromptHint: return "Tam prompt için Option tuşunu basılı tutun"
        case .fullPromptSuffix: return "(Tam Prompt)"
        case .petSize: return "Pet Boyutu"
        case .sizeSmall: return "Küçük"
        case .sizeMedium: return "Orta"
        case .sizeLarge: return "Büyük"
        case .hidePet: return "Peti Gizle"
        case .showPet: return "Peti Göster"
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
        case .importDropSubtitle: return "ChatGPT’den bir PNG: kareler tek sırada, macenta arka plan üzerinde."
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
        }
    }
}

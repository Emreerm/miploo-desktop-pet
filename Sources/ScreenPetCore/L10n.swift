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
        case actionIdle, actionSit, actionWalk, actionRun, actionStretch, actionSleep
        case importPanelMessage
        case importPanelButton
        case importFailedTitle
        case importErrorUnreadable
        case importErrorNoBackground
        case importErrorNoFrames
        case importErrorSaveFailed
        case ok
    }

    /// `"tr…"` selects Turkish; anything else selects English.
    public static func string(_ key: Key, language: String = Locale.preferredLanguages.first ?? "en") -> String {
        language.lowercased().hasPrefix("tr") ? turkish(key) : english(key)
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
        case .importPanelMessage: return "Choose a walk sprite sheet with a magenta background."
        case .importPanelButton: return "Import"
        case .importFailedTitle: return "Couldn’t import the sprite sheet"
        case .importErrorUnreadable: return "The file couldn’t be read as an image."
        case .importErrorNoBackground: return "The image has no magenta (#FF00FF) background."
        case .importErrorNoFrames: return "No frames were found in the image."
        case .importErrorSaveFailed: return "The frames couldn’t be saved."
        case .ok: return "OK"
        }
    }

    private static func turkish(_ key: Key) -> String {
        switch key {
        case .importSpriteSheet: return "Sprite Sayfası İçe Aktar…"
        case .copyPrompt: return "Prompt Kopyala"
        case .copyPromptHint: return "Tam prompt için Option tuşunu basılı tutun"
        case .fullPromptSuffix: return "(Tam Prompt)"
        case .petSize: return "Hayvan Boyutu"
        case .sizeSmall: return "Küçük"
        case .sizeMedium: return "Orta"
        case .sizeLarge: return "Büyük"
        case .hidePet: return "Hayvanı Gizle"
        case .showPet: return "Hayvanı Göster"
        case .launchAtLogin: return "Oturum Açılışında Başlat"
        case .quit: return "Screen Pet’ten Çık"
        case .actionIdle: return "Bekleme"
        case .actionSit: return "Oturma"
        case .actionWalk: return "Yürüme"
        case .actionRun: return "Koşma"
        case .actionStretch: return "Esneme"
        case .actionSleep: return "Uyuma"
        case .importPanelMessage: return "Macenta arka planlı bir yürüme sprite sayfası seçin."
        case .importPanelButton: return "İçe Aktar"
        case .importFailedTitle: return "Sprite sayfası içe aktarılamadı"
        case .importErrorUnreadable: return "Dosya görüntü olarak okunamadı."
        case .importErrorNoBackground: return "Görüntüde macenta (#FF00FF) arka plan yok."
        case .importErrorNoFrames: return "Görüntüde kare bulunamadı."
        case .importErrorSaveFailed: return "Kareler kaydedilemedi."
        case .ok: return "Tamam"
        }
    }
}

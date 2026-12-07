import Foundation

/// The first-run tour's menu items and the card under the paw, in English and Turkish. Kept apart from `L10n.Key`
/// so the main table stays one readable file; looked up the same way (`L10n.string(.showTour)`).
public extension L10n {
    enum TourKey: String, CaseIterable, Sendable {
        case showTour, skipTour
        case cardTitle
        case stepCopy, stepCopyDetail, copyPrompt, copied, copyPromptHelp
        case stepMake, stepMakeDetail
        case stepImport, stepImportDetail, importImage, importHelp
        case done, doneHelp
    }

    /// `"tr…"` selects Turkish; anything else selects English.
    static func string(_ key: TourKey, language: String = currentLanguage) -> String {
        isTurkish(language) ? turkishTour(key) : englishTour(key)
    }

    private static func englishTour(_ key: TourKey) -> String {
        switch key {
        case .showTour: return "Show Tour"
        case .skipTour: return "Skip Tour"
        case .cardTitle: return "Make your own pet"
        case .stepCopy: return "Copy the prompt"
        case .stepCopyDetail: return "It asks for all eight actions in one image."
        case .copyPrompt: return "Copy Prompt"
        case .copied: return "Copied"
        case .copyPromptHelp: return "Copies the one-image prompt to the clipboard"
        case .stepMake: return "Make it in ChatGPT"
        case .stepMakeDetail: return "Attach a photo of your pet, paste the prompt, then download the image at full size."
        case .stepImport: return "Import the image"
        case .stepImportDetail: return "Screen Pet cuts it into frames for you."
        case .importImage: return "Import…"
        case .importHelp: return "Opens the import window and ends the tour"
        case .done: return "Done"
        case .doneHelp: return "Closes this card and ends the tour"
        }
    }

    private static func turkishTour(_ key: TourKey) -> String {
        switch key {
        case .showTour: return "Tanıtım Turu"
        case .skipTour: return "Turu Atla"
        case .cardTitle: return "Kendi petini yap"
        case .stepCopy: return "Prompt’u kopyala"
        case .stepCopyDetail: return "Sekiz hareketin hepsini tek görselde ister."
        case .copyPrompt: return "Prompt Kopyala"
        case .copied: return "Kopyalandı"
        case .copyPromptHelp: return "Tek görselli prompt’u panoya kopyalar"
        case .stepMake: return "ChatGPT’de üret"
        case .stepMakeDetail: return "Petinin fotoğrafını ekle, prompt’u yapıştır, çıkan görseli tam boyutta indir."
        case .stepImport: return "Görseli içe aktar"
        case .stepImportDetail: return "Screen Pet onu senin için karelere ayırır."
        case .importImage: return "İçe Aktar…"
        case .importHelp: return "İçe aktarma penceresini açar ve turu bitirir"
        case .done: return "Bitir"
        case .doneHelp: return "Bu kartı kapatır ve turu bitirir"
        }
    }
}

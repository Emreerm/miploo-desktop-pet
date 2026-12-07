import Foundation

/// The language the app shows, chosen in the menu. `system` follows the first macOS language.
public enum AppLanguage: String, CaseIterable, Sendable {
    case system
    case turkish = "tr"
    case english = "en"

    /// The language code strings are built with: the first system language for `system` ("en" when the list
    /// is empty), otherwise the choice's own code.
    public func code(systemLanguages: [String]) -> String {
        switch self {
        case .system: return systemLanguages.first ?? "en"
        case .turkish, .english: return rawValue
        }
    }

    /// The menu title. Each language is named in itself, so someone who cannot read the current language still
    /// finds their own; only `system` is translated.
    public func displayName(language: String = L10n.currentLanguage) -> String {
        switch self {
        case .system: return L10n.string(.languageSystem, language: language)
        case .turkish: return "Türkçe"
        case .english: return "English"
        }
    }
}

/// The process-wide language choice. The app sets it on the main thread; the CLI, the tests and any thread
/// read it, so access goes through a lock.
final class LanguageSetting: @unchecked Sendable {
    static let shared = LanguageSetting()

    private let lock = NSLock()
    private var storedChoice: AppLanguage = .system

    var choice: AppLanguage {
        get { lock.withLock { storedChoice } }
        set { lock.withLock { storedChoice = newValue } }
    }

    /// Resolved on every read, so `system` follows a change made in System Settings.
    var code: String {
        choice.code(systemLanguages: Locale.preferredLanguages)
    }
}

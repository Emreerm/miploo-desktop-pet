import Foundation

/// A line kept as its key and arguments rather than as finished text, so a notice stored now is shown in
/// the language current when it is drawn. `verbatim` holds text that is never translated, such as a file name.
public struct LocalizedText: Equatable, Sendable {
    public enum Argument: Equatable, Sendable {
        case int(Int)
        case text(String)
    }

    private enum Content: Equatable, Sendable {
        case key(L10n.Key, [Argument])
        case verbatim(String)
    }

    private let content: Content

    public static func key(_ key: L10n.Key, _ arguments: Argument...) -> LocalizedText {
        LocalizedText(content: .key(key, arguments))
    }

    public static func verbatim(_ text: String) -> LocalizedText {
        LocalizedText(content: .verbatim(text))
    }

    public func string(language: String = L10n.currentLanguage) -> String {
        switch content {
        case let .verbatim(text):
            return text
        case let .key(key, arguments) where arguments.isEmpty:
            return L10n.string(key, language: language)
        case let .key(key, arguments):
            let values: [CVarArg] = arguments.map { argument in
                switch argument {
                case let .int(value): return value
                case let .text(value): return value
                }
            }
            return String(format: L10n.string(key, language: language), arguments: values)
        }
    }
}

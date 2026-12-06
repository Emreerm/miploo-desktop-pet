import Foundation

/// Why a pet name cannot be used.
public enum PetNameProblem: Equatable, Sendable {
    case empty
    case tooLong(max: Int)
    /// Another pet already has this name, ignoring case.
    case duplicate
}

/// Rules for pet names: trimmed, 1...`maxLength` characters, unique ignoring case.
/// A name lives only in the index; it never becomes a path component.
public enum PetName {
    public static let maxLength = 30

    public static func normalized(_ raw: String) -> String {
        raw.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// `existing` must not contain the pet being renamed, so a pet may keep its own name in any case.
    public static func problem(_ raw: String, existing: [String]) -> PetNameProblem? {
        let name = normalized(raw)
        if name.isEmpty { return .empty }
        if name.count > maxLength { return .tooLong(max: maxLength) }
        return existing.contains { same($0, name) } ? .duplicate : nil
    }

    /// Whether two names are the same pet name: trimmed, then equal under root-locale or Turkish case
    /// folding (so "kedi" matches "KEDI" and "KEDİ", "ışık" matches "IŞIK"). Equality is Swift's, so
    /// composed and decomposed forms of a letter are the same.
    public static func same(_ first: String, _ second: String) -> Bool {
        let first = normalized(first), second = normalized(second)
        return foldingLocales.contains { locale in
            first.folding(options: .caseInsensitive, locale: locale)
                == second.folding(options: .caseInsensitive, locale: locale)
        }
    }

    private static let foldingLocales = [Locale(identifier: ""), Locale(identifier: "tr")]

    /// The first "Pet N" (N from 1) that no existing name takes, ignoring case.
    public static func firstFree(existing: [String]) -> String {
        var number = 1
        while problem("Pet \(number)", existing: existing) != nil {
            number += 1
        }
        return "Pet \(number)"
    }
}

import Foundation

/// Why a pet name cannot be used.
public enum PetNameProblem: Equatable, Sendable {
    case empty
    case tooLong(max: Int)
    /// Another pet already has this name, ignoring case.
    case duplicate
    /// A control character (other than whitespace, which becomes a space) or a bidirectional control.
    case invalidCharacters
}

/// Which pets a typed name refers to, by index into the names it was matched against.
public enum PetNameMatch: Equatable, Sendable {
    case none
    case one(Int)
    /// More than one pet matches ignoring case and none exactly; the caller must not pick one.
    case ambiguous([Int])
}

/// Rules for pet names: trimmed, inner whitespace runs made one space, 1...`maxLength` characters, no control
/// or bidirectional control characters, unique ignoring case. A name lives only in the index; it never becomes
/// a path component. Names stored before a rule existed stay usable: only new names and renames are checked.
public enum PetName {
    public static let maxLength = 30

    /// Trimmed, with every run of whitespace or line breaks (tabs, newlines included) made one space.
    public static func normalized(_ raw: String) -> String {
        raw.components(separatedBy: .whitespacesAndNewlines)
            .filter { !$0.isEmpty }
            .joined(separator: " ")
    }

    /// `existing` must not contain the pet being renamed, so a pet may keep its own name in any case.
    public static func problem(_ raw: String, existing: [String]) -> PetNameProblem? {
        let name = normalized(raw)
        if name.isEmpty { return .empty }
        if name.count > maxLength { return .tooLong(max: maxLength) }
        if name.unicodeScalars.contains(where: isForbidden) { return .invalidCharacters }
        return existing.contains { same($0, name) } ? .duplicate : nil
    }

    /// Whether two names are the same pet name: normalized, then equal under root-locale or Turkish case
    /// folding (so "kedi" matches "KEDI" and "KEDİ", "ışık" matches "IŞIK"). Equality is Swift's, so
    /// composed and decomposed forms of a letter are the same.
    public static func same(_ first: String, _ second: String) -> Bool {
        let first = normalized(first), second = normalized(second)
        return foldingLocales.contains { locale in
            first.folding(options: .caseInsensitive, locale: locale)
                == second.folding(options: .caseInsensitive, locale: locale)
        }
    }

    /// The pet `name` refers to among `names`: an exact match (after normalizing; composed and decomposed
    /// forms are equal) wins; otherwise the one name that is `same`. Several case-folded matches are ambiguous,
    /// because `same` is not transitive ("ISIK" is both "isik" and "ısık").
    public static func match(_ name: String, in names: [String]) -> PetNameMatch {
        let wanted = normalized(name)
        let exact = names.indices.filter { normalized(names[$0]) == wanted }
        if exact.count == 1 { return .one(exact[0]) }
        let folded = exact.isEmpty ? names.indices.filter { same(names[$0], wanted) } : exact
        switch folded.count {
        case 0: return .none
        case 1: return .one(folded[0])
        default: return .ambiguous(folded)
        }
    }

    private static let foldingLocales = [Locale(identifier: ""), Locale(identifier: "tr")]

    /// C0 and C1 controls, DEL, and the bidirectional marks, embeddings, overrides and isolates.
    private static func isForbidden(_ scalar: Unicode.Scalar) -> Bool {
        switch scalar.value {
        case 0x00...0x1F, 0x7F...0x9F: return true
        case 0x061C, 0x200E, 0x200F, 0x202A...0x202E, 0x2066...0x2069: return true
        default: return false
        }
    }

    /// The first "Pet N" (N from 1) that no existing name takes, ignoring case.
    public static func firstFree(existing: [String]) -> String {
        var number = 1
        while problem("Pet \(number)", existing: existing) != nil {
            number += 1
        }
        return "Pet \(number)"
    }
}

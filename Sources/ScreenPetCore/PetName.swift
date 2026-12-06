import Foundation

/// Why a pet name cannot be used.
public enum PetNameProblem: Equatable {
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
        let taken = existing.contains {
            normalized($0).compare(name, options: .caseInsensitive) == .orderedSame
        }
        return taken ? .duplicate : nil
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

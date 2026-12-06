import Foundation

/// Which pet the import window works on, and whether another can be added.
/// The window only presents these answers; it does not restate them.
public enum PetSelection {
    /// `preferred` while the library still lists it (hidden pets included), otherwise the default pet
    /// (the first in the index); nil when there are no pets.
    public static func resolve(preferred: String?, in pets: [PetRecord]) -> String? {
        if let preferred, pets.contains(where: { $0.id == preferred }) { return preferred }
        return pets.first?.id
    }

    /// True when `selected` was being worked on and the library no longer lists it, so its unsaved work
    /// must be dropped rather than saved into another pet.
    public static func wasRemoved(selected: String?, now pets: [PetRecord]) -> Bool {
        guard let selected else { return false }
        return !pets.contains { $0.id == selected }
    }

    /// The pet to select once `removed` is deleted from the window: the one that followed it, or the default
    /// pet when it was last in line; nil when no other pet is left. `before` is the list that still holds it.
    public static func afterRemoving(_ removed: String, from before: [PetRecord]) -> String? {
        let remaining = before.filter { $0.id != removed }
        guard let index = before.firstIndex(where: { $0.id == removed }), index + 1 < before.count else {
            return remaining.first?.id
        }
        return before[index + 1].id
    }

    /// The line that says why the library cannot be read: written by a newer version, locked, or unreadable.
    public static func libraryProblemKey(for error: Error) -> L10n.Key {
        switch error {
        case PetLibraryError.unsupportedVersion: return .petLibraryNewer
        case is FileLockError: return .petLibraryLocked
        default: return .petLibraryUnreadable
        }
    }

    /// What led the window to find how many pets are left.
    public enum Occasion: Equatable, Sendable {
        case windowOpened, lastPetDeletedInWindow, outsideChange
    }

    /// The window creates an empty "Pet 1" only when it opens with none or when the user deleted the last pet
    /// in it. An outside change that empties the library leaves the window empty, with New Pet.
    public static func createsFirstPet(after occasion: Occasion, petsLeft: Int) -> Bool {
        petsLeft == 0 && occasion != .outsideChange
    }

    /// Whether "New Pet" may add one more. Pets adopted from disk can push `count` past the limit.
    public static func canAdd(count: Int) -> Bool {
        count < PetLibrary.maximumPets
    }
}

extension PetNameProblem {
    public var messageKey: L10n.Key {
        switch self {
        case .empty: return .petNameEmpty
        case .tooLong: return .petNameTooLong
        case .duplicate: return .petNameDuplicate
        case .invalidCharacters: return .petNameInvalidCharacters
        }
    }

    /// One short line saying why the name cannot be used.
    public func message(language: String = Locale.preferredLanguages.first ?? "en") -> String {
        switch self {
        case .tooLong(let max): return L10n.format(messageKey, max, language: language)
        case .empty, .duplicate, .invalidCharacters: return L10n.string(messageKey, language: language)
        }
    }
}

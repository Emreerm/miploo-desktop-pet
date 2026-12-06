import Foundation

/// The pet a command-line command works on: a single pet folder with no library (`--root`), or one pet of a
/// library, found by name or as the default pet. Reads go to `store` directly; every write goes through `write`,
/// which in a library holds the library lock and first checks that the index still lists the pet.
public enum PetTarget {
    case folder(PetStore)
    case pet(PetLibrary, PetRecord)

    /// The pet named `name` (`PetName.match`: exact first, then ignoring case; several matches throw
    /// `PetLibraryError.ambiguousName`), or with no name the default pet, created when `createIfNone`.
    /// Nil when no pet has that name, or when there is no name and no pet (and none was created).
    public static func resolve(in library: PetLibrary, named name: String?, createIfNone: Bool) throws -> PetTarget? {
        let record: PetRecord?
        if let name {
            record = try library.pet(named: name)
        } else {
            record = try library.defaultPet(createIfNone: createIfNone)
        }
        return record.map { .pet(library, $0) }
    }

    /// The pet's folder. Reading through it takes no lock.
    public var store: PetStore {
        switch self {
        case .folder(let store): return store
        case .pet(let library, let record): return library.store(for: record.id)
        }
    }

    /// The library record as it was when resolved; nil for a single folder.
    public var record: PetRecord? {
        if case .pet(_, let record) = self { return record }
        return nil
    }

    /// Runs `body` on the pet's store. In a library this is `PetLibrary.writing(to:)`: under the lock, and only
    /// while the index lists the pet, otherwise it throws `PetLibraryError.unknownPet` and writes nothing, so a pet
    /// removed after it was resolved is never re-created. Do slow work (decoding, slicing, encoding) before.
    public func write<T>(_ body: (PetStore) throws -> T) throws -> T {
        switch self {
        case .folder(let store): return try body(store)
        case .pet(let library, let record): return try library.writing(to: record.id, body)
        }
    }
}

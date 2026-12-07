import Foundation

extension PetLibrary {
    /// Adds a pet named `name` only when the library, after migration and repair, has no pet at all; the check and
    /// the add are one locked index update, so a pet added meanwhile by the command line or another copy of the app
    /// is never joined by this one. Returns nil, writing nothing, when the library has a pet.
    ///
    /// `filling`, when given, writes the pet's files into an empty `PetStore` in a staging folder beside the index.
    /// The folder is then moved into place and only after that is the pet listed, so a listed pet is complete.
    /// If `filling` throws, the staging folder is removed and nothing is added. If the process ends between the move
    /// and the listing, the next read adopts the complete folder as an ordinary pet ("Pet N").
    public func addPetIfEmpty(named name: String, filling: ((PetStore) throws -> Void)? = nil) throws -> PetRecord? {
        try withLockedIndex { records -> PetRecord? in
            guard records.isEmpty else { return nil }
            if let problem = PetName.problem(name, existing: []) {
                throw PetLibraryError.invalidName(problem)
            }
            let record = PetRecord(id: newID(avoiding: records), name: PetName.normalized(name), hidden: false)
            if let filling {
                try place(record.id, filledBy: filling)
            }
            records.append(record)
            return record
        }.value
    }

    /// Fills a staging folder and moves it to the pet's folder; on any failure the staging folder is removed.
    private func place(_ id: String, filledBy filling: (PetStore) throws -> Void) throws {
        let fileManager = FileManager.default
        let staging = root.appendingPathComponent(".adding-\(UUID().uuidString)", isDirectory: true)
        do {
            try filling(PetStore(root: staging))
            try fileManager.createDirectory(at: petsFolder, withIntermediateDirectories: true)
            try Self.renameExclusively(staging, to: petFolder(id))
        } catch {
            try? fileManager.removeItem(at: staging)
            throw error
        }
    }
}

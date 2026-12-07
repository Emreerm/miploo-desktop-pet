import Foundation
import os
import ScreenPetCore

/// The pet that ships with the app ("Boncuk"), the first-run tour's guide when the library is empty.
///
/// It is a grid sheet (`sample-pet.webp`, made by `scripts/derive-sample-pet.sh`) imported the way a user's sheet
/// is: `GridSheetProcessor` cuts it and `GridImporter` prepares and saves it. The pet is added with
/// `PetLibrary.addPetIfEmpty`, which checks for an empty library and lists the pet in one locked index update, and
/// only after its actions are written into the pet's folder. So a library with a pet never gains the sample, and a
/// quit part way leaves either no Boncuk or a complete one (at worst adopted by the next read as "Pet N").
/// Once installed it is the user's like any other pet: renamed, hidden or deleted, it never comes back by itself.
enum SamplePet {
    static let name = "Boncuk"
    static let resourceName = "sample-pet.webp"

    enum InstallError: Error {
        case missingResource
        /// The library had a pet by the time the sheet was cut; nothing was added.
        case libraryNotEmpty
        /// The sheet was read but walk could not be saved; nothing was added.
        case walkNotSaved
    }

    private static let logger = Logger(subsystem: "com.emreerim.ScreenPet", category: "tour")

    /// Installs the sample pet into an empty library, off the main thread; `completion` runs on the main thread.
    static func install(into library: PetLibrary, completion: @escaping @MainActor (Result<PetRecord, Error>) -> Void) {
        let job = InstallJob(library: library, sheet: AppResources.url(resourceName), completion: completion)
        DispatchQueue.global(qos: .userInitiated).async {
            let result = Result { try job.run() }
            if case .failure(let error) = result {
                logger.error("Could not install the sample pet: \(String(describing: error), privacy: .public)")
            }
            DispatchQueue.main.async {
                MainActor.assumeIsolated { job.completion(result) }
            }
        }
    }
}

/// Hands the library and the completion to a background queue. `PetLibrary` keeps only constants and serializes
/// index changes with a file lock (see `StatusMenu`'s `LibraryHandle`); the completion runs only on the main thread.
private struct InstallJob: @unchecked Sendable {
    let library: PetLibrary
    let sheet: URL?
    let completion: @MainActor (Result<PetRecord, Error>) -> Void

    func run() throws -> PetRecord {
        guard let sheet else { throw SamplePet.InstallError.missingResource }
        // The slow cut happens before the lock is taken.
        let rows = try GridSheetProcessor.process(try RGBAImage(contentsOf: sheet), rows: PetAction.gridOrder)
        let added = try library.addPetIfEmpty(named: SamplePet.name) { store in
            let prepared = GridImporter.prepare(rows, excluded: [:], store: store)
            let outcome = GridImporter.save(rows, excluded: [:], to: store, prepared: prepared)
            guard outcome.saved.contains(.walk) else { throw SamplePet.InstallError.walkNotSaved }
        }
        guard let record = added else { throw SamplePet.InstallError.libraryNotEmpty }
        library.store(for: record.id).postChanged()
        return record
    }
}

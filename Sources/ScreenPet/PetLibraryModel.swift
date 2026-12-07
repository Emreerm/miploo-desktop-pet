import AppKit
import os
import ScreenPetCore

/// The pets as the import window sees them: the list, which one the window works on, a thumbnail per pet
/// and the one-line notices of the strip. Follows outside changes (menu, command line) through the
/// library's change notification. Decisions come from Core (`PetSelection`, `PetName`); this only applies them.
@MainActor
final class PetLibraryModel: ObservableObject {
    static let selectedPetKey = "selectedPetID"

    @Published private(set) var pets: [PetRecord] = []
    /// The pet every import, save, rename and delete in the window applies to.
    @Published private(set) var selectedID: String?
    /// First walk frame per pet id; a pet without walk has none and shows a placeholder.
    @Published private(set) var thumbnails: [String: CGImage] = [:]
    /// Set while the library cannot be read: the strip and Save are disabled until a clean read.
    @Published private(set) var libraryProblem: L10n.Key?
    /// One line about the last thing that went wrong or changed under the window (shown in the footer),
    /// drawn in the language current when shown.
    @Published var notice: LocalizedText?
    /// The name open for editing in the strip: the pet it belongs to and its own draft.
    @Published var renameSession: RenameSession?
    /// Why the open name cannot be used, shown beside the field until the draft changes.
    @Published var renameProblem: PetNameProblem?

    /// Called with the selected pet just before an outside change removes it, so its unsaved work can be
    /// dropped (never saved into another pet) and the user told.
    var onSelectedPetRemoved: ((PetRecord) -> Void)?

    private let library: PetLibrary
    private let defaults: UserDefaults
    private let logger = Logger(subsystem: "com.emreerim.ScreenPet", category: "import")
    private var fingerprints: [String: PetFingerprint] = [:]
    private var observer: NSObjectProtocol?
    /// Folder changes seen by `LibraryWatcher` (a pet put back from the Trash, a folder moved by hand).
    private var folderObserver: NSObjectProtocol?
    private var reloadScheduled = false

    init(library: PetLibrary, defaults: UserDefaults = .standard) {
        self.library = library
        self.defaults = defaults
    }

    var selectedPet: PetRecord? { pets.first { $0.id == selectedID } }
    var isLibraryReadable: Bool { libraryProblem == nil }
    var canAdd: Bool { isLibraryReadable && PetSelection.canAdd(count: pets.count) }
    var renamingID: String? { renameSession?.petID }

    func store(for id: String) -> PetStore { library.store(for: id) }

    /// The library's check that `id` still exists, held while `write` runs.
    func guardedWrite(into id: String) -> ImportModel.GuardedWrite {
        { [library] write in try library.writing(to: id) { _ in try write() } }
    }

    // MARK: - Lifecycle

    /// Reads the library as the window opens: creates "Pet 1" when there is none, then selects the pet named
    /// `preferredName` (launch argument), else the last one selected, else the default pet.
    func open(preferredName: String?) {
        startObserving()
        do {
            let records = try readPets(after: .windowOpened)
            var named: PetRecord?
            if let preferredName, case .one(let index) = PetName.match(preferredName, in: records.map(\.name)) {
                named = records[index]
            }
            apply(records, preferred: named?.id ?? defaults.string(forKey: Self.selectedPetKey))
        } catch {
            fail(error)
        }
    }

    func stop() {
        if let observer {
            DistributedNotificationCenter.default().removeObserver(observer)
        }
        if let folderObserver {
            NotificationCenter.default.removeObserver(folderObserver)
        }
        observer = nil
        folderObserver = nil
    }

    /// Re-reads the library; a selected pet that is gone falls back to the default pet. An outside change that
    /// leaves no pets leaves the window empty (with New Pet); see `PetSelection.createsFirstPet`.
    func reload(after occasion: PetSelection.Occasion = .outsideChange) {
        do {
            let records = try readPets(after: occasion)
            if PetSelection.wasRemoved(selected: selectedID, now: records), let removed = selectedPet {
                onSelectedPetRemoved?(removed)
            }
            apply(records, preferred: selectedID)
        } catch {
            fail(error)
        }
    }

    // MARK: - Changes

    /// Call `endRename(before: .selectOtherPet)` first; an open name would otherwise be left behind.
    func select(_ id: String) {
        guard pets.contains(where: { $0.id == id }), id != selectedID else { return }
        setSelection(id)
    }

    // MARK: - Rename

    /// Opens `id`'s name for editing. A launch-argument `draft` is placed in the field and checked, not saved.
    func beginRename(_ id: String, draft: String? = nil) {
        guard let pet = pets.first(where: { $0.id == id }) else { return }
        var session = RenameSession(petID: id, originalName: pet.name)
        renameProblem = nil
        if let draft {
            session.draft = draft
            renameProblem = PetName.problem(draft, existing: otherNames(than: id))
        }
        renameSession = session
    }

    func updateDraft(_ draft: String) {
        guard renameSession != nil, renameSession?.draft != draft else { return }
        renameSession?.draft = draft
        renameProblem = nil
    }

    /// Ends an open rename before `request` by the Core rule: a valid changed name is saved on the pet the field
    /// was opened for, an unchanged one just ends, an invalid one stays open with its reason. Returns false when
    /// the request must not go on. With no rename open, returns true.
    @discardableResult
    func endRename(before request: RenameSession.Request) -> Bool {
        guard let session = renameSession else { return true }
        switch session.resolve(before: request, otherNames: otherNames(than: session.petID)) {
        case .end:
            closeRename()
            return true
        case .keepOpen(let problem):
            renameProblem = problem
            return false
        case .commit(let id, let name):
            do {
                try library.rename(id, to: name)
                closeRename()
                reload()
                return true
            } catch PetLibraryError.invalidName(let problem) {
                // Another process took the name meanwhile.
                renameProblem = problem
                return false
            } catch {
                closeRename()
                failChange(error, message: .key(.petRenameFailed))
                return true
            }
        }
    }

    private func closeRename() {
        renameSession = nil
        renameProblem = nil
    }

    private func otherNames(than id: String) -> [String] {
        pets.filter { $0.id != id }.map(\.name)
    }

    /// Adds the first free "Pet N", selects it and opens its name for editing.
    func add() {
        guard canAdd else { return }
        do {
            let record = try library.addPet(named: nil)
            notice = nil
            reload()
            setSelection(record.id)
            beginRename(record.id)
        } catch {
            failChange(error, message: .key(.petAddFailed))
        }
    }

    /// Moves the pet to the Trash; the pet after it (or the default) is selected. When the Trash refuses,
    /// nothing changes and the footer says so. Deleting the last pet leaves the window on a new "Pet 1".
    func delete(_ id: String) {
        guard let record = pets.first(where: { $0.id == id }) else { return }
        let before = pets
        do {
            try library.remove(id)
        } catch PetLibraryError.trashFailed {
            notice = .key(.petDeleteFailed, .text(record.name))
            return
        } catch PetLibraryError.unknownPet {
            reload()
            return
        } catch {
            failChange(error, message: .key(.petDeleteFailed, .text(record.name)))
            return
        }
        closeRename()
        notice = nil
        // Nil when it was the only pet: the reload then creates "Pet 1" and selects it.
        setSelection(PetSelection.afterRemoving(id, from: before))
        reload(after: .lastPetDeletedInWindow)
    }

    // MARK: - Private

    private func apply(_ records: [PetRecord], preferred: String?) {
        libraryProblem = nil
        pets = records
        if let renamingID, !records.contains(where: { $0.id == renamingID }) {
            closeRename()
        }
        setSelection(PetSelection.resolve(preferred: preferred, in: records))
        refreshThumbnails()
    }

    /// The pets, after creating "Pet 1" when the Core rule says the window should.
    private func readPets(after occasion: PetSelection.Occasion) throws -> [PetRecord] {
        let records = try library.pets()
        guard PetSelection.createsFirstPet(after: occasion, petsLeft: records.count) else { return records }
        _ = try library.defaultPet(createIfNone: true)
        return try library.pets()
    }

    private func setSelection(_ id: String?) {
        if selectedID != id {
            selectedID = id
        }
        if let id {
            defaults.set(id, forKey: Self.selectedPetKey)
        }
    }

    /// A library that cannot be read keeps what is on screen and disables the strip and Save.
    private func fail(_ error: Error) {
        logger.error("Could not read the pet library: \(String(describing: error), privacy: .public)")
        libraryProblem = PetSelection.libraryProblemKey(for: error)
        closeRename()
    }

    /// A change that failed: a library-level problem disables the strip, anything else is one line.
    private func failChange(_ error: Error, message: LocalizedText) {
        switch error {
        case PetLibraryError.unsupportedVersion, is FileLockError: fail(error)
        default:
            logger.error("Pet change failed: \(String(describing: error), privacy: .public)")
            notice = message
            reload()
        }
    }

    /// The library's change notification and the folder watcher's both lead to the same coalesced reload.
    private func startObserving() {
        guard observer == nil else { return }
        observer = DistributedNotificationCenter.default().addObserver(
            forName: Notification.Name(PetStore.changedNotification), object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.scheduleReload() }
        }
        folderObserver = NotificationCenter.default.addObserver(
            forName: LibraryWatcher.changedNotification, object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.scheduleReload() }
        }
    }

    /// One reload per run-loop turn, however many notifications arrive.
    private func scheduleReload() {
        guard !reloadScheduled else { return }
        reloadScheduled = true
        DispatchQueue.main.async { [weak self] in
            MainActor.assumeIsolated {
                guard let self else { return }
                self.reloadScheduled = false
                guard self.observer != nil else { return }
                self.reload()
            }
        }
    }

    /// Decodes the first walk frame of each pet whose folder changed, off the main thread.
    private func refreshThumbnails() {
        let ids = Set(pets.map(\.id))
        thumbnails = thumbnails.filter { ids.contains($0.key) }
        fingerprints = fingerprints.filter { ids.contains($0.key) }
        for pet in pets {
            let store = library.store(for: pet.id)
            let fingerprint = store.fingerprint()
            guard fingerprint.changed(since: fingerprints[pet.id]) else { continue }
            fingerprints[pet.id] = fingerprint
            let id = pet.id
            let handle = StoreHandle(store: store)
            Task { [weak self] in
                let frame = await Task.detached(priority: .utility) { () -> RGBAImage? in
                    guard let frame = try? handle.store.loadFirstFrame(.walk) else { return nil }
                    return frame.opaqueBounds().map { frame.cropped(to: $0) } ?? frame
                }.value
                guard let self, self.fingerprints[id] == fingerprint else { return }
                self.thumbnails[id] = frame?.makeCGImage()
            }
        }
    }
}

/// Hands a `PetStore` to a background task. It keeps only its root URL and `FileManager.default`,
/// and reading frames does not change it.
private struct StoreHandle: @unchecked Sendable {
    let store: PetStore
}

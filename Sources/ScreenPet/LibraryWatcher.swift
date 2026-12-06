import Foundation

/// Watches the pet library folder and its `pets/` folder for entries added, removed or renamed by anyone (Finder's
/// Put Back, a folder moved by hand, another program) and posts `changedNotification` once things settle.
///
/// Uses one vnode source per watched folder (`O_EVTONLY`, no polling): nothing runs while nothing changes.
/// While the library folder does not exist yet, its nearest existing parent is watched instead; after every
/// change the sources are set up again, so a library or `pets/` folder that appears, disappears or is replaced is
/// followed. Changes inside a pet's own folder (frames, `pet.json`) are not watched here; the library's change
/// notification covers saves.
@MainActor
final class LibraryWatcher {
    /// Posted on `NotificationCenter.default` on the main thread after the folders changed.
    static let changedNotification = Notification.Name("com.emreerim.ScreenPet.libraryFolderChanged")
    /// Bursts (a move, a migration with its index write) are reported once, this long after the last event.
    private static let settleDelay: TimeInterval = 0.3

    private let root: URL
    private var sources: [DispatchSourceFileSystemObject] = []
    private var pending: DispatchWorkItem?

    init(root: URL) {
        self.root = root.standardizedFileURL
    }

    func start() {
        watchFolders()
    }

    func stop() {
        pending?.cancel()
        pending = nil
        cancelSources()
    }

    // MARK: - Private

    private var petsFolder: URL { root.appendingPathComponent("pets", isDirectory: true) }

    private func watchFolders() {
        cancelSources()
        let target = Self.nearestExistingFolder(from: root)
        watch(target)
        if target == root, Self.isFolder(petsFolder) {
            watch(petsFolder)
        }
    }

    private func watch(_ folder: URL) {
        let fd = open(folder.path, O_EVTONLY | O_CLOEXEC)
        guard fd >= 0 else { return }
        let source = DispatchSource.makeFileSystemObjectSource(
            fileDescriptor: fd, eventMask: [.write, .delete, .rename, .link, .revoke], queue: .main
        )
        source.setEventHandler { [weak self] in
            MainActor.assumeIsolated { self?.folderChanged() }
        }
        source.setCancelHandler { close(fd) }
        source.resume()
        sources.append(source)
    }

    private func folderChanged() {
        pending?.cancel()
        let work = DispatchWorkItem { [weak self] in
            MainActor.assumeIsolated {
                guard let self else { return }
                self.pending = nil
                self.watchFolders()
                NotificationCenter.default.post(name: Self.changedNotification, object: self)
            }
        }
        pending = work
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.settleDelay, execute: work)
    }

    private func cancelSources() {
        for source in sources {
            source.cancel()
        }
        sources.removeAll()
    }

    private static func isFolder(_ url: URL) -> Bool {
        var isDirectory: ObjCBool = false
        return FileManager.default.fileExists(atPath: url.path, isDirectory: &isDirectory) && isDirectory.boolValue
    }

    /// `url` when it is a folder, else its closest existing parent folder ("/" at worst).
    private static func nearestExistingFolder(from url: URL) -> URL {
        var current = url
        while !isFolder(current), current.path != "/" {
            current = current.deletingLastPathComponent()
        }
        return current
    }
}

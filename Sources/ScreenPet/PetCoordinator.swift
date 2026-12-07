import AppKit
import os
import ScreenPetCore

/// Runs one `PetController` per shown pet. A pet is shown when the library lists it as not hidden and
/// "Hide All Pets" is off; every other pet has no controller, so no window and no ticks. All shown pets are
/// stepped by one shared 30 Hz `PetTicker`, which has no timer while no pet is ticking.
///
/// Re-reads the library when "Hide All Pets" flips, after change notifications and after `LibraryWatcher` sees
/// the library folders change (a pet put back from the Trash), once per run-loop turn however many arrive: starts
/// controllers for newly shown pets, stops and drops the ones for removed or hidden pets and leaves the rest
/// running (each reloads its sprites only when its own folder changed).
/// A pet shown again comes back where it was this session; a pet not seen yet takes a spawn position.
/// A library that cannot be read shows no pets until a later notification.
@MainActor
final class PetCoordinator {
    private let library: PetLibrary
    private let settings = Settings.shared
    private let logger = Logger(subsystem: "com.emreerim.ScreenPet", category: "pets")
    /// Launch-argument reactions, given to the default pet's controller on the first listing only.
    private var pendingDemo: PetDemo
    private var controllers: [String: PetController] = [:]
    private let ticker = PetTicker()
    /// One speech bubble at a time across all pets.
    private let speechFloor = SpeechFloor()
    private var observers: [(NotificationCenter, NSObjectProtocol)] = []
    private var isRunning = false
    /// "Hide All Pets" as of the last reload, so a size change does not re-read the library.
    private var appliedHidden: Bool?
    /// Where each stopped pet was, so hiding and showing it again does not move it.
    private var lastX: [String: Double] = [:]
    private var reloadScheduled = false

    init(library: PetLibrary, demo: PetDemo) {
        self.library = library
        self.pendingDemo = demo
    }

    func start() {
        guard !isRunning else { return }
        isRunning = true
        observe()
        reload()
    }

    func stop() {
        isRunning = false
        for (center, token) in observers {
            center.removeObserver(token)
        }
        observers.removeAll()
        stopControllers { _ in true }
        ticker.stop()
    }

    func reload() {
        guard isRunning else { return }
        appliedHidden = settings.isHidden
        let records: [PetRecord]
        do {
            records = try library.pets()
        } catch {
            logger.error("Could not read the pet library: \(String(describing: error), privacy: .public)")
            stopControllers { _ in true }
            return
        }
        let demo = pendingDemo
        pendingDemo = PetDemo()

        let shown = records.filter { $0.isShown(allHidden: settings.isHidden) }
        let shownIDs = Set(shown.map(\.id))
        stopControllers { !shownIDs.contains($0) }
        // A folder moved out or back by hand leaves the index as it was; each pet checks its own folder.
        for controller in controllers.values {
            controller.reloadIfChanged()
        }

        let added = shown.filter { controllers[$0.id] == nil }
        guard !added.isEmpty else { return }
        let starts = startPositions(for: added.map(\.id))
        let defaultID = records.first?.id
        for record in added {
            let controller = PetController(store: library.store(for: record.id), ticker: ticker,
                                           speechFloor: speechFloor,
                                           demo: record.id == defaultID ? demo : PetDemo(),
                                           startX: starts[record.id],
                                           label: record.id)
            controllers[record.id] = controller
            controller.start()
        }
    }

    // MARK: - Helpers

    /// Change notifications often come in bursts (a grid import, migration plus a write); one read covers them.
    private func scheduleReload() {
        guard !reloadScheduled else { return }
        reloadScheduled = true
        DispatchQueue.main.async { [weak self] in
            MainActor.assumeIsolated {
                self?.reloadScheduled = false
                self?.reload()
            }
        }
    }

    /// A pet seen this session returns to where it was. The others spread over the primary screen, away
    /// from pets walking or returning; without a screen they fall back to their own default.
    private func startPositions(for ids: [String]) -> [String: Double] {
        var starts = lastX.filter { ids.contains($0.key) }
        let unseen = ids.filter { starts[$0] == nil }
        guard !unseen.isEmpty, let visible = PetController.primaryScreen?.visibleFrame else { return starts }
        let occupied = controllers.values.compactMap(\.currentX) + Array(starts.values)
        let spawns = SpawnLayout.positions(forNew: unseen.count, occupied: occupied,
                                           minX: Double(visible.minX), maxX: Double(visible.maxX))
        for (id, x) in zip(unseen, spawns) {
            starts[id] = x
        }
        return starts
    }

    private func stopControllers(where shouldStop: (String) -> Bool) {
        for (id, controller) in controllers where shouldStop(id) {
            if let x = controller.currentX, x.isFinite {
                lastX[id] = x
            }
            controller.stop()
            controllers[id] = nil
            assertReleased(controller, id: id)
        }
    }

    /// Debug builds check, once the current event is handled, that nothing still holds a stopped controller.
    private func assertReleased(_ controller: PetController, id: String) {
        #if DEBUG
        DispatchQueue.main.async { [weak controller, logger] in
            guard controller != nil else { return }
            logger.fault("Stopped pet controller still alive: \(id, privacy: .public)")
            assertionFailure("Stopped pet controller still alive: \(id)")
        }
        #endif
    }

    private func observe() {
        let distributed = DistributedNotificationCenter.default()
        let petToken = distributed.addObserver(
            forName: Notification.Name(PetStore.changedNotification), object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.scheduleReload() }
        }
        observers.append((distributed, petToken))

        let local = NotificationCenter.default
        let folderToken = local.addObserver(
            forName: LibraryWatcher.changedNotification, object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.scheduleReload() }
        }
        observers.append((local, folderToken))

        let settingsToken = local.addObserver(
            forName: Settings.changedNotification, object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, self.settings.isHidden != self.appliedHidden else { return }
                self.reload()
            }
        }
        observers.append((local, settingsToken))
    }
}

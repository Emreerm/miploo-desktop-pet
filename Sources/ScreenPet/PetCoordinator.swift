import AppKit
import os
import QuartzCore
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
///
/// After every tick of the shared ticker (so never while no pet is shown, unless the tour keeps it running) the
/// coordinator samples the user's
/// presence and the hour at most once a second (`PresenceMonitor`), pushes them into every controller, has one
/// pet welcome the user back, and runs the encounters between pets (`PetCoordinator+Encounters.swift`). Then it
/// steps the first-run tour, which it also steps after every reload, so a guide hidden or removed ends the tour
/// even when no pet is left ticking. While the tour holds its guide, the guide neither welcomes nor greets.
@MainActor
final class PetCoordinator {
    private let library: PetLibrary
    private let logger = Logger(subsystem: "com.emreerim.ScreenPet", category: "pets")
    /// Launch-argument reactions, given to the default pet's controller on the first listing only.
    private var pendingDemo: PetDemo
    private(set) var controllers: [String: PetController] = [:]
    private let ticker = PetTicker()
    /// One speech bubble at a time across all pets.
    let speechFloor = SpeechFloor()
    let settings = Settings.shared
    /// The user's presence and the local hour.
    let presence: PresenceMonitor
    /// The greeting in progress and the cooldowns (`PetCoordinator+Encounters.swift`).
    var encounters = EncounterBook()
    /// Every pet's name by id, for greetings that name the other pet.
    private(set) var names: [String: String] = [:]
    /// Shown pets in library order; the first one welcomes the user when the pointer's position does not decide.
    private var shownOrder: [String] = []
    /// The welcome still to be said after the user came back.
    private var pendingWelcome: PendingWelcome?
    /// When a morning welcome was last said, so the morning greeting comes once per local day (in memory only).
    private var lastMorningWelcome: Date?
    /// `--demo-meet`: the first two pets of the first listing start apart, facing each other.
    private var pendingMeet: Bool
    private var observers: [(NotificationCenter, NSObjectProtocol)] = []
    private var isRunning = false
    /// "Hide All Pets" as of the last reload, so a size change does not re-read the library.
    private var appliedHidden: Bool?
    /// Where each stopped pet was, so hiding and showing it again does not move it.
    private var lastX: [String: Double] = [:]
    private var reloadScheduled = false
    /// The last reload could not read the library (its pets were stopped until a later notification).
    private(set) var libraryIsUnreadable = false
    /// The first-run tour, stepped after every tick and every reload.
    weak var tour: TourController?
    /// The pet the tour holds as its guide.
    var tourGuide: String? { tour?.guideID }

    init(library: PetLibrary, demo: PetDemo, presenceDemo: PresenceDemo = PresenceDemo(), demoMeet: Bool = false) {
        self.library = library
        self.pendingDemo = demo
        self.pendingMeet = demoMeet
        let launch = CACurrentMediaTime()
        presence = PresenceMonitor(demo: presenceDemo, launchTime: launch, clock: CACurrentMediaTime)
    }

    func start() {
        guard !isRunning else { return }
        isRunning = true
        ticker.afterSteps = { [weak self] in self?.afterTick() }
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
        ticker.afterSteps = nil
        ticker.stop()
        encounters.session = nil
        encounters.exchange = nil
        pendingWelcome = nil
    }

    func reload() {
        guard isRunning else { return }
        defer { tour?.pump() }
        appliedHidden = settings.isHidden
        let records: [PetRecord]
        do {
            records = try library.pets()
            libraryIsUnreadable = false
        } catch {
            libraryIsUnreadable = true
            logger.error("Could not read the pet library: \(String(describing: error), privacy: .public)")
            stopControllers { _ in true }
            return
        }
        let demo = pendingDemo
        pendingDemo = PetDemo()
        let meets = pendingMeet
        pendingMeet = false
        names = Dictionary(records.map { ($0.id, $0.name) }, uniquingKeysWith: { first, _ in first })
        // Every existing pet keeps its cooldowns, shown or not; only removed pets are forgotten.
        encounters.rules.keep(only: Set(records.map(\.id)))

        let shown = records.filter { $0.isShown(allHidden: settings.isHidden) }
        let shownIDs = Set(shown.map(\.id))
        shownOrder = shown.map(\.id)
        stopControllers { !shownIDs.contains($0) }
        // A folder moved out or back by hand leaves the index as it was; each pet checks its own folder.
        for controller in controllers.values {
            controller.reloadIfChanged()
        }

        let added = shown.filter { controllers[$0.id] == nil }
        guard !added.isEmpty else { return }
        // A new controller makes a new engine: it starts with the current hour and presence.
        samplePresence(now: CACurrentMediaTime(), force: true)
        let meeting = meets && added.count >= 2 ? Array(added.prefix(2).map(\.id)) : []
        let starts = startPositions(for: added.map(\.id)).merging(meetPositions(for: meeting)) { $1 }
        let defaultID = records.first?.id
        for record in added {
            let controller = PetController(store: library.store(for: record.id), ticker: ticker,
                                           speechFloor: speechFloor,
                                           demo: record.id == defaultID ? demo : PetDemo(),
                                           startX: starts[record.id],
                                           label: record.id)
            controllers[record.id] = controller
            controller.setPresence(hour: presence.current.hour, isUserAway: presence.current.isAway)
            controller.start()
            if let index = meeting.firstIndex(of: record.id) {
                controller.startDemoMeet(facing: index == 0 ? .right : .left)
            }
        }
    }

    /// Keeps the shared ticker running for `owner` (the tour while no pet may be ticking), so `afterTick` and
    /// with it the tour's pump run on the pets' one timer. `owner` has nothing of its own to step.
    func keepTicking(for owner: AnyObject) {
        guard isRunning else { return }
        ticker.add(owner) {}
    }

    func stopTicking(for owner: AnyObject) {
        ticker.remove(owner)
    }

    // MARK: - Presence

    /// Once per tick, after every pet stepped.
    private func afterTick() {
        let now = CACurrentMediaTime()
        samplePresence(now: now, force: false)
        sayPendingWelcome(now: now)
        stepEncounters(now: now)
        tour?.pump()
    }

    /// Samples at most once a second (or now, when `force`) and pushes the reading into every controller.
    private func samplePresence(now: TimeInterval, force: Bool) {
        guard let reading = presence.sample(now: now, force: force) else { return }
        for controller in controllers.values {
            controller.setPresence(hour: reading.hour, isUserAway: reading.isAway)
        }
        switch reading.change {
        case .cameBack:
            pendingWelcome = welcomer().map { PendingWelcome(pet: $0, until: now + EncounterSession.floorWait) }
        case .wentAway:
            pendingWelcome = nil
        case .none:
            break
        }
    }

    /// The shown pet nearest the mouse pointer; the first shown pet in library order on a tie.
    private func welcomer() -> String? {
        let pointer = NSEvent.mouseLocation
        let candidates = shownOrder.compactMap { id in controllers[id].map { (id, $0) } }
            .filter { $0.1.window.isVisible && $0.0 != tourGuide }
        // `min` keeps the first of equal elements, so a tie goes to library order.
        let nearest = candidates.min { lhs, rhs in
            Self.distance(from: pointer, to: lhs.1.window.frame) < Self.distance(from: pointer, to: rhs.1.window.frame)
        }
        return nearest?.0
    }

    private static func distance(from point: NSPoint, to frame: NSRect) -> CGFloat {
        hypot(point.x - frame.midX, point.y - frame.midY)
    }

    /// The welcome waits up to `EncounterSession.floorWait` for the pet's own bubble to close and the floor to
    /// be free; after that, or with bubbles off, it is dropped. Only the chosen pet says it, once. In the morning
    /// it is the morning welcome until one has actually been said that local day.
    private func sayPendingWelcome(now: TimeInterval) {
        guard let welcome = pendingWelcome else { return }
        guard now <= welcome.until, let controller = controllers[welcome.pet], !presence.current.isAway else {
            pendingWelcome = nil
            return
        }
        let today = Date()
        let morningSaidToday = lastMorningWelcome.map { Calendar.current.isDate($0, inSameDayAs: today) } ?? false
        guard controller.say(.welcomedBack, isFirstReturnToday: !morningSaidToday) != nil else { return }
        pendingWelcome = nil
        if DayPart(hour: controller.hour) == .morning, !morningSaidToday {
            lastMorningWelcome = today
        }
    }

    /// `--demo-meet`: two pets 300 points apart around the middle of the primary screen.
    private func meetPositions(for ids: [String]) -> [String: Double] {
        guard ids.count == 2, let visible = PetController.primaryScreen?.visibleFrame else { return [:] }
        let middle = Double(visible.midX)
        return [ids[0]: middle - 150, ids[1]: middle + 150]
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

/// A welcome the chosen pet is still to say.
private struct PendingWelcome {
    let pet: String
    let until: TimeInterval
}

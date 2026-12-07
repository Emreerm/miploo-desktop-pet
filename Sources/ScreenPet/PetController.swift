import AppKit
import os
import QuartzCore
import ScreenPetCore

/// Loads one pet from its store, drives `BehaviorEngine` at 30 Hz and places the pet window above the floor
/// at the engine's height. Ticks come from the coordinator's shared `PetTicker`, and only while a pet is loaded;
/// `stop()` leaves the ticker and releases the observers and the window. Dragging, dropping and petting live in `PetController+Reactions.swift`.
@MainActor
final class PetController {
    /// Longest step fed to the engine, so a stalled run loop (sleep, debugger) does not teleport the pet.
    private static let maxStep: TimeInterval = 0.25

    private let store: PetStore
    private let ticker: PetTicker
    /// Where the pet starts walking on its first load; later reloads keep the engine's position.
    private let startX: Double?
    /// Names the pet in log messages and to the speech floor (its library id).
    let label: String
    let settings = Settings.shared
    let window = PetWindow()
    private let view = PetView(frame: NSRect(x: 0, y: 0, width: 1, height: 1))
    private let logger = Logger(subsystem: "com.emreerim.ScreenPet", category: "pet")

    private(set) var pet: LoadedPet?
    var engine: BehaviorEngine<SystemRandomNumberGenerator>?
    private var isStarted = false
    /// `pet.json` as of the last load attempt; a change notification reloads only when it differs.
    private var attempted: PetFingerprint?
    private var observers: [(NotificationCenter, NSObjectProtocol)] = []
    var lastTickTime: CFTimeInterval?
    var isDragging = false
    /// Mouse button held on the pet before the drag threshold: the pet is frozen, so the grab point
    /// measured when the drag begins is the one under the cursor at mouse-down.
    var isPressed = false
    /// When the current drag began, for animating the held pose.
    var dragStartTime: CFTimeInterval = 0
    /// Points from the window's bottom edge to the drawn pet's lowest opaque row.
    var shownFeetInset: CGFloat = 0
    /// Opaque area of the drawn frame in screen coordinates; clicks outside it pass through.
    private(set) var hitRect: NSRect = .zero
    /// The shown action's frames, where and at what scale they are drawn; kept (no copying, no math) so a speech
    /// bubble can measure the whole pose only while it shows.
    private(set) var shownPose: (frames: [Sprite], frame: NSRect, pixelScale: CGFloat)?
    /// Launch-argument reactions for verification without a mouse.
    let demo: PetDemo
    /// Until when `--demo-hover` counts the pet as hovered.
    var demoHoverUntil: CFTimeInterval?
    /// Tracks where the cursor came to rest, so only a cursor the user moved onto the pet starts petting.
    var hoverRules = HoverRules()
    /// The one-bubble-at-a-time floor shared with the other pets.
    let speechFloor: SpeechFloor
    /// When this pet may speak and what it says (`PetController+Speech.swift`).
    var speechRules = SpeechRules(now: CACurrentMediaTime(), rng: SystemRandomNumberGenerator())
    /// What the pet was doing on the last tick it was shown, for spotting speech events.
    var lastSpeechObservation: SpeechObservation?
    /// The bubble on screen, if any.
    var speech: ShownSpeech?
    /// When `--demo-speech` speaks.
    var demoSpeechAt: CFTimeInterval?
    /// Set while this pet guides the first-run tour: its sticky bubble and the touches the tour has not read yet.
    var tour: TourSpeech?
    /// The local hour and whether the user is away, as the coordinator last set them; every new engine gets them.
    private(set) var hour = 12
    private(set) var isUserAway = false

    init(store: PetStore, ticker: PetTicker, speechFloor: SpeechFloor, demo: PetDemo = PetDemo(),
         startX: Double? = nil, label: String = "pet") {
        self.store = store
        self.ticker = ticker
        self.speechFloor = speechFloor
        self.demo = demo
        self.startX = startX.flatMap { $0.isFinite ? $0 : nil }
        self.label = label
        window.contentView = view
        view.onPressBegan = { [weak self] in self?.pressBegan() }
        view.onPressEnded = { [weak self] in self?.endPress() }
        view.onDragBegan = { [weak self] in self?.dragBegan() }
        view.onDragEnded = { [weak self] in self?.dragEnded() }
    }

    deinit {
        logger.info("Pet controller released: \(self.label, privacy: .public)")
    }

    /// X of the pet's center while a pet is loaded.
    var currentX: Double? {
        engine?.snapshot.x
    }

    /// Reloads only when this pet's own folder changed since the last attempt. Change notifications carry
    /// no payload, so another pet's change arrives here too and must leave this pet untouched.
    func reloadIfChanged() {
        guard isStarted, store.fingerprint().changed(since: attempted) else { return }
        reload()
    }

    /// Re-reads the pet folder. A pet without walk, or one that fails to load, shows nothing and stops
    /// ticking until its folder changes.
    func reload() {
        guard isStarted else { return }
        // Taken before reading, so a write racing this load changes the fingerprint and loads again.
        attempted = store.fingerprint()
        let previousX = engine?.snapshot.x
        do {
            guard let loaded = try LoadedPet.load(from: store) else {
                logger.info("No walk action imported; pet \(self.label, privacy: .public) hidden")
                clearPet()
                return
            }
            cancelInteraction()
            endSpeech()
            lastSpeechObservation = nil
            pet = loaded
            let x = previousX ?? startX ?? currentVisibleFrame().map { Double($0.midX) } ?? 0
            engine = BehaviorEngine(actions: loaded.timings, startX: x.isFinite ? x : 0,
                                    rng: SystemRandomNumberGenerator())
            engine?.setDayPart(DayPart(hour: hour))
            engine?.setUserAway(isUserAway)
            lastTickTime = nil
            startTicking()
            update(dt: 0)
            logger.info("Loaded pet \(self.label, privacy: .public)")
        } catch {
            logger.error("Could not load pet \(self.label, privacy: .public): \(String(describing: error), privacy: .public)")
            clearPet()
        }
    }

    func start() {
        guard !isStarted else { return }
        isStarted = true
        observe()
        reload()
        startDemo()
    }

    /// Stops for good: out of the ticker, no observers, the window closed. Nothing keeps the controller alive.
    func stop() {
        isStarted = false
        stopTicking()
        for (center, token) in observers {
            center.removeObserver(token)
        }
        observers.removeAll()
        cancelInteraction()
        endSpeech()
        window.orderOut(nil)
        window.close()
    }

    /// Pushes the hour's day part and the user's presence into the engine, each only when it changed.
    func setPresence(hour: Int, isUserAway: Bool) {
        if DayPart(hour: hour) != DayPart(hour: self.hour) {
            engine?.setDayPart(DayPart(hour: hour))
        }
        if isUserAway != self.isUserAway {
            engine?.setUserAway(isUserAway)
        }
        self.hour = hour
        self.isUserAway = isUserAway
    }

    // MARK: - Ticking

    private func startTicking() {
        ticker.add(self) { [weak self] in self?.step() }
    }

    private func stopTicking() {
        ticker.remove(self)
        lastTickTime = nil
    }

    private func step() {
        let now = CACurrentMediaTime()
        defer { lastTickTime = now }
        guard let last = lastTickTime else { return }
        update(dt: min(max(now - last, 0), Self.maxStep))
    }

    /// Advances the engine by `dt` (0 only re-lays out) and places the window `snapshot.height` above the floor.
    /// While dragging the engine is paused and the window follows the cursor instead. The speech bubble follows.
    func update(dt: TimeInterval) {
        defer { updateSpeech() }
        guard let pet, var engine, !settings.isHidden else {
            cancelInteraction()
            window.orderOut(nil)
            return
        }
        guard let screen = Self.primaryScreen else {
            cancelInteraction()
            window.orderOut(nil)
            return
        }
        guard !isDragging else {
            layoutDragged(pet: pet, screen: screen)
            return
        }
        if isPressed, NSEvent.pressedMouseButtons & 1 == 0 {
            // The mouse-up never reached the view (for example it was eaten by another window); resume.
            view.cancelPress()
            endPress()
        }
        // Frozen while the button is held: no engine time passes and the shown frame stays.
        guard !isPressed else { return }
        let visible = screen.visibleFrame
        let pointsPerPixel = pointsPerPixel(for: pet)

        expireDemoHover()
        engine.setHovered(isHovered(mode: engine.snapshot.mode))
        // The engine tracks the pet's horizontal center, so frames of different widths stay anchored.
        let width = pet.size(of: engine.snapshot.action, pointsPerPixel: pointsPerPixel).width
        if width < visible.width {
            engine.tick(dt: dt, minX: visible.minX + width / 2, maxX: visible.maxX - width / 2)
        }
        self.engine = engine

        let snapshot = engine.snapshot
        guard let loaded = pet.actions[snapshot.action] else { return }
        let scale = pointsPerPixel * loaded.scale
        let size = pet.size(of: snapshot.action, pointsPerPixel: pointsPerPixel)
        let originX = size.width < visible.width
            ? min(max(snapshot.x - size.width / 2, visible.minX), visible.maxX - size.width)
            : visible.midX - size.width / 2
        let height = snapshot.height.isFinite ? CGFloat(max(snapshot.height, 0)) : 0
        let originY = visible.minY - CGFloat(loaded.bottomInset) * scale + height
        let frame = Self.alignedFrame(origin: NSPoint(x: originX, y: originY), size: size,
                                      backing: screen.backingScaleFactor)
        let index = snapshot.holdsFirstFrame
            ? 0
            : frameIndex(elapsed: snapshot.elapsedInAction, timing: loaded.timing, loops: loaded.loops)
        present(loaded, index: index, facing: snapshot.facing, in: frame, scale: scale)
    }

    /// Shows frame `index` of `loaded` in `frame` and updates the hit rect and click-through.
    func present(_ loaded: LoadedAction, index: Int, facing: Facing, in frame: NSRect, scale: CGFloat) {
        let frames = facing == .left ? loaded.flipped : loaded.frames
        guard frames.indices.contains(index) else { return }
        if window.frame != frame {
            window.setFrame(frame, display: false)
        }
        view.show(frames[index].image)
        let pixelScale = frame.height / loaded.pixelSize.height
        hitRect = frames[index].hitRect(in: frame, scale: pixelScale)
        shownPose = (frames, frame, pixelScale)
        shownFeetInset = CGFloat(loaded.bottomInset) * scale
        updateClickThrough()
        if !window.isVisible {
            window.orderFrontRegardless()
        }
    }

    func pointsPerPixel(for pet: LoadedPet) -> CGFloat {
        settings.petSize.walkHeightPoints / pet.walkContentHeight
    }

    private func updateClickThrough() {
        let ignores = !isDragging && !hitRect.contains(NSEvent.mouseLocation)
        if window.ignoresMouseEvents != ignores {
            window.ignoresMouseEvents = ignores
        }
    }

    // MARK: - Notifications

    private func observe() {
        let distributed = DistributedNotificationCenter.default()
        let petToken = distributed.addObserver(
            forName: Notification.Name(PetStore.changedNotification), object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.reloadIfChanged() }
        }
        observers.append((distributed, petToken))

        let local = NotificationCenter.default
        let settingsToken = local.addObserver(
            forName: Settings.changedNotification, object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.settingsChanged() }
        }
        observers.append((local, settingsToken))

        let screenToken = local.addObserver(
            forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.update(dt: 0) }
        }
        observers.append((local, screenToken))
    }

    /// Size is read on every tick, so only visibility needs handling; ticks resume without a time jump.
    private func settingsChanged() {
        lastTickTime = nil
        update(dt: 0)
    }

    // MARK: - Helpers

    private func clearPet() {
        cancelInteraction()
        endSpeech()
        stopTicking()
        pet = nil
        engine = nil
        window.orderOut(nil)
    }

    private func currentVisibleFrame() -> NSRect? {
        Self.primaryScreen?.visibleFrame
    }

    /// Ends a press or drag the user did not finish (pet hidden, reloaded or cleared, no screen).
    /// A drag ends without a drop: the pet resumes from the engine's own position.
    private func cancelInteraction() {
        guard isPressed || isDragging else { return }
        view.cancelPress()
        isPressed = false
        isDragging = false
        lastTickTime = nil
    }

    /// The display with the menu bar. Not `NSScreen.main`, which follows keyboard focus across displays.
    static var primaryScreen: NSScreen? {
        NSScreen.screens.first
    }

    /// A window frame rounded to the screen's pixel grid, at least one point in each direction.
    static func alignedFrame(origin: NSPoint, size: CGSize, backing: CGFloat) -> NSRect {
        NSRect(x: align(origin.x, backing), y: align(origin.y, backing),
               width: max(align(size.width, backing), 1), height: max(align(size.height, backing), 1))
    }

    /// Rounds to the screen's pixel grid so frames do not shimmer between device pixels.
    private static func align(_ value: CGFloat, _ backing: CGFloat) -> CGFloat {
        guard backing > 0 else { return value.rounded() }
        return (value * backing).rounded() / backing
    }
}

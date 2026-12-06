import AppKit
import os
import QuartzCore
import ScreenPetCore

/// Loads the pet from the store, drives `BehaviorEngine` at 30 Hz and keeps the pet window on the floor.
@MainActor
final class PetController {
    private static let tickInterval: TimeInterval = 1.0 / 30.0
    /// Longest step fed to the engine, so a stalled run loop (sleep, debugger) does not teleport the pet.
    private static let maxStep: TimeInterval = 0.25

    private let store: PetStore
    private let settings = Settings.shared
    private let window = PetWindow()
    private let view = PetView(frame: NSRect(x: 0, y: 0, width: 1, height: 1))
    private let logger = Logger(subsystem: "com.emreerim.ScreenPet", category: "pet")

    private var pet: LoadedPet?
    private var engine: BehaviorEngine<SystemRandomNumberGenerator>?
    private var timer: Timer?
    private var observers: [(NotificationCenter, NSObjectProtocol)] = []
    private var lastTickTime: CFTimeInterval?
    private var isDragging = false
    /// Opaque area of the drawn frame in screen coordinates; clicks outside it pass through.
    private var hitRect: NSRect = .zero

    init(store: PetStore) {
        self.store = store
        window.contentView = view
        view.onDragBegan = { [weak self] in self?.dragBegan() }
        view.onDragEnded = { [weak self] in self?.dragEnded() }
    }

    /// Re-reads the pet folder; hides the window when walk is missing or loading throws.
    func reload() {
        let previousX = engine?.snapshot.x
        do {
            guard let loaded = try LoadedPet.load(from: store) else {
                logger.info("No walk action imported; pet hidden")
                clearPet()
                return
            }
            pet = loaded
            let startX = previousX ?? currentVisibleFrame()?.midX ?? 0
            engine = BehaviorEngine(actions: loaded.timings, startX: startX.isFinite ? startX : 0,
                                    rng: SystemRandomNumberGenerator())
            lastTickTime = nil
            update(dt: 0)
        } catch {
            logger.error("Could not load pet: \(String(describing: error), privacy: .public)")
            clearPet()
        }
    }

    func start() {
        guard timer == nil else { return }
        observe()
        reload()
        let timer = Timer(timeInterval: Self.tickInterval, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.step() }
        }
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
    }

    func stop() {
        timer?.invalidate()
        timer = nil
        for (center, token) in observers {
            center.removeObserver(token)
        }
        observers.removeAll()
        window.orderOut(nil)
    }

    // MARK: - Ticking

    private func step() {
        let now = CACurrentMediaTime()
        defer { lastTickTime = now }
        guard let last = lastTickTime else { return }
        update(dt: min(max(now - last, 0), Self.maxStep))
    }

    /// Advances the engine by `dt` (0 only re-lays out) and places the window on the floor.
    private func update(dt: TimeInterval) {
        guard let pet, var engine, !settings.isHidden else {
            window.orderOut(nil)
            return
        }
        guard !isDragging else { return }
        guard let screen = Self.primaryScreen else {
            window.orderOut(nil)
            return
        }
        let visible = screen.visibleFrame
        let pointsPerPixel = settings.petSize.walkHeightPoints / pet.walkContentHeight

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
        let originY = visible.minY - CGFloat(loaded.bottomInset) * scale
        let backing = screen.backingScaleFactor
        let frame = NSRect(
            x: Self.align(originX, backing), y: Self.align(originY, backing),
            width: max(Self.align(size.width, backing), 1), height: max(Self.align(size.height, backing), 1)
        )

        let index = snapshot.holdsFirstFrame
            ? 0
            : frameIndex(elapsed: snapshot.elapsedInAction, timing: loaded.timing, loops: loaded.loops)
        let frames = snapshot.facing == .left ? loaded.flipped : loaded.frames
        guard frames.indices.contains(index) else { return }
        if window.frame != frame {
            window.setFrame(frame, display: false)
        }
        view.show(frames[index].image)
        hitRect = frames[index].hitRect(in: frame, scale: frame.height / loaded.pixelSize.height)
        updateClickThrough()
        if !window.isVisible {
            window.orderFrontRegardless()
        }
    }

    private func updateClickThrough() {
        let ignores = !isDragging && !hitRect.contains(NSEvent.mouseLocation)
        if window.ignoresMouseEvents != ignores {
            window.ignoresMouseEvents = ignores
        }
    }

    // MARK: - Dragging

    private func dragBegan() {
        isDragging = true
    }

    private func dragEnded() {
        isDragging = false
        let centerX = window.frame.midX
        if centerX.isFinite {
            engine?.place(x: centerX)
        }
        lastTickTime = nil
        update(dt: 0)
    }

    // MARK: - Notifications

    private func observe() {
        let distributed = DistributedNotificationCenter.default()
        let petToken = distributed.addObserver(
            forName: Notification.Name(PetStore.changedNotification), object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.reload() }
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
        pet = nil
        engine = nil
        window.orderOut(nil)
    }

    private func currentVisibleFrame() -> NSRect? {
        Self.primaryScreen?.visibleFrame
    }

    /// The display with the menu bar. Not `NSScreen.main`, which follows keyboard focus across displays.
    private static var primaryScreen: NSScreen? {
        NSScreen.screens.first
    }

    /// Rounds to the screen's pixel grid so frames do not shimmer between device pixels.
    private static func align(_ value: CGFloat, _ backing: CGFloat) -> CGFloat {
        guard backing > 0 else { return value.rounded() }
        return (value * backing).rounded() / backing
    }
}

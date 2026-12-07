import AppKit
import os
import QuartzCore
import ScreenPetCore

/// Runs the first-run tour: picks the guide pet (installing the sample pet into an empty library), feeds
/// `TourScript` what the guide and the user did, and carries out its commands on the guide's sticky bubble and on
/// the card under the paw. The coordinator pumps it after every tick of the pets' shared ticker and after every
/// library reload, so it needs no timer of its own; Skip and the card's buttons pump it at once.
///
/// Under `--demo-tour` (`persists` false) it writes no setting and changes no pet: `tourSeen` and
/// `samplePetInstalled` stay as they were, Hide All Pets is not turned off and a hidden pet is not shown (a tour
/// asked for while no pet is shown then does not start). Only an empty library still gets the sample pet.
@MainActor
final class TourController {
    private enum State {
        case idle
        /// The sample pet is being installed.
        case installing
        /// Waiting for the guide's controller to load its pet; given up at `deadline`.
        case waiting(guide: String, deadline: TimeInterval)
        /// The script runs; `guide` is nil when only the card shows (bubbles were off).
        case running(guide: String?)
    }

    /// How long a guide may take to appear on screen before the tour gives up.
    private static let guideWait: TimeInterval = 15

    private let library: PetLibrary
    private weak var coordinator: PetCoordinator?
    private let card: TourCard
    private let persists: Bool
    private let onImport: () -> Void
    private let settings = Settings.shared
    private let logger = Logger(subsystem: "com.emreerim.ScreenPet", category: "tour")

    /// Any state but idle keeps the pets' shared ticker running, so the tour reaches its end (and a guide that
    /// never appears is given up) even when no pet is ticking: a card-only tour, every pet hidden.
    private var state = State.idle {
        didSet {
            if case .idle = state {
                coordinator?.stopTicking(for: self)
            } else {
                coordinator?.keepTicking(for: self)
            }
        }
    }
    private var script: TourScript?
    private var skipRequested = false

    init(library: PetLibrary, coordinator: PetCoordinator, card: TourCard, persists: Bool,
         onImport: @escaping () -> Void) {
        self.library = library
        self.coordinator = coordinator
        self.card = card
        self.persists = persists
        self.onImport = onImport
        card.onClose = { [weak self] in self?.pump() }
        card.onImport = { [weak self] in
            self?.skip()
            self?.onImport()
        }
    }

    /// Whether a tour is starting or running: the menu then offers Skip Tour instead of Show Tour.
    var isRunning: Bool {
        if case .idle = state { return false }
        return true
    }

    /// The guide pet while the tour holds it: no encounters, no welcome.
    var guideID: String? {
        switch state {
        case let .waiting(guide, _): return guide
        case let .running(guide): return guide
        case .idle, .installing: return nil
        }
    }

    // MARK: - Starting

    /// First launch: only when the library has no pet at all, the tour was never seen and the sample pet was
    /// never installed (a user who deleted it before the tour was marked seen does not get it back). Runs after the
    /// coordinator's first reload, which migrates and repairs the library, so "no pet" is the repaired index.
    func startIfFirstLaunch() {
        guard !settings.tourSeen, !settings.samplePetInstalled else { return }
        do {
            guard try library.pets().isEmpty else { return }
        } catch {
            logger.error("Tour not started; the library is unreadable: \(String(describing: error), privacy: .public)")
            return
        }
        start(fromMenu: false)
    }

    /// Show Tour (or `--demo-tour`): the guide is the first shown pet; with no pet the sample is installed; with
    /// pets hidden they are shown first. With speech bubbles off from the menu only the card opens.
    func start(fromMenu: Bool) {
        guard !isRunning else { return }
        if fromMenu, !settings.speechBubbles {
            begin(guide: nil)
            return
        }
        let records: [PetRecord]
        do {
            records = try library.pets()
        } catch {
            logger.error("Tour not started; the library is unreadable: \(String(describing: error), privacy: .public)")
            return
        }
        if settings.isHidden {
            guard persists else {
                logger.notice("--demo-tour does not change Hide All Pets; the tour starts only with pets shown")
                return
            }
            settings.isHidden = false
        }
        // The first pet on screen; else the first not hidden on its own (it shows once loaded); else the first.
        let onScreen = records.first { coordinator?.controllers[$0.id]?.pet != nil }
        guard let guide = onScreen ?? records.first(where: { !$0.hidden }) ?? records.first else {
            installSample()
            return
        }
        if guide.hidden {
            guard persists else {
                logger.notice("--demo-tour does not show hidden pets; the tour starts only with a pet shown")
                return
            }
            showPet(guide.id)
        }
        wait(for: guide.id)
    }

    /// Skipped while installing, the install still completes: Boncuk then shows as an ordinary pet with no tour
    /// bubble, and the tour already counts as seen.
    private func installSample() {
        state = .installing
        SamplePet.install(into: library) { [weak self] result in
            guard let self else { return }
            if case .success = result, self.persists { self.settings.samplePetInstalled = true }
            guard case .installing = self.state else { return }
            switch result {
            case .success(let record): self.wait(for: record.id)
            case .failure: self.state = .idle
            }
        }
    }

    /// Writes off the main thread (the library waits for its lock); the change notification shows the pet.
    private func showPet(_ id: String) {
        let handle = TourLibraryHandle(library: library)
        let logger = logger
        DispatchQueue.global(qos: .userInitiated).async {
            do {
                try handle.library.setHidden(false, for: id)
            } catch {
                logger.error("Could not show the tour's guide: \(String(describing: error), privacy: .public)")
            }
        }
    }

    private func wait(for guide: String) {
        state = .waiting(guide: guide, deadline: CACurrentMediaTime() + Self.guideWait)
        pump()
    }

    private func begin(guide: String?) {
        let bubbles = settings.speechBubbles
        let shownGuide = bubbles ? guide : nil
        state = .running(guide: shownGuide)
        script = TourScript(start: CACurrentMediaTime(), bubblesEnabled: bubbles)
        skipRequested = false
        if let shownGuide { coordinator?.controllers[shownGuide]?.beginTour() }
        pump()
    }

    // MARK: - Running

    /// Skip Tour: closes the bubble and the card and marks the tour seen, whatever state it is in.
    func skip() {
        switch state {
        case .idle: return
        case .installing, .waiting: finish()
        case .running:
            skipRequested = true
            pump()
        }
    }

    /// Steps the tour now: starts it once its guide is on screen, or feeds the script one observation.
    func pump() {
        let now = CACurrentMediaTime()
        switch state {
        case .idle, .installing:
            return
        case let .waiting(guide, deadline):
            if let controller = coordinator?.controllers[guide], controller.pet != nil, controller.window.isVisible {
                begin(guide: guide)
            } else if now > deadline {
                logger.error("Tour not started; its guide pet did not appear")
                state = .idle
            }
        case let .running(guide):
            step(guide: guide, now: now)
        }
    }

    private func step(guide: String?, now: TimeInterval) {
        guard var script, let coordinator else { return }
        let controller = guide.flatMap { coordinator.controllers[$0] }
        let input = TourScript.Input(
            events: controller?.takeTourEvents() ?? [],
            guideIsPresent: controller.map { $0.pet != nil && !settings.isHidden } ?? false,
            bubblesEnabled: settings.speechBubbles,
            isUserAway: coordinator.presence.current.isAway,
            cardIsOpen: card.isOpen,
            skipRequested: skipRequested
        )
        if guide != nil, controller == nil, coordinator.libraryIsUnreadable {
            // The guide was stopped only because the library could not be read: end without marking it seen.
            logger.error("Tour ended; the library could not be read")
            finish(markSeen: false)
            return
        }
        let commands = script.step(now: now, input: input)
        self.script = script
        card.followAnchor()
        for command in commands {
            carryOut(command, on: controller, guide: guide)
        }
    }

    private func carryOut(_ command: TourScript.Command, on controller: PetController?, guide: String?) {
        let language = L10n.currentLanguage
        switch command {
        case let .show(step):
            let name = guide.flatMap { coordinator?.names[$0] } ?? ""
            controller?.showTourLine(TourLines.line(for: step, guideName: name, language: language,
                                                    canDraw: Self.canDraw))
        case let .cheer(step):
            if let line = TourLines.cheers(for: step, language: language).randomElement() {
                controller?.showTourLine(line)
            }
        case .openCard:
            card.open()
        case .closeCard:
            card.close()
        case .finished:
            finish()
        }
    }

    /// A name the bubble can show on one line: no newline or other control character, every glyph in the font.
    private static func canDraw(_ text: String) -> Bool {
        let breaking = CharacterSet.controlCharacters.union(.newlines)
        return !text.unicodeScalars.contains { breaking.contains($0) } && PetController.canDraw(text)
    }

    /// Ends the tour: the bubble and the card close, and the tour counts as seen (except under `--demo-tour`, or
    /// when `markSeen` is false).
    private func finish(markSeen: Bool = true) {
        if case let .running(guide) = state, let guide {
            coordinator?.controllers[guide]?.endTour()
        }
        card.close()
        state = .idle
        script = nil
        skipRequested = false
        if persists, markSeen { settings.tourSeen = true }
    }
}

/// Hands the library to a background queue; see `StatusMenu`'s `LibraryHandle`.
private struct TourLibraryHandle: @unchecked Sendable {
    let library: PetLibrary
}

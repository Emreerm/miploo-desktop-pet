import AppKit
import os
import QuartzCore
import ScreenPetCore

/// The one bubble allowed across all pets. Owned by `PetCoordinator` and handed to every controller.
@MainActor
final class SpeechFloor {
    var arbiter = SpeechArbiter()
}

/// A line on screen: its session, its laid-out text, its window and what was last drawn and where.
struct ShownSpeech {
    let session: SpeechSession
    var text: BubbleText
    let window: BubbleWindow
    var drawn: BubbleDrawing?
    var frame: NSRect?
}

/// A guide pet's part in the first-run tour. `line` is what its sticky bubble says (nil: no bubble); `events` are
/// the pet's petted, picked-up and landed events since the tour last read them.
struct TourSpeech {
    var line: String?
    var events: [SpeechEvent] = []
}

/// Speech bubbles: each tick turns what the pet is doing into events, asks the rules for a line, takes the
/// shared floor and shows the line above the pet until its session ends. Nothing runs and no window exists
/// while no bubble shows; the pet's own 30 Hz step drives the bubble.
///
/// While the pet guides the tour (`tour` set) it says nothing of its own: no ambient, sleep, wake, welcome or
/// greeting line, and its touches feed the tour instead of the ordinary lines. Its one bubble is the tour's: it
/// stays until the tour replaces or closes it, follows the pet through drags and falls, and sits outside the
/// shared floor, so the other pets go on talking during the tour. It is closed while the user is away (the tour
/// shows its step again on return) and while the pet is hidden or bubbles are off (which end the tour).
extension PetController {
    /// Seconds after the first load before `--demo-speech` speaks.
    static let demoSpeechDelay: TimeInterval = 1
    /// Points between the tail's tip and the top of the pet's visible pixels.
    private static let bubbleGap: CGFloat = 2
    private static let speechLogger = Logger(subsystem: "com.emreerim.ScreenPet", category: "speech")

    /// Runs after every `update(dt:)`: ends, advances or starts this pet's bubble.
    func updateSpeech() {
        let now = CACurrentMediaTime()
        let isEnabled = settings.speechBubbles
        // Bubbles off and none showing: only this check runs. Nothing observed, so turning them on fires no stale event.
        guard speech != nil || isEnabled else {
            lastSpeechObservation = nil
            if let due = demoSpeechAt, now >= due { demoSpeechAt = nil }
            return
        }
        let isShown = pet != nil && window.isVisible && !settings.isHidden
        let observation = engine.map {
            SpeechObservation(mode: $0.snapshot.mode, action: $0.snapshot.action, isDragging: isDragging)
        }
        let events = observation.map { SpeechTriggers.events(from: lastSpeechObservation, to: $0) } ?? []
        // A hidden pet observes nothing, so coming back does not count as falling asleep or waking.
        lastSpeechObservation = isShown ? observation : nil
        if tour != nil {
            updateTourSpeech(events: events, isShown: isShown && isEnabled, now: now)
            return
        }

        // Ended first, so this tick's trigger (a drag's pickedUp line) can take its place.
        if let speech, !speech.session.survives(isEnabled: isEnabled, isPetShown: isShown, isDragging: isDragging)
            || speech.session.phase(at: now) == .closed || !speechFloor.arbiter.holds(label, now: now) {
            endSpeech()
        }
        // The demo line is due once, while no bubble shows; with bubbles off or the pet hidden it is dropped.
        let demoDue = speech == nil && (demoSpeechAt.map { now >= $0 } ?? false)
        if demoDue { demoSpeechAt = nil }
        if isShown, isEnabled, let observation {
            startSpeech(events: events, observation: observation, demoDue: demoDue, now: now)
        }
        if speech != nil { showSpeech(now: now) }
    }

    /// Closes the bubble at once and frees the floor. Safe to call with nothing showing.
    func endSpeech() {
        guard let speech else { return }
        speech.window.orderOut(nil)
        speech.window.close()
        speechFloor.arbiter.release(label)
        self.speech = nil
    }

    // MARK: - Starting

    /// Tries the demo line, then this tick's events, then an ambient line; stops at the first that speaks.
    /// While the user is away only the falling-asleep line and the owner's own touch (petting, lifting, landing:
    /// the user is back, though presence may lag up to a second) are said; a pet in an encounter makes no ambient
    /// remark.
    private func startSpeech(events: [SpeechEvent], observation: SpeechObservation, demoDue: Bool,
                             now: CFTimeInterval) {
        if demoDue, let text = demo.speechText, startDemoSpeech(text, now: now) { return }
        if isUserAway {
            let allowed = events.filter { $0.isInteractive || $0 == .fellAsleep }
            for event in allowed where speak(event, now: now) { return }
            return
        }
        var candidates = events
        if engine?.snapshot.encounter == nil, speechRules.ambientDue(now: now, observation: observation) {
            candidates.append(.ambient)
        }
        for event in candidates where speak(event, now: now) { return }
    }

    /// Says the welcome or a greeting now, from outside the pet's own tick: needs the pet shown, bubbles on,
    /// no bubble showing and a free floor (these events never take the floor). `pool` replaces the event's own
    /// lines (the one line of the encounter's exchange). Returns the bubble's session, or nil when nothing was said.
    func say(_ event: SpeechEvent, pool: [String]? = nil, isFirstReturnToday: Bool = false) -> SpeechSession? {
        guard tour == nil, settings.speechBubbles, pet != nil, window.isVisible, !settings.isHidden, !isDragging else {
            return nil
        }
        let now = CACurrentMediaTime()
        guard speak(event, now: now, pool: pool, isFirstReturnToday: isFirstReturnToday), let speech else {
            return nil
        }
        showSpeech(now: now)
        return speech.session
    }

    /// An interactive event replaces this pet's bubble and takes the floor from any other pet.
    /// Any other event needs no bubble showing and a free floor, and takes the floor before asking the rules,
    /// so a pet that cannot speak now loses nothing. A returned line counts as spoken.
    private func speak(_ event: SpeechEvent, now: CFTimeInterval, pool: [String]? = nil,
                       isFirstReturnToday: Bool = false) -> Bool {
        let line = { [self] in
            speechRules.line(for: event, now: now, language: L10n.currentLanguage, hour: hour,
                             isFirstReturnToday: isFirstReturnToday, pool: pool)
        }
        if event.isInteractive {
            guard let line = line() else { return false }
            endSpeech()
            speechFloor.arbiter.take(label, until: now + SpeechSession.maximumLife)
            return begin(SpeechSession(text: line, event: event, start: now), now: now)
        }
        guard speech == nil,
              speechFloor.arbiter.claim(label, now: now, until: now + SpeechSession.maximumLife) else { return false }
        guard let line = line() else {
            speechFloor.arbiter.release(label)
            return false
        }
        return begin(SpeechSession(text: line, event: event, start: now), now: now)
    }

    /// Whether the bundled pixel font (or its fallback) has a glyph for every character of `text`.
    static func canDraw(_ text: String) -> Bool {
        text.unicodeScalars.allSatisfy(drawableCharacters.contains)
    }

    private static let drawableCharacters = CTFontCopyCharacterSet(PixelFont.shared.unitFont) as CharacterSet

    /// `--demo-speech`: skips probability and gap, keeps the length limit, the floor and the settings.
    /// Called only while no bubble shows.
    private func startDemoSpeech(_ text: String, now: CFTimeInterval) -> Bool {
        guard !text.isEmpty, text.count <= SpeechLines.maxLength else {
            Self.speechLogger.error("--demo-speech text is empty or longer than \(SpeechLines.maxLength) characters")
            return false
        }
        guard speechFloor.arbiter.claim(label, now: now, until: now + SpeechSession.maximumLife) else { return false }
        return begin(SpeechSession(text: text, event: .ambient, start: now), now: now)
    }

    private func begin(_ session: SpeechSession, now: CFTimeInterval) -> Bool {
        guard BubbleArt.bundled != nil else {
            Self.speechLogger.error("bubble.png missing or unreadable; no speech bubble shown")
            speechFloor.arbiter.release(label)
            return false
        }
        _ = speechFloor.arbiter.claim(label, now: now, until: session.end)
        let text = BubbleText(session.text, scale: BubbleDrawing.scale(backing: backingScale))
        // `updateSpeech` shows it at the end of this tick.
        speech = ShownSpeech(session: session, text: text, window: BubbleWindow())
        return true
    }

    // MARK: - The tour

    /// Makes this pet the tour's guide: an ordinary line in progress closes, and from now on the pet speaks only
    /// for the tour.
    func beginTour() {
        guard tour == nil else { return }
        endSpeech()
        tour = TourSpeech()
    }

    /// Puts `line` in the sticky tour bubble, replacing the one showing; it pops in on the next tick.
    func showTourLine(_ line: String) {
        guard tour != nil else { return }
        endSpeech()
        tour?.line = line
    }

    /// Closes the tour bubble and gives the pet its ordinary speech back.
    func endTour() {
        guard tour != nil else { return }
        tour = nil
        endSpeech()
    }

    /// The guide's touches since the last call.
    func takeTourEvents() -> Set<SpeechEvent> {
        let events = Set(tour?.events ?? [])
        tour?.events = []
        return events
    }

    /// The tour's tick: keeps the touches and shows the sticky bubble while the pet is shown, bubbles are on and
    /// the user is here. The bubble's session only animates the pop-in and typing; it never closes it.
    private func updateTourSpeech(events: [SpeechEvent], isShown: Bool, now: CFTimeInterval) {
        tour?.events += events.filter(\.isInteractive)
        if isUserAway { tour?.line = nil }
        guard isShown, let line = tour?.line, BubbleArt.bundled != nil else {
            endSpeech()
            return
        }
        if speech == nil {
            let text = BubbleText(line, scale: BubbleDrawing.scale(backing: backingScale))
            speech = ShownSpeech(session: SpeechSession(text: line, event: .ambient, start: now), text: text,
                                 window: BubbleWindow())
        }
        showSpeech(now: now)
    }

    // MARK: - Showing

    /// Places the bubble over the visible pixels of the pet's current action (all its frames, so the bubble
    /// does not bob with each step); redraws only when the drawing changes and moves the window only when its
    /// frame changes.
    private func showSpeech(now: CFTimeInterval) {
        guard var speech, let art = BubbleArt.bundled, let screen = Self.primaryScreen else { return }
        let scale = BubbleDrawing.scale(backing: backingScale)
        if speech.text.scale != scale {
            speech.text = BubbleText(speech.session.text, scale: scale)
            speech.drawn = nil
        }
        let points = CGFloat(BubbleDrawing.pointsPerPixel)
        let width = BubbleDrawing.width(for: speech.text, art: art)
        let size = CGSize(width: CGFloat(width) * points, height: CGFloat(art.height) * points)
        let head = BubbleLayout.headArea(of: poseRect, facing: engine?.snapshot.facing ?? .right)
        let placement = BubbleLayout.place(petRect: head, bubbleSize: size,
                                           tailWidth: CGFloat(art.tailWidth) * points,
                                           bodyInset: CGFloat(art.capInset) * points,
                                           gap: Self.bubbleGap, screen: screen.visibleFrame)
        let stage: BubbleDrawing.Stage
        switch speech.session.phase(at: now) {
        case .popIn: stage = .popIn
        case let .typing(visible): stage = .text(visible: visible)
        case .holding, .closed: stage = .text(visible: speech.text.count)
        }
        let drawing = BubbleDrawing(width: width, tailX: Int((placement.tailX / points).rounded()), stage: stage)
        if drawing != speech.drawn, let image = drawing.image(art: art, text: speech.text, backing: backingScale) {
            speech.window.show(image)
            speech.drawn = drawing
        }
        let frame = NSRect(origin: placement.origin, size: size)
        if frame != speech.frame {
            speech.window.setFrame(frame, display: false)
            speech.frame = frame
        }
        if !speech.window.isVisible {
            speech.window.orderFrontRegardless()
        }
        self.speech = speech
    }

    /// Opaque area of every frame of the shown action, so the bubble does not bob with each frame.
    private var poseRect: NSRect {
        guard let pose = shownPose else { return hitRect }
        let union = pose.frames.map { $0.hitRect(in: pose.frame, scale: pose.pixelScale) }.filter { !$0.isEmpty }
            .reduce(NSRect.null) { $0.union($1) }
        return union.isNull ? hitRect : union
    }

    private var backingScale: Int {
        Int((Self.primaryScreen?.backingScaleFactor ?? 2).rounded())
    }
}

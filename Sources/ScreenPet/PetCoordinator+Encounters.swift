import AppKit
import ScreenPetCore

/// The coordinator's encounter bookkeeping: the cooldowns, the one greeting in progress, the exchange its pets say
/// and the bubbles it asked for.
struct EncounterBook {
    var rules = EncounterRules()
    var session: EncounterSession?
    /// One deck for every pet, in memory only, so each meeting says something new.
    var deck = GreetingDeck(rng: SystemRandomNumberGenerator())
    /// The exchange the session in progress says, drawn at its first line, so a meeting that says nothing
    /// uses up no card.
    var exchange: GreetingExchange?
    /// The bubble each pet said for the session in progress, so "speaking" means that bubble and no other.
    var bubbles: [String: SpeechSession] = [:]
}

/// Encounters: after every tick, two free pets whose visible areas came close greet each other; the first-run
/// tour's guide never does. The rules (`EncounterRules`) and the order of the greeting (`EncounterSession`) live
/// in the core; this extension only
/// feeds them what the controllers show and carries out the session's commands on the controllers' engines.
/// One session runs at a time. It is created and first stepped on the tick its pair was found, from the same
/// engine state, so both `beginEncounter` calls see what the candidates saw.
extension PetCoordinator {
    func stepEncounters(now: TimeInterval) {
        if encounters.session == nil {
            guard controllers.count >= 2, !presence.current.isAway else { return }
            let candidates = encounterCandidates()
            guard candidates.count >= 2,
                  let pair = encounters.rules.pair(among: candidates, now: now, isUserAway: presence.current.isAway)
            else { return }
            encounters.session = EncounterSession(left: pair.left, right: pair.right, start: now)
            encounters.bubbles = [:]
        }
        guard var session = encounters.session else { return }
        let commands = session.step(now: now, left: side(of: session.left, now: now),
                                    right: side(of: session.right, now: now),
                                    bubblesEnabled: settings.speechBubbles)
        encounters.session = session
        for command in commands {
            carryOut(command, in: session, now: now)
        }
    }

    // MARK: - Observing

    /// Every shown pet with a visible area on the encounter floor; free to greet when its engine allows it and
    /// the user is not holding it.
    private func encounterCandidates() -> [EncounterCandidate] {
        guard let floor = PetController.primaryScreen?.frame else { return [] }
        let guide = tourGuide
        return controllers.compactMap { id, controller in
            // The tour's guide is busy guiding: never a candidate.
            guard id != guide, let engine = controller.engine,
                  let span = encounterSpan(of: controller, floor: floor) else {
                return nil
            }
            let isFree = engine.canEncounter && !controller.isDragging && !controller.isPressed
            return EncounterCandidate(id: id, opaqueMinX: Double(span.minX), opaqueMaxX: Double(span.maxX),
                                      canEncounter: isFree)
        }
    }

    /// The drawn frame's visible pixels (they follow the sprite's flip), when the pet is on the encounter floor.
    /// `EncounterRules` compares only x, so every pet it sees must stand on one floor. Today every pet walks on
    /// the primary screen (`PetController.primaryScreen`); this is the one place to change for several floors.
    private func encounterSpan(of controller: PetController, floor: NSRect) -> NSRect? {
        guard controller.window.isVisible, !controller.hitRect.isEmpty, floor.intersects(controller.hitRect) else {
            return nil
        }
        return controller.hitRect
    }

    /// What the session needs to know about one pet this tick. A pet that is gone, hidden or held, or whose
    /// engine left the encounter, or any pet while the user is away, is not present.
    private func side(of id: String, now: TimeInterval) -> EncounterSession.Side {
        guard let controller = controllers[id], let engine = controller.engine else {
            return EncounterSession.Side(isPresent: false, phase: nil, isSpeaking: false, floorIsFree: false)
        }
        let phase = engine.snapshot.encounter
        let isShown = controller.pet != nil && controller.window.isVisible && !settings.isHidden
        // A pet that became the tour's guide mid-greeting leaves it.
        let isPresent = isShown && phase != nil && !controller.isDragging && !presence.current.isAway
            && id != tourGuide
        let isSpeaking = encounters.bubbles[id].map { controller.speech?.session == $0 } ?? false
        // The pet's own bubble blocks it too: a greeting is never said over it, so it would be lost.
        let othersHold = controllers.values.contains { $0 !== controller && speechFloor.arbiter.holds($0.label, now: now) }
        let floorIsFree = controller.speech == nil && !othersHold
        return EncounterSession.Side(isPresent: isPresent, phase: phase, isSpeaking: isSpeaking, floorIsFree: floorIsFree)
    }

    // MARK: - Carrying out

    private func carryOut(_ command: EncounterSession.Command, in session: EncounterSession, now: TimeInterval) {
        switch command {
        case let .begin(pet, facing):
            _ = controllers[pet]?.engine?.beginEncounter(facing: facing, maxHold: EncounterSession.engineHold)
        case let .say(pet, event, otherPet):
            // The reply answers the opener; after a skipped opener the right pet says the opener itself.
            let exchange = encounters.exchange
                ?? encounters.deck.draw(language: L10n.currentLanguage, hour: presence.current.hour)
            encounters.exchange = exchange
            let line = event == .greetingReply ? exchange.reply : exchange.opener
            let text = line.text(addressing: names[otherPet], canDraw: PetController.canDraw)
            if let bubble = controllers[pet]?.say(event, pool: [text]) {
                encounters.bubbles[pet] = bubble
            }
        case let .end(pet, leave):
            controllers[pet]?.engine?.endEncounter(leave: leave)
        case let .finished(recorded):
            // The reply bubble is left to close on its own while its pet walks off.
            if recorded {
                encounters.rules.record(session.left, session.right, now: now)
            }
            encounters.session = nil
            encounters.exchange = nil
            encounters.bubbles = [:]
        }
    }
}

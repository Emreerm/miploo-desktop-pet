import XCTest
@testable import ScreenPetCore

/// Two pets in a 600 pt range for two simulated hours, greeting through `EncounterRules` and `EncounterSession`
/// as the app would: the pets still get somewhere, cooldowns hold, no pet turns while it moves, and every meeting
/// says an exchange not said before.
final class EncounterSimulationTests: XCTestCase {
    private typealias Engine = BehaviorEngine<SplitMix64>
    private static let dt = 1.0 / 30.0
    private static let ticks = 2 * 3600 * 30
    /// Pet width 80 pt: the visible area is x ± 40, so x in 40...560 keeps it within 0...600.
    private static let halfWidth = 40.0
    private static let minX = 40.0
    private static let maxX = 560.0
    private static let bubbleLife = 3.0
    private static let ids = ["a", "b"]

    private struct Greeting {
        let left: String
        let right: String
        let start: TimeInterval
        /// When the pair was recorded: the cooldowns run from here.
        let recorded: TimeInterval
    }

    private struct Outcome {
        /// Per pet: ticks on which it moved, and ticks on which it was awake.
        var moved = [0, 0]
        var awake = [0, 0]
        /// Per pet: awake ticks spent in an encounter.
        var inEncounter = [0, 0]
        var greetings: [Greeting] = []
        /// The exchange of every session in which a line was said, in order.
        var exchangesSaid: [String] = []
        var longestSession: TimeInterval = 0
        var badTurns = 0
        /// Sessions that ended with both pets still present, and those in which both lines were said.
        var uninterrupted = 0
        var bothSaid = 0
        /// First moving steps after an encounter, and those that did not head away from the partner
        /// although the edge that way was at least 160 pt off.
        var leaves = 0
        var wrongLeaves = 0

        func movingShare(_ pet: Int) -> Double {
            Double(moved[pet]) / Double(max(awake[pet], 1))
        }
    }

    /// The app's side of the encounter, without AppKit: engines, a speech layer whose bubbles last 3 s,
    /// the rules and at most one session.
    private struct World {
        var engines: [Engine]
        var bubbleEnds: [TimeInterval] = [-1, -1]
        var rules = EncounterRules()
        var session: EncounterSession?
        /// One deck for both pets, as on the coordinator; the session's exchange is drawn at its first line.
        var deck: GreetingDeck<SplitMix64>
        var exchange: GreetingExchange?
        var sessionStart: TimeInterval = 0
        var saysThisSession = 0
        var endsThisSession = 0
        /// Per pet: the way it was asked to leave, until its first moving step.
        var pendingLeave: [Facing?] = [nil, nil]

        func side(_ pet: Int, now: TimeInterval) -> EncounterSession.Side {
            let other = 1 - pet
            return EncounterSession.Side(isPresent: engines[pet].snapshot.encounter != nil,
                                         phase: engines[pet].snapshot.encounter,
                                         isSpeaking: now < bubbleEnds[pet],
                                         floorIsFree: now >= bubbleEnds[other])
        }

        func candidates() -> [EncounterCandidate] {
            engines.indices.map { pet in
                let x = engines[pet].snapshot.x
                return EncounterCandidate(id: EncounterSimulationTests.ids[pet],
                                          opaqueMinX: x - EncounterSimulationTests.halfWidth,
                                          opaqueMaxX: x + EncounterSimulationTests.halfWidth,
                                          canEncounter: engines[pet].canEncounter)
            }
        }

        mutating func carryOut(_ commands: [EncounterSession.Command], now: TimeInterval, language: String,
                               outcome: inout Outcome) {
            for command in commands {
                switch command {
                case let .begin(pet, facing):
                    _ = engines[index(pet)].beginEncounter(facing: facing, maxHold: EncounterSession.engineHold)
                case let .say(pet, _, _):
                    if exchange == nil { exchange = deck.draw(language: language, hour: 10 + Int(now / 3600)) }
                    bubbleEnds[index(pet)] = now + EncounterSimulationTests.bubbleLife
                    saysThisSession += 1
                case let .end(pet, leave):
                    engines[index(pet)].endEncounter(leave: leave)
                    pendingLeave[index(pet)] = leave
                    endsThisSession += 1
                case let .finished(recorded):
                    guard let session else { continue }
                    if recorded {
                        rules.record(session.left, session.right, now: now)
                        outcome.greetings.append(Greeting(left: session.left, right: session.right,
                                                          start: sessionStart, recorded: now))
                    }
                    outcome.longestSession = max(outcome.longestSession, now - sessionStart)
                    if endsThisSession == 2 {
                        outcome.uninterrupted += 1
                        if saysThisSession == 2 { outcome.bothSaid += 1 }
                    }
                    if saysThisSession > 0, let exchange { outcome.exchangesSaid.append(exchange.id) }
                    exchange = nil
                    saysThisSession = 0
                    endsThisSession = 0
                    self.session = nil
                }
            }
        }

        private func index(_ id: String) -> Int {
            EncounterSimulationTests.ids.firstIndex(of: id) ?? 0
        }
    }

    private func timings() -> [PetAction: ActionTiming] {
        Dictionary(uniqueKeysWithValues: PetAction.allCases.map {
            ($0, ActionTiming(frameCount: $0.expectedFrameCount, fps: $0.defaultFPS))
        })
    }

    /// The simulated clock starts at 10:00, so the two hours cross from morning into the day.
    private func simulate(seed: UInt64, encounters: Bool, language: String = "tr") -> Outcome {
        var world = World(engines: [
            Engine(actions: timings(), startX: 150, rng: SplitMix64(seed: seed)),
            Engine(actions: timings(), startX: 420, rng: SplitMix64(seed: seed &+ 1000)),
        ], deck: GreetingDeck(rng: SplitMix64(seed: seed &+ 2000)))
        var outcome = Outcome()
        var lastSteps = [0.0, 0.0]
        for tick in 0..<Self.ticks {
            let now = Double(tick) * Self.dt
            for pet in 0..<2 {
                let before = world.engines[pet].snapshot
                world.engines[pet].tick(dt: Self.dt, minX: Self.minX, maxX: Self.maxX)
                let after = world.engines[pet].snapshot
                let step = abs(after.x - before.x)
                // Tick 0 picks the first step's facing as the pet sets off; that is not a turn.
                if tick > 0, after.facing != before.facing, step != 0 || lastSteps[pet] != 0 {
                    outcome.badTurns += 1
                }
                if after.action != .sleep { outcome.awake[pet] += 1 }
                if after.action != .sleep, after.encounter != nil { outcome.inEncounter[pet] += 1 }
                if step != 0 { outcome.moved[pet] += 1 }
                if step != 0, let leave = world.pendingLeave[pet] {
                    checkLeave(leave, from: before.x, facing: after.facing, outcome: &outcome)
                    world.pendingLeave[pet] = nil
                }
                lastSteps[pet] = step
            }
            guard encounters else { continue }
            if world.session == nil,
               let pair = world.rules.pair(among: world.candidates(), now: now, isUserAway: false) {
                world.session = EncounterSession(left: pair.left, right: pair.right, start: now)
                world.sessionStart = now
                world.pendingLeave = [nil, nil]
            }
            guard var session = world.session else { continue }
            let commands = session.step(now: now, left: world.side(0, now: now), right: world.side(1, now: now),
                                        bubblesEnabled: true)
            world.session = session
            world.carryOut(commands, now: now, language: language, outcome: &outcome)
        }
        return outcome
    }

    /// The first moving step after an encounter heads `leave`, unless the edge that way is within 160 pt.
    private func checkLeave(_ leave: Facing, from x: Double, facing: Facing, outcome: inout Outcome) {
        let room = leave == .right ? Self.maxX - x : x - Self.minX
        guard room >= 160 else { return }
        outcome.leaves += 1
        if facing != leave { outcome.wrongLeaves += 1 }
    }

    func testTwoHoursOfTwoPetsMeeting() {
        for seed in UInt64(1)...5 {
            let outcome = simulate(seed: seed, encounters: true)
            let baseline = simulate(seed: seed, encounters: false)
            XCTAssertEqual(outcome.badTurns, 0, "turned on a tick after moving, seed \(seed)")
            XCTAssertGreaterThanOrEqual(outcome.greetings.count, 5, "seed \(seed)")
            // 2 h / 180 s = 40 pair cooldowns, so at most 41 greetings.
            XCTAssertLessThanOrEqual(outcome.greetings.count, 41, "seed \(seed)")
            for pet in 0..<2 {
                let share = Double(outcome.inEncounter[pet]) / Double(max(outcome.awake[pet], 1))
                XCTAssertLessThanOrEqual(share, 0.06, "pet \(pet) in encounters, seed \(seed)")
            }
            XCTAssertLessThanOrEqual(outcome.longestSession, EncounterSession.maxHold + Self.dt + 1e-9, "seed \(seed)")
            // Two pets in 600 pt rest a lot even alone: without encounters they move on 26–30% of their awake
            // ticks, so the plan's 30% cannot hold for honest reasons. Encounters may cost at most a third of it.
            for pet in 0..<2 {
                XCTAssertGreaterThanOrEqual(outcome.movingShare(pet), baseline.movingShare(pet) * 2 / 3,
                                            "pet \(pet) seed \(seed)")
            }
            XCTAssertGreaterThanOrEqual(Double(outcome.bothSaid), 0.9 * Double(outcome.uninterrupted),
                                        "both lines before leaving, seed \(seed)")
            XCTAssertGreaterThan(outcome.uninterrupted, 0, "seed \(seed)")
            XCTAssertGreaterThan(outcome.leaves, 0, "seed \(seed)")
            XCTAssertEqual(outcome.wrongLeaves, 0, "left toward the partner, seed \(seed)")
            assertCooldowns(outcome.greetings, seed: seed)
            XCTAssertGreaterThanOrEqual(outcome.exchangesSaid.count, outcome.bothSaid, "seed \(seed)")
            XCTAssertEqual(Set(outcome.exchangesSaid).count, outcome.exchangesSaid.count,
                           "an exchange said twice, seed \(seed): \(outcome.exchangesSaid)")
        }
    }

    /// English too: two hours of meetings never say an exchange twice.
    func testTwoHoursOfMeetingsNeverRepeatAnEnglishExchange() {
        for seed in UInt64(1)...5 {
            let said = simulate(seed: seed, encounters: true, language: "en").exchangesSaid
            XCTAssertGreaterThanOrEqual(said.count, 5, "seed \(seed)")
            XCTAssertEqual(Set(said).count, said.count, "seed \(seed): \(said)")
        }
    }

    private func assertCooldowns(_ greetings: [Greeting], seed: UInt64) {
        for (index, later) in greetings.enumerated() {
            for earlier in greetings[..<index] {
                // Literal values, not the constants under test.
                let gap = later.start - earlier.recorded
                XCTAssertGreaterThanOrEqual(gap, 180, "pair twice, seed \(seed)")
                let shared = Set([earlier.left, earlier.right]).intersection([later.left, later.right])
                if !shared.isEmpty {
                    XCTAssertGreaterThanOrEqual(gap, 60, "pet twice, seed \(seed)")
                }
            }
        }
    }
}

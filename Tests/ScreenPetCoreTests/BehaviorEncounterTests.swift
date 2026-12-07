import XCTest
@testable import ScreenPetCore

/// Two pets meeting: brake to a stop, turn only once standing, hold, then leave.
final class BehaviorEncounterTests: XCTestCase {
    private typealias Engine = BehaviorEngine<SplitMix64>
    private static let dt = 1.0 / 30.0
    private static let walkDeceleration = 40 / SpeedRamp.rampTime
    private static let runDeceleration = 110 / SpeedRamp.rampTime

    private func timings(_ actions: [PetAction]) -> [PetAction: ActionTiming] {
        Dictionary(uniqueKeysWithValues: actions.map {
            ($0, ActionTiming(frameCount: $0.expectedFrameCount, fps: $0.defaultFPS))
        })
    }

    private func engine(_ actions: [PetAction] = PetAction.allCases, startX: Double = 500, seed: UInt64 = 42) -> Engine {
        BehaviorEngine(actions: timings(actions), startX: startX, rng: SplitMix64(seed: seed))
    }

    /// Ticks at 30 Hz for `seconds` or until `until` holds. Fails when the pet turns on a tick that moved
    /// or right after one, or loses speed faster than `maxDrop` points per tick while in routine mode.
    @discardableResult
    private func run(
        _ e: inout Engine, seconds: Double, hovered: Bool? = nil, maxDrop: Double = 1.5 * runDeceleration * dt * dt,
        until: (Engine) -> Bool = { _ in false },
        check: (BehaviorSnapshot, BehaviorSnapshot) -> Void = { _, _ in },
        file: StaticString = #filePath, line: UInt = #line
    ) -> Double {
        var previous = e.snapshot
        var lastStep = 0.0
        var t = 0.0
        for _ in 0..<Int((seconds / Self.dt).rounded()) {
            if let hovered { e.setHovered(hovered) }
            e.tick(dt: Self.dt, minX: 0, maxX: 1000)
            t += Self.dt
            let s = e.snapshot
            let step = abs(s.x - previous.x)
            if s.mode == .routine, previous.mode == .routine {
                XCTAssertLessThanOrEqual(lastStep - step, maxDrop, "sudden stop", file: file, line: line)
            }
            if s.facing != previous.facing {
                XCTAssertEqual(lastStep, 0, "turned right after moving", file: file, line: line)
                XCTAssertEqual(step, 0, "turned while moving", file: file, line: line)
            }
            check(previous, s)
            previous = s
            lastStep = step
            if until(e) { break }
        }
        return t
    }

    /// A pet walking at full speed, far from both edges, facing `facing`.
    private func walking(_ facing: Facing) -> Engine {
        for seed in UInt64(0)..<200 {
            var e = engine(seed: seed)
            run(&e, seconds: 1)
            if e.snapshot.action == .walk, e.snapshot.facing == facing, e.speedFactor == 1,
               e.duration - e.snapshot.elapsedInAction > 1 {
                return e
            }
        }
        XCTFail("no walking pet facing \(facing)")
        return engine()
    }

    /// A pet standing in the pause after being placed at `x`.
    private func standing(at x: Double = 500, _ actions: [PetAction] = PetAction.allCases) -> Engine {
        var e = engine(actions)
        run(&e, seconds: 0.5)
        e.place(x: x)
        run(&e, seconds: 0.5)
        return e
    }

    private func opposite(_ facing: Facing) -> Facing {
        facing == .right ? .left : .right
    }

    // MARK: - Who can greet

    func testCanEncounterTable() {
        XCTAssertTrue(walking(.right).canEncounter, "walking")
        XCTAssertTrue(standing().canEncounter, "standing idle")
        XCTAssertTrue(standing(at: 500, [.walk]).canEncounter, "standing on the held walk frame")

        var running = engine()
        run(&running, seconds: 0.1)
        running.begin(.sprint)
        run(&running, seconds: 0.5)
        XCTAssertEqual(running.snapshot.action, .run)
        XCTAssertTrue(running.canEncounter, "running")

        for (name, e) in refusingPets() {
            XCTAssertFalse(e.canEncounter, name)
        }
    }

    /// Pets that must not greet, by state.
    private func refusingPets() -> [(String, Engine)] {
        var stretching = engine()
        stretching.begin(.nap)
        var sleeping = engine()
        sleeping.begin(.nap)
        sleeping.tick(dt: 1.5, minX: 0, maxX: 1000)
        var sitting = engine()
        sitting.begin(.rest)
        sitting.tick(dt: 2.5, minX: 0, maxX: 1000)
        var falling = engine()
        falling.drop(x: 300, height: 500)
        var petted = engine()
        run(&petted, seconds: 0.5, hovered: true)
        var awayWalking = walking(.right)
        awayWalking.setUserAway(true)
        var awaySleeping = engine()
        awaySleeping.setUserAway(true)
        run(&awaySleeping, seconds: 30, until: { $0.snapshot.isAwaySleeping })
        var greeting = standing()
        XCTAssertTrue(greeting.beginEncounter(facing: .left, maxHold: 4))
        XCTAssertEqual(stretching.snapshot.action, .stretch)
        XCTAssertEqual(sleeping.snapshot.action, .sleep)
        XCTAssertEqual(sitting.snapshot.action, .sit)
        XCTAssertEqual(petted.snapshot.mode, .petted)
        XCTAssertTrue(awaySleeping.snapshot.isAwaySleeping)
        return [
            ("stretching", stretching), ("sleeping", sleeping), ("sitting", sitting), ("falling", falling),
            ("petted", petted), ("away, still walking", awayWalking), ("away, asleep", awaySleeping),
            ("already greeting", greeting),
        ]
    }

    func testRefusedEncounterChangesNothing() {
        for (name, refusing) in refusingPets() {
            var asked = refusing
            var twin = refusing
            XCTAssertFalse(asked.beginEncounter(facing: .left, maxHold: 4), name)
            for _ in 0..<300 {
                asked.tick(dt: Self.dt, minX: 0, maxX: 1000)
                twin.tick(dt: Self.dt, minX: 0, maxX: 1000)
                XCTAssertEqual(asked.snapshot, twin.snapshot, name)
            }
        }
    }

    func testInvalidMaxHoldIsRefused() {
        for hold in [-1.0, .nan, .infinity] {
            var e = standing()
            let before = e.snapshot
            XCTAssertFalse(e.beginEncounter(facing: .left, maxHold: hold), "\(hold)")
            XCTAssertEqual(e.snapshot, before)
        }
    }

    // MARK: - Braking and turning

    /// Brakes from `facing` with `deceleration`, then stands and turns; returns the braking distance.
    private func brakeAndTurn(_ e: inout Engine, deceleration: Double, line: UInt = #line) -> Double {
        let facing = e.snapshot.facing
        let start = e.snapshot.x
        XCTAssertTrue(e.beginEncounter(facing: opposite(facing), maxHold: 4), line: line)
        XCTAssertEqual(e.snapshot.encounter, .braking, line: line)
        XCTAssertEqual(e.snapshot.facing, facing, "no turn while moving", line: line)
        let braking = run(&e, seconds: 2, maxDrop: deceleration * Self.dt * Self.dt + 1e-9,
                          until: { $0.snapshot.encounter == .facing }, check: { before, after in
            if after.encounter == .braking { XCTAssertEqual(after.facing, facing, line: line) }
            if after.x != before.x { XCTAssertEqual(after.encounter, .braking, line: line) }
        }, line: line)
        XCTAssertEqual(e.snapshot.encounter, .facing, line: line)
        XCTAssertEqual(e.snapshot.facing, opposite(facing), line: line)
        XCTAssertEqual(e.snapshot.action, .idle, "stands", line: line)
        XCTAssertLessThanOrEqual(braking, SpeedRamp.rampTime + 3 * Self.dt, line: line)
        return abs(e.snapshot.x - start)
    }

    func testWalkingPetBrakesWithTheRampDecelerationThenTurns() {
        for facing in [Facing.left, .right] {
            var e = walking(facing)
            let distance = brakeAndTurn(&e, deceleration: Self.walkDeceleration)
            // From 40 pt/s at 40/0.3 pt/s²: 6 pt, give or take one tick of travel.
            XCTAssertEqual(distance, 6, accuracy: 40 * Self.dt)
            let x = e.snapshot.x
            run(&e, seconds: 3, check: { _, after in
                XCTAssertEqual(after.x, x)
                XCTAssertEqual(after.encounter, .facing)
                XCTAssertEqual(after.facing, self.opposite(facing))
            })
        }
    }

    func testRunningPetBrakesWithTheRampDeceleration() {
        var e = engine()
        run(&e, seconds: 0.1)
        e.begin(.sprint)
        run(&e, seconds: 0.6)
        XCTAssertEqual(e.snapshot.action, .run)
        XCTAssertEqual(e.speedFactor, 1)
        let distance = brakeAndTurn(&e, deceleration: Self.runDeceleration)
        XCTAssertEqual(distance, 110 * SpeedRamp.rampTime / 2, accuracy: 110 * Self.dt)
    }

    func testStandingPetTurnsAtOnce() {
        for actions in [PetAction.allCases, [.walk]] {
            var e = standing(at: 500, actions)
            let facing = e.snapshot.facing
            let x = e.snapshot.x
            XCTAssertTrue(e.beginEncounter(facing: opposite(facing), maxHold: 4))
            XCTAssertEqual(e.snapshot.encounter, .facing)
            XCTAssertEqual(e.snapshot.facing, opposite(facing))
            run(&e, seconds: 2, check: { _, after in XCTAssertEqual(after.x, x) })
        }
    }

    /// The edge 3 pt ahead of a pet that needs 6 pt to stop: it brakes into the edge and stops there.
    func testBrakingStopsAtTheEdge() {
        for facing in [Facing.left, .right] {
            var e = walking(facing)
            let edge = e.snapshot.x + (facing == .right ? 3 : -3)
            let range = facing == .right ? (0.0, edge) : (edge, 1000.0)
            XCTAssertTrue(e.beginEncounter(facing: opposite(facing), maxHold: 4))
            for _ in 0..<30 {
                let before = e.snapshot
                e.tick(dt: Self.dt, minX: range.0, maxX: range.1)
                XCTAssertGreaterThanOrEqual(e.snapshot.x, range.0)
                XCTAssertLessThanOrEqual(e.snapshot.x, range.1)
                if e.snapshot.x != before.x { XCTAssertEqual(e.snapshot.facing, facing) }
            }
            XCTAssertEqual(e.snapshot.x, edge)
            XCTAssertEqual(e.snapshot.encounter, .facing)
            XCTAssertEqual(e.snapshot.facing, opposite(facing))
        }
    }

    // MARK: - Ending

    func testMaxHoldEndsTheEncounterAndLeavesTheWayItFacedBefore() {
        var e = walking(.right)
        XCTAssertTrue(e.beginEncounter(facing: .left, maxHold: 4))
        let held = run(&e, seconds: 10, until: { $0.snapshot.encounter == nil })
        XCTAssertEqual(held, 4, accuracy: Self.dt + 1e-9)
        XCTAssertTrue(e.isPausing)
        XCTAssertEqual(e.snapshot.action, .idle)
        run(&e, seconds: 120, until: { $0.speedFactor > 0 })
        XCTAssertEqual(e.snapshot.facing, .right, "leaves the way it faced before the encounter")
    }

    /// Facing of the first moving step after `endEncounter(leave:)` for a pet standing at `x`.
    private func firstMoveFacing(at x: Double, leave: Facing, seed: UInt64) -> Facing {
        var e = engine(seed: seed)
        run(&e, seconds: 0.5)
        e.place(x: x)
        run(&e, seconds: 0.1)
        XCTAssertTrue(e.beginEncounter(facing: opposite(leave), maxHold: 4))
        run(&e, seconds: 1)
        e.endEncounter(leave: leave)
        XCTAssertNil(e.snapshot.encounter)
        XCTAssertTrue(e.isPausing)
        run(&e, seconds: 300, until: { $0.speedFactor > 0 })
        return e.snapshot.facing
    }

    func testFirstMoveAfterTheEncounterHeadsLeave() {
        for seed in UInt64(0)..<30 {
            XCTAssertEqual(firstMoveFacing(at: 500, leave: .left, seed: seed), .left, "seed \(seed)")
            XCTAssertEqual(firstMoveFacing(at: 500, leave: .right, seed: seed), .right, "seed \(seed)")
        }
    }

    func testLeaveIsIgnoredWithTheEdgeWithin160Points() {
        for seed in UInt64(0)..<30 {
            XCTAssertEqual(firstMoveFacing(at: 100, leave: .left, seed: seed), .right, "seed \(seed)")
            XCTAssertEqual(firstMoveFacing(at: 900, leave: .right, seed: seed), .left, "seed \(seed)")
        }
    }

    func testEndEncounterPausesOneToTwoSeconds() {
        for seed in UInt64(0)..<20 {
            var e = engine(seed: seed)
            run(&e, seconds: 0.5)
            e.place(x: 500)
            XCTAssertTrue(e.beginEncounter(facing: .left, maxHold: 4))
            run(&e, seconds: 1)
            e.endEncounter(leave: .right)
            let x = e.snapshot.x
            let pause = run(&e, seconds: 5, until: { !$0.isPausing }, check: { _, after in
                if after.encounter == nil, after.action == .idle, after.elapsedInAction > 0 {
                    XCTAssertEqual(after.x, x)
                }
            })
            XCTAssertGreaterThanOrEqual(pause, 1 - 1e-9, "seed \(seed)")
            XCTAssertLessThanOrEqual(pause, 2 + Self.dt, "seed \(seed)")
        }
    }

    /// Ended while still braking: the pet brakes to a stop first, keeping its facing, then pauses.
    func testEndWhileBrakingStillBrakes() {
        var e = walking(.right)
        XCTAssertTrue(e.beginEncounter(facing: .left, maxHold: 4))
        e.endEncounter(leave: .left)
        XCTAssertEqual(e.snapshot.encounter, .braking)
        run(&e, seconds: 1, maxDrop: Self.walkDeceleration * Self.dt * Self.dt + 1e-9,
            until: { $0.snapshot.encounter == nil }, check: { _, after in
            XCTAssertEqual(after.facing, .right)
        })
        XCTAssertNil(e.snapshot.encounter)
        XCTAssertTrue(e.isPausing)
    }

    func testEndEncounterOutsideAnEncounterDoesNothing() {
        var e = walking(.right)
        var twin = e
        e.endEncounter(leave: .left)
        for _ in 0..<600 {
            e.tick(dt: Self.dt, minX: 0, maxX: 1000)
            twin.tick(dt: Self.dt, minX: 0, maxX: 1000)
            XCTAssertEqual(e.snapshot, twin.snapshot)
        }
    }

    func testEncounterIsNeitherARoutineNorANap() {
        var e = engine()
        e.begin(.nap)
        run(&e, seconds: 200, until: { $0.snapshot.routine != .nap })
        XCTAssertEqual(e.timeSinceNap, 0, accuracy: 1)
        let routine = e.snapshot.routine
        run(&e, seconds: 0.1)
        guard e.canEncounter else { return XCTFail("pet should be able to greet") }
        let sinceNap = e.timeSinceNap
        XCTAssertTrue(e.beginEncounter(facing: .left, maxHold: 4))
        run(&e, seconds: 1)
        e.endEncounter(leave: .right)
        XCTAssertEqual(e.snapshot.routine, routine)
        XCTAssertEqual(e.timeSinceNap, sinceNap + 1, accuracy: 1e-6)
        run(&e, seconds: 10, until: { !$0.isPausing })
        XCTAssertNotEqual(e.snapshot.routine, routine, "the routine before still counts as the last one")
    }

    // MARK: - Review Focus 4: interrupted

    private enum Phase: CaseIterable { case braking, holding, reply }

    /// An engine in `phase` of an encounter, with a twin partner that greets alongside it.
    private func greeting(_ phase: Phase) -> (Engine, Engine) {
        var a = walking(.right)
        var b = standing(at: 520)
        XCTAssertTrue(a.beginEncounter(facing: .left, maxHold: 4))
        XCTAssertTrue(b.beginEncounter(facing: .left, maxHold: 4))
        let seconds: Double
        switch phase {
        case .braking: seconds = 0.1
        case .holding: seconds = 1
        case .reply: seconds = 2.5
        }
        for _ in 0..<Int((seconds / Self.dt).rounded()) {
            a.tick(dt: Self.dt, minX: 0, maxX: 1000)
            b.tick(dt: Self.dt, minX: 0, maxX: 1000)
        }
        XCTAssertEqual(a.snapshot.encounter, phase == .braking ? .braking : .facing)
        return (a, b)
    }

    /// The partner ends its side when told, and is back in its routines' pause on the next tick.
    private func partnerResumes(_ b: inout Engine, line: UInt = #line) {
        b.endEncounter(leave: .right)
        XCTAssertNil(b.snapshot.encounter, line: line)
        b.tick(dt: Self.dt, minX: 0, maxX: 1000)
        XCTAssertNil(b.snapshot.encounter, line: line)
        XCTAssertTrue(b.isPausing, line: line)
        XCTAssertEqual(b.snapshot.mode, .routine, line: line)
    }

    /// No stale hold: the interrupted pet never re-enters the encounter, and a late end changes nothing.
    private func noStaleHold(_ a: inout Engine, line: UInt = #line) {
        var twin = a
        a.endEncounter(leave: .left)
        for _ in 0..<Int(10 / Self.dt) {
            a.tick(dt: Self.dt, minX: 0, maxX: 1000)
            twin.tick(dt: Self.dt, minX: 0, maxX: 1000)
            XCTAssertNil(a.snapshot.encounter, line: line)
            XCTAssertEqual(a.snapshot, twin.snapshot, line: line)
        }
    }

    func testPlaceEndsTheEncounter() {
        for phase in Phase.allCases {
            var (a, b) = greeting(phase)
            a.place(x: 300)
            XCTAssertNil(a.snapshot.encounter, "\(phase)")
            XCTAssertEqual(a.snapshot.x, 300)
            partnerResumes(&b)
            noStaleHold(&a)
        }
    }

    func testDropEndsTheEncounter() {
        for phase in Phase.allCases {
            var (a, b) = greeting(phase)
            a.drop(x: 300, height: 200)
            XCTAssertNil(a.snapshot.encounter, "\(phase)")
            XCTAssertEqual(a.snapshot.mode, .falling)
            partnerResumes(&b)
            noStaleHold(&a)
        }
    }

    func testPettingEndsTheEncounter() {
        for phase in [Phase.holding, .reply] {
            var (a, b) = greeting(phase)
            run(&a, seconds: 0.5, hovered: true)
            XCTAssertEqual(a.snapshot.mode, .petted, "\(phase)")
            XCTAssertNil(a.snapshot.encounter, "\(phase)")
            partnerResumes(&b)
            run(&a, seconds: 1, hovered: false)
            noStaleHold(&a)
        }
    }

    /// Hover that began before the encounter turns into petting while the pet still brakes.
    func testPettingDuringTheBrakeEndsTheEncounter() {
        var a = walking(.right)
        var b = standing(at: 520)
        run(&a, seconds: 0.3, hovered: true)
        XCTAssertEqual(a.snapshot.mode, .routine)
        XCTAssertTrue(a.beginEncounter(facing: .left, maxHold: 4))
        XCTAssertTrue(b.beginEncounter(facing: .left, maxHold: 4))
        var phaseBeforePetting: EncounterPhase?
        for _ in 0..<30 where a.snapshot.mode == .routine {
            phaseBeforePetting = a.snapshot.encounter
            a.setHovered(true)
            a.tick(dt: Self.dt, minX: 0, maxX: 1000)
            b.tick(dt: Self.dt, minX: 0, maxX: 1000)
        }
        XCTAssertEqual(phaseBeforePetting, .braking)
        XCTAssertEqual(a.snapshot.mode, .petted)
        XCTAssertNil(a.snapshot.encounter)
        partnerResumes(&b)
        run(&a, seconds: 1, hovered: false)
        noStaleHold(&a)
    }

    func testAwayAfterTheEncounterSleepsOnceThePauseEnds() {
        var e = standing()
        XCTAssertTrue(e.beginEncounter(facing: .left, maxHold: 4))
        e.setUserAway(true)
        run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping })
        XCTAssertTrue(e.snapshot.isAwaySleeping)
        XCTAssertNil(e.snapshot.encounter)
    }
}

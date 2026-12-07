import XCTest
@testable import ScreenPetCore

/// Continuous motion between actions: direction momentum, stopping at edges, whole cycles and eased speed.
final class BehaviorTransitionTests: XCTestCase {
    private typealias Engine = BehaviorEngine<SplitMix64>
    private static let dt = 1.0 / 30.0
    private static let wide = 1440.0

    private func timings(_ actions: [PetAction]) -> [PetAction: ActionTiming] {
        Dictionary(uniqueKeysWithValues: actions.map {
            ($0, ActionTiming(frameCount: $0.expectedFrameCount, fps: $0.defaultFPS))
        })
    }

    private func engine(_ actions: [PetAction] = PetAction.allCases, startX: Double = 720, seed: UInt64 = 42) -> Engine {
        BehaviorEngine(actions: timings(actions), startX: startX, rng: SplitMix64(seed: seed))
    }

    private func cycle(of action: PetAction) -> Double {
        Double(action.expectedFrameCount) / action.defaultFPS
    }

    /// An engine paused at `x` that has seen the range `0...maxX`, so moving steps can use momentum.
    private func placed(at x: Double, maxX: Double = wide, seed: UInt64 = 42) -> Engine {
        var e = engine(seed: seed)
        e.place(x: x)
        e.tick(dt: 0.01, minX: 0, maxX: maxX)
        return e
    }

    /// Restarts `plan` until its first moving step faces `facing`.
    private func begin(_ e: inout Engine, _ routine: Routine, steps: [RoutineStep]? = nil, facing: Facing) {
        for _ in 0..<200 {
            e.begin(routine, steps: steps ?? routine.steps)
            if e.snapshot.facing == facing { return }
        }
        XCTFail("never faced \(facing)")
    }

    // MARK: - The owner's bug

    func testFacingNeverFlipsMidStrideInWideRange() {
        simulateFacing(range: Self.wide)
    }

    func testFacingNeverFlipsMidStrideInNarrowRange() {
        simulateFacing(range: 400)
    }

    /// 20 seeds, two simulated hours each at 30 Hz: facing changes only while standing, at least 3 s apart.
    private func simulateFacing(range: Double, line: UInt = #line) {
        let ticks = 2 * 3600 * 30
        for seed in UInt64(1)...20 {
            var e = engine(startX: range / 2, seed: seed)
            var previous = e.snapshot
            var movedLastTick = false
            var lastTurn = -Double.infinity
            var turns = 0
            var badTurns = 0
            var closeTurns = 0
            var outside = 0
            for i in 1...ticks {
                e.tick(dt: Self.dt, minX: 0, maxX: range)
                let s = e.snapshot
                let t = Double(i) * Self.dt
                if s.x < 0 || s.x > range { outside += 1 }
                let moved = s.x != previous.x
                if s.facing != previous.facing {
                    turns += 1
                    if movedLastTick || moved { badTurns += 1 }
                    if t - lastTurn < 3 { closeTurns += 1 }
                    lastTurn = t
                }
                movedLastTick = moved
                previous = s
            }
            XCTAssertGreaterThan(turns, 10, "seed \(seed)", line: line)
            XCTAssertEqual(badTurns, 0, "turned while moving, seed \(seed)", line: line)
            XCTAssertEqual(closeTurns, 0, "turns closer than 3 s, seed \(seed)", line: line)
            XCTAssertEqual(outside, 0, "left the range, seed \(seed)", line: line)
        }
    }

    // MARK: - Momentum

    func testMomentumTurnsOneMovingStartInFive() {
        var e = engine(startX: 0)
        e.tick(dt: 0.01, minX: -1e12, maxX: 1e12)
        var turns = 0
        for _ in 0..<2_000 {
            let before = e.snapshot.facing
            e.begin(.stroll)
            if e.snapshot.facing != before { turns += 1 }
        }
        XCTAssertEqual(Double(turns) / 2_000, 0.2, accuracy: 0.03)
    }

    func testNearAnEdgeThePetFacesAway() {
        for seed in UInt64(0)..<40 {
            for (x, away) in [(0.0, Facing.right), (80, .right), (159.9, .right),
                              (Self.wide, .left), (Self.wide - 80, .left), (Self.wide - 159.9, .left)] {
                for routine in [Routine.stroll, .sprint] {
                    var e = placed(at: x, seed: seed)
                    for _ in 0..<5 {
                        e.begin(routine)
                        XCTAssertEqual(e.snapshot.facing, away, "x \(x) seed \(seed) \(routine)")
                    }
                }
            }
        }
    }

    func testFirstStepKeepsRandomFacing() {
        let facings = Set((UInt64(0)..<40).map { engine(seed: $0).snapshot.facing })
        XCTAssertEqual(facings, [.left, .right])
    }

    func testWithoutAKnownRangeFacingIsKept() {
        for seed in UInt64(0)..<40 {
            var e = engine(seed: seed)
            let facing = e.snapshot.facing
            for _ in 0..<20 {
                e.begin(.stroll)
                XCTAssertEqual(e.snapshot.facing, facing)
            }
        }
    }

    // MARK: - Edges

    func testWalkingIntoTheEdgeStopsThereAndTurnsOnlyWhenMovingAgain() {
        var e = placed(at: Self.wide - 240)
        begin(&e, .stroll, steps: [RoutineStep(.walk, .seconds(20...20)), RoutineStep(.idle, .seconds(2...2))],
              facing: .right)
        var reachedTick: Int?
        for i in 0..<600 {
            e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
            if e.snapshot.x == Self.wide {
                reachedTick = i
                break
            }
            XCTAssertEqual(e.snapshot.action, .walk)
        }
        XCTAssertNotNil(reachedTick)
        XCTAssertEqual(e.snapshot.facing, .right, "keeps facing the edge")
        XCTAssertEqual(e.snapshot.action, .idle, "standing on the tick it arrives")
        XCTAssertEqual(e.snapshot.elapsedInAction, 0)

        var headedAway = false
        for _ in 0..<(30 * 600) {
            let before = e.snapshot
            e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
            let s = e.snapshot
            if s.x != before.x {
                XCTAssertLessThan(s.x, Self.wide)
                XCTAssertEqual(s.facing, .left)
                XCTAssertTrue(s.action == .walk || s.action == .run)
                headedAway = true
                break
            }
            if s.facing != before.facing {
                XCTAssertTrue(s.action == .walk || s.action == .run, "turns only when it starts moving")
            }
        }
        XCTAssertTrue(headedAway)
    }

    func testRunThatReachesTheEdgeSkipsTheSlowDownWalk() {
        var e = placed(at: Self.wide - 170)
        begin(&e, .sprint, facing: .right)
        let actions = playSprint(&e)
        XCTAssertEqual(actions, [.run, .idle])
        XCTAssertEqual(e.snapshot.x, Self.wide)
    }

    // MARK: - Whole cycles

    func testLoopingStepsEndOnWholeCycles() {
        for seed in UInt64(1)...4 {
            var e = engine(seed: seed)
            var previous = e.snapshot
            var checked = 0
            for _ in 0..<(30 * 60 * 30) {
                e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
                let s = e.snapshot
                defer { previous = s }
                let stoppedAtEdge = s.x == 0 || s.x == Self.wide
                guard s.elapsedInAction == 0, previous.action.loops, !previous.holdsFirstFrame,
                      !stoppedAtEdge else { continue }
                let ended = previous.elapsedInAction + Self.dt
                let cycles = ended / cycle(of: previous.action)
                let overshoot = (cycles - cycles.rounded(.down)) * cycle(of: previous.action)
                XCTAssertTrue(overshoot < Self.dt + 1e-6 || cycle(of: previous.action) - overshoot < 1e-6,
                              "\(previous.action) ended at \(ended) s, seed \(seed)")
                checked += 1
            }
            XCTAssertGreaterThan(checked, 50)
        }
    }

    func testDurationIsRoundedUpToWholeCycles() {
        var e = placed(at: 700)
        e.begin(.stroll, steps: [RoutineStep(.walk, .seconds(5...5)), RoutineStep(.idle, .seconds(2...2))])
        XCTAssertEqual(e.duration, 6 * cycle(of: .walk), accuracy: 1e-9)
        e.begin(.lookAround, steps: [RoutineStep(.idle, .seconds(3.1...3.1))])
        XCTAssertEqual(e.duration, 3 * cycle(of: .idle), accuracy: 1e-9)
    }

    func testHeldFramesAndPausesKeepTheirDrawnDuration() {
        var walkOnly = BehaviorEngine(actions: timings([.walk]), startX: 300, rng: SplitMix64(seed: 1))
        walkOnly.begin(.stroll, steps: [RoutineStep(.idle, .seconds(2.5...2.5))])
        XCTAssertTrue(walkOnly.snapshot.holdsFirstFrame)
        XCTAssertEqual(walkOnly.duration, 2.5, accuracy: 1e-12)

        var placedPet = engine()
        for _ in 0..<40 {
            placedPet.place(x: 300)
            let cycles = placedPet.duration / cycle(of: .idle)
            if abs(cycles - cycles.rounded()) > 1e-6 { return }
        }
        XCTFail("a place pause was rounded to whole cycles")
    }

    // MARK: - Eased speed

    private func walkStep(_ e: inout Engine, seconds: Double = 5) {
        e.begin(.stroll, steps: [RoutineStep(.walk, .seconds(seconds...seconds)), RoutineStep(.idle, .seconds(2...2))])
    }

    func testSpeedEasesInAndOut() {
        var e = engine(startX: 0)
        e.tick(dt: 0.01, minX: -1e9, maxX: 1e9)
        walkStep(&e)
        let duration = e.duration
        XCTAssertEqual(e.speedFactor, 0)
        e.tick(dt: 0.15, minX: -1e9, maxX: 1e9)
        XCTAssertEqual(e.speedFactor, 0.5, accuracy: 1e-9)
        e.tick(dt: 0.15, minX: -1e9, maxX: 1e9)
        XCTAssertEqual(e.speedFactor, 1, accuracy: 1e-9)
        e.tick(dt: duration - 0.6, minX: -1e9, maxX: 1e9)
        XCTAssertEqual(e.speedFactor, 1, accuracy: 1e-9)
        e.tick(dt: 0.15, minX: -1e9, maxX: 1e9)
        XCTAssertEqual(e.speedFactor, 0.5, accuracy: 1e-9)
        e.tick(dt: 0.1, minX: -1e9, maxX: 1e9)
        XCTAssertEqual(e.speedFactor, 0.05 / 0.3, accuracy: 1e-9)
        XCTAssertEqual(e.snapshot.action, .walk)
    }

    /// Plays one step from its start to its end and returns the distance travelled.
    private func travel(_ action: PetAction, seconds: Double, dt: Double) -> (distance: Double, duration: Double) {
        var e = engine(startX: 0)
        e.tick(dt: 0.01, minX: -1e9, maxX: 1e9)
        e.begin(.sprint, steps: [RoutineStep(action, .seconds(seconds...seconds)), RoutineStep(.idle, .seconds(2...2))])
        let duration = e.duration
        let start = e.snapshot.x
        while e.stepIndex == 0 {
            e.tick(dt: dt, minX: -1e9, maxX: 1e9)
        }
        return (abs(e.snapshot.x - start), duration)
    }

    func testStepDistanceIsFullSpeedTimesDurationLessTheRamps() {
        for (action, speed) in [(PetAction.walk, 40.0), (.run, 110.0)] {
            for seconds in [2.0, 4.3, 9.9] {
                let step = travel(action, seconds: seconds, dt: Self.dt)
                XCTAssertEqual(step.distance, speed * (step.duration - 0.3), accuracy: 1e-6, "\(action) \(seconds)")
            }
        }
    }

    func testTravelDoesNotDependOnTickRate() {
        for (action, seconds) in [(PetAction.walk, 6.2), (.run, 3.1)] {
            let fast = travel(action, seconds: seconds, dt: 1.0 / 30.0)
            let slow = travel(action, seconds: seconds, dt: 1.0 / 5.0)
            XCTAssertEqual(fast.distance, slow.distance, accuracy: 0.5, "\(action)")
        }
    }

    func testRampShapes() {
        let long = SpeedRamp(duration: 2)
        XCTAssertEqual(long.factor(at: 0), 0)
        XCTAssertEqual(long.factor(at: 0.15), 0.5, accuracy: 1e-12)
        XCTAssertEqual(long.factor(at: 1), 1)
        XCTAssertEqual(long.factor(at: 1.85), 0.5, accuracy: 1e-12)
        XCTAssertEqual(long.factor(at: 2), 0)
        XCTAssertEqual(long.distance(from: 0, to: 2), 1.7, accuracy: 1e-12)
        XCTAssertEqual(long.distance(from: 0, to: 0.3), 0.15, accuracy: 1e-12)
        XCTAssertEqual(long.distance(from: 1.7, to: 5), 0.15, accuracy: 1e-12)

        let short = SpeedRamp(duration: 0.4)
        XCTAssertEqual(short.factor(at: 0.1), short.factor(at: 0.3), accuracy: 1e-12)
        XCTAssertEqual(short.factor(at: 0.2), 0.2 / 0.3, accuracy: 1e-12)
        XCTAssertEqual(short.distance(from: 0, to: 0.4), 0.4 * 0.4 / 1.2, accuracy: 1e-12)

        XCTAssertEqual(SpeedRamp(duration: 0).distance(from: 0, to: 1), 0)
        XCTAssertEqual(SpeedRamp(duration: .nan).factor(at: 0.5), 0)
    }

    // MARK: - Routine shapes

    /// Plays the sprint just begun to its end and returns the action of each step; `check` sees every
    /// sprint snapshot. The next routine is never a sprint (no repeats).
    private func playSprint(_ e: inout Engine, check: (BehaviorSnapshot) -> Void = { _ in }) -> [PetAction] {
        var actions = [e.snapshot.action]
        var lastStep = e.stepIndex
        for _ in 0..<(30 * 30) {
            e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
            guard e.snapshot.routine == .sprint else { break }
            check(e.snapshot)
            if e.stepIndex != lastStep { actions.append(e.snapshot.action) }
            lastStep = e.stepIndex
        }
        return actions
    }

    func testSprintSlowsThroughAWalk() {
        XCTAssertEqual(Routine.sprint.steps, [
            RoutineStep(.run, .seconds(2...4)), RoutineStep(.walk, .playthrough), RoutineStep(.idle, .seconds(2...4)),
        ])
        var e = placed(at: 720)
        e.begin(.sprint)
        let facing = e.snapshot.facing
        XCTAssertEqual(playSprint(&e) { XCTAssertEqual($0.facing, facing) }, [.run, .walk, .idle])
    }

    func testRestEndsStanding() {
        XCTAssertEqual(Routine.rest.steps, [
            RoutineStep(.idle, .seconds(1...2)), RoutineStep(.sit, .seconds(6...15)), RoutineStep(.idle, .seconds(0.8...1.5)),
        ])
    }

    func testEveryRoutineEndsOnIdle() {
        for routine in Routine.allCases {
            XCTAssertEqual(routine.steps.last?.action, .idle, "\(routine)")
        }
    }

    func testWalkOnlyPetStrollsAndNeverStandsLongerThanThePause() {
        var e = engine([.walk], startX: 300)
        var still = 0.0
        var longest = 0.0
        var moving = 0
        for _ in 0..<(2 * 3600 * 30) {
            let before = e.snapshot.x
            e.tick(dt: Self.dt, minX: 0, maxX: 1000)
            XCTAssertEqual(e.snapshot.action, .walk)
            if e.snapshot.x == before {
                still += Self.dt
                longest = max(longest, still)
            } else {
                still = 0
                moving += 1
            }
        }
        XCTAssertLessThanOrEqual(longest, 5 + 2 * Self.dt)
        XCTAssertGreaterThan(moving, 2 * 3600 * 30 / 2)
    }

    // MARK: - Interruptions

    /// Walks until at full speed mid-stride, then lets `interrupt` cut the routine short.
    private func interruptedWalk(_ interrupt: (inout Engine) -> Void) -> Engine {
        var e = placed(at: 700)
        walkStep(&e, seconds: 8)
        for _ in 0..<30 { e.tick(dt: Self.dt, minX: 0, maxX: Self.wide) }
        XCTAssertEqual(e.speedFactor, 1, accuracy: 1e-9)
        interrupt(&e)
        return e
    }

    func testInterruptedRoutineStartsTheNextMoveFromRest() {
        let interruptions: [(String, (inout Engine) -> Void)] = [
            ("place", { $0.place(x: 400) }),
            ("drop", { $0.drop(x: 400, height: 300) }),
            ("pet", { e in
                for _ in 0..<20 {
                    e.setHovered(true)
                    e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
                }
                e.setHovered(false)
            }),
        ]
        for (name, interrupt) in interruptions {
            var e = interruptedWalk(interrupt)
            XCTAssertEqual(e.speedFactor, 0, name)
            var firstMove: Double?
            for _ in 0..<(30 * 120) {
                let before = e.snapshot.x
                e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
                if e.snapshot.x != before {
                    firstMove = abs(e.snapshot.x - before)
                    break
                }
            }
            XCTAssertNotNil(firstMove, name)
            XCTAssertLessThan(firstMove ?? .infinity, 0.1, "\(name): the next move eases in from 0")
        }
    }

    func testStopAtEdgeLeavesNoStateAfterPlace() {
        var e = placed(at: Self.wide - 200)
        begin(&e, .stroll, steps: [RoutineStep(.walk, .seconds(20...20)), RoutineStep(.idle, .seconds(5...5))],
              facing: .right)
        while e.snapshot.x < Self.wide {
            e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
        }
        e.place(x: 700)
        e.tick(dt: 0.01, minX: 0, maxX: Self.wide)
        var turns = 0
        for _ in 0..<500 {
            let before = e.snapshot.facing
            e.begin(.stroll)
            if e.snapshot.facing != before { turns += 1 }
        }
        XCTAssertEqual(Double(turns) / 500, 0.2, accuracy: 0.06, "momentum, not a forced turn")
    }

    // MARK: - Speech

    func testNewStepOrdersSpeakNoEvents() {
        for routine in [Routine.rest, .sprint, .stroll, .lookAround] {
            var e = placed(at: 720)
            e.begin(routine)
            var previous: SpeechObservation?
            var events: [SpeechEvent] = []
            var ticks = 0
            while e.snapshot.routine == routine, ticks < 30 * 40 {
                let observed = SpeechObservation(mode: e.snapshot.mode, action: e.snapshot.action, isDragging: false)
                events += SpeechTriggers.events(from: previous, to: observed)
                previous = observed
                e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
                ticks += 1
            }
            XCTAssertNotEqual(e.snapshot.routine, routine, "\(routine) finished")
            XCTAssertEqual(events, [], "\(routine)")
        }
    }
    // MARK: - Robustness (round 3)

    /// Hand-edited timings with absurd fps keep a finite step no longer than its range max plus one cycle.
    func testAbsurdFpsNeverFreezesThePet() {
        for timing in [ActionTiming(frameCount: 6, fps: 0.01), ActionTiming(frameCount: 1, fps: 1.7e308)] {
            var actions = timings(PetAction.allCases)
            actions[.idle] = timing
            actions[.walk] = timing
            let cycle = Double(timing.frameCount) / timing.fps
            var e = BehaviorEngine(actions: actions, startX: 720, rng: SplitMix64(seed: 3))
            e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
            for (routine, maxSeconds) in [(Routine.lookAround, 8.0), (.stroll, 10.0)] {
                e.begin(routine)
                XCTAssertTrue(e.duration.isFinite, "\(routine) fps \(timing.fps)")
                XCTAssertLessThanOrEqual(e.duration, maxSeconds + min(cycle, maxSeconds), "\(routine) fps \(timing.fps)")
                var ticks = 0
                while e.snapshot.routine == routine, e.stepIndex == 0, ticks < 30 * 12 {
                    e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
                    ticks += 1
                }
                XCTAssertLessThan(ticks, 30 * 12, "\(routine) moves on, fps \(timing.fps)")
            }
        }
    }

    func testFirstWalkAtAnEdgeTurnsAwayOnTheFirstTick() {
        for (x, away) in [(Self.wide, Facing.left), (0.0, .right)] {
            for seed in UInt64(0)..<200 {
                var e = engine(startX: x, seed: seed)
                XCTAssertEqual(e.snapshot.action, .walk)
                e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
                XCTAssertEqual(e.snapshot.facing, away, "x \(x) seed \(seed)")
                XCTAssertEqual(e.snapshot.action, .walk, "x \(x) seed \(seed)")
                XCTAssertEqual(e.stepIndex, 0, "first walk still playing, x \(x) seed \(seed)")
                XCTAssertNotEqual(e.snapshot.x, x, "x \(x) seed \(seed)")
            }
        }
    }

    func testFirstWalkWithRoomKeepsItsRandomFacing() {
        var facings: Set<Facing> = []
        for seed in UInt64(0)..<40 {
            var e = engine(startX: 720, seed: seed)
            let facing = e.snapshot.facing
            e.tick(dt: Self.dt, minX: 0, maxX: Self.wide)
            XCTAssertEqual(e.snapshot.facing, facing)
            facings.insert(facing)
        }
        XCTAssertEqual(facings, [.left, .right])
    }
}

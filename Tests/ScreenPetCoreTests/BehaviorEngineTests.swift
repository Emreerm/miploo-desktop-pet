import XCTest
@testable import ScreenPetCore

/// Deterministic generator so behavior runs are reproducible.
struct SplitMix64: RandomNumberGenerator {
    private var state: UInt64

    init(seed: UInt64) {
        state = seed
    }

    mutating func next() -> UInt64 {
        state &+= 0x9E37_79B9_7F4A_7C15
        var z = state
        z = (z ^ (z >> 30)) &* 0xBF58_476D_1CE4_E5B9
        z = (z ^ (z >> 27)) &* 0x94D0_49BB_1331_11EB
        return z ^ (z >> 31)
    }
}

final class BehaviorEngineTests: XCTestCase {
    private func timings(_ actions: [PetAction]) -> [PetAction: ActionTiming] {
        Dictionary(uniqueKeysWithValues: actions.map {
            ($0, ActionTiming(frameCount: $0.expectedFrameCount, fps: $0.defaultFPS))
        })
    }

    private func engine(
        _ actions: [PetAction],
        startX: Double = 100,
        seed: UInt64 = 42
    ) -> BehaviorEngine<SplitMix64> {
        BehaviorEngine(actions: timings(actions), startX: startX, rng: SplitMix64(seed: seed))
    }

    func testStartsWalking() {
        let e = engine(PetAction.allCases)
        XCTAssertEqual(e.snapshot.action, .walk)
        XCTAssertEqual(e.snapshot.x, 100)
        XCTAssertEqual(e.snapshot.elapsedInAction, 0)
    }

    func testWalkOnlyNeverLeavesWalk() {
        var e = engine([.walk])
        for _ in 0..<2_000 {
            e.tick(dt: 0.1, minX: 0, maxX: 1000)
            XCTAssertEqual(e.snapshot.action, .walk)
        }
    }

    func testWalkMovesFortyPointsPerSecond() {
        var seed: UInt64 = 0
        var e = engine([.walk], seed: seed)
        while e.snapshot.facing != .right {
            seed += 1
            e = engine([.walk], seed: seed)
        }
        // Eases in over 0.3 s: 6 pt in the ramp, then full speed.
        e.tick(dt: 0.5, minX: 0, maxX: 1000)
        XCTAssertEqual(e.snapshot.x, 114, accuracy: 1e-9)
        e.tick(dt: 0.5, minX: 0, maxX: 1000)
        XCTAssertEqual(e.snapshot.x, 134, accuracy: 1e-9)
        XCTAssertEqual(e.snapshot.action, .walk)
    }

    /// At an edge the pet stops facing it and turns only when its next walk starts.
    func testStopsAtEdgesAndTurnsOnlyWhenWalkingAgain() {
        var e = engine([.walk], startX: 150)
        var reachedMax = false
        var reachedMin = false
        for _ in 0..<5_000 {
            let before = e.snapshot
            e.tick(dt: 0.1, minX: 0, maxX: 300)
            let s = e.snapshot
            XCTAssertGreaterThanOrEqual(s.x, 0)
            XCTAssertLessThanOrEqual(s.x, 300)
            if s.x != before.x, s.x == 300 {
                reachedMax = true
                XCTAssertEqual(s.facing, .right)
                XCTAssertTrue(s.holdsFirstFrame, "stands on arrival")
            }
            if s.x != before.x, s.x == 0 {
                reachedMin = true
                XCTAssertEqual(s.facing, .left)
                XCTAssertTrue(s.holdsFirstFrame, "stands on arrival")
            }
            if s.facing != before.facing {
                XCTAssertFalse(s.holdsFirstFrame, "turns only when a walk starts")
                XCTAssertEqual(s.elapsedInAction, 0)
            }
        }
        XCTAssertTrue(reachedMax)
        XCTAssertTrue(reachedMin)
    }

    func testOnlyImportedActionsAreChosen() {
        var e = engine([.walk, .sit])
        var seen: Set<PetAction> = []
        for _ in 0..<20_000 {
            e.tick(dt: 0.1, minX: 0, maxX: 1000)
            seen.insert(e.snapshot.action)
        }
        XCTAssertTrue(seen.isSubset(of: [.walk, .sit]))
        XCTAssertEqual(seen, [.walk, .sit])
    }

    func testStartsWithStroll() {
        let e = engine(PetAction.allCases)
        XCTAssertEqual(e.snapshot.routine, .stroll)
        XCTAssertFalse(e.snapshot.holdsFirstFrame)
    }

    /// Plays `routine` from its start and returns the action of every step until another routine begins.
    private func stepActions(of routine: Routine, actions: [PetAction], seed: UInt64 = 5) -> [PetAction] {
        var e = engine(actions, seed: seed)
        e.begin(routine)
        var result = [e.snapshot.action]
        for _ in 0..<100 {
            e.tick(dt: 1_000, minX: 0, maxX: 1000)
            guard e.snapshot.routine == routine else { break }
            result.append(e.snapshot.action)
        }
        return result
    }

    func testNapPlaysStretchSleepStretchIdleInOrder() {
        XCTAssertEqual(stepActions(of: .nap, actions: PetAction.allCases), [.stretch, .sleep, .stretch, .idle])
    }

    func testMissingStepIsSkipped() {
        let all = PetAction.allCases.filter { $0 != .stretch }
        XCTAssertEqual(stepActions(of: .nap, actions: all), [.sleep, .idle])
    }

    func testWalkOnlyPetMostlyWalksWithHeldPauses() {
        var e = engine([.walk])
        var heldTicks = 0
        var movingTicks = 0
        for _ in 0..<18_000 {
            let before = e.snapshot
            e.tick(dt: 1.0 / 30.0, minX: 0, maxX: 1000)
            XCTAssertEqual(e.snapshot.action, .walk)
            XCTAssertEqual(e.snapshot.routine, .stroll)
            if e.snapshot.holdsFirstFrame { heldTicks += 1 } else { movingTicks += 1 }
            if before.holdsFirstFrame {
                XCTAssertEqual(e.snapshot.x, before.x)
            }
        }
        XCTAssertGreaterThan(heldTicks, 0)
        XCTAssertGreaterThan(movingTicks, heldTicks)
    }

    func testLookAroundNeedsIdleSprite() {
        let noIdle = routinePicks([.walk, .sit, .run], count: 2_000)
        XCTAssertFalse(noIdle.contains(.lookAround))
        XCTAssertTrue(noIdle.contains(.rest))
        XCTAssertTrue(noIdle.contains(.sprint))
        XCTAssertEqual(Set(routinePicks([.walk], count: 200)), [.stroll])
        XCTAssertTrue(routinePicks([.walk, .idle], count: 200).contains(.lookAround))
    }

    func testPauseAfterPlaceIsNotARoutine() {
        var pickedLookAround = false
        for seed in UInt64(0)..<200 {
            var e = engine(PetAction.allCases, seed: seed)
            e.begin(.stroll)
            e.place(x: 300)
            XCTAssertEqual(e.snapshot.routine, .stroll, "a pause reports the last real routine")
            e.tick(dt: 1_000, minX: 0, maxX: 1000)
            XCTAssertEqual(e.stepIndex, 0)
            XCTAssertNotEqual(e.snapshot.routine, .stroll, "no repeat of the last real routine")
            if e.snapshot.routine == .lookAround { pickedLookAround = true }
        }
        XCTAssertTrue(pickedLookAround)
    }

    func testNapInterruptedBeforeSleepDoesNotStartCooldown() {
        var e = engine(PetAction.allCases)
        e.begin(.nap)
        XCTAssertEqual(e.snapshot.action, .stretch)
        e.place(x: 200)
        XCTAssertEqual(e.timeSinceNap, .infinity)

        var petted = engine(PetAction.allCases)
        petted.begin(.nap)
        for _ in 0..<60 {
            petted.setHovered(true)
            petted.tick(dt: 0.01, minX: 0, maxX: 1000)
        }
        XCTAssertEqual(petted.snapshot.mode, .petted)
        XCTAssertEqual(petted.timeSinceNap, .infinity)
    }

    func testNapInterruptedOrFinishedAfterSleepStartsCooldown() {
        var e = engine(PetAction.allCases)
        e.begin(.nap)
        e.tick(dt: 1_000, minX: 0, maxX: 1000)
        XCTAssertEqual(e.snapshot.action, .sleep)
        e.drop(x: 200, height: 300)
        XCTAssertEqual(e.timeSinceNap, 0)

        var finished = engine(PetAction.allCases)
        finished.begin(.nap)
        for _ in 0..<4 {
            finished.tick(dt: 1_000, minX: 0, maxX: 1000)
        }
        XCTAssertNotEqual(finished.snapshot.routine, .nap)
        XCTAssertEqual(finished.timeSinceNap, 0)
        finished.tick(dt: 1, minX: 0, maxX: 1000)
        XCTAssertEqual(finished.timeSinceNap, 1, accuracy: 1e-9)
    }

    func testEmptyPlanFallsBackToStroll() {
        // Far from both edges: a walk that reaches an edge ends there.
        var e = engine([.walk], startX: 500)
        e.begin(.rest, steps: [RoutineStep(.sit, .seconds(5...5))])
        XCTAssertEqual(e.snapshot.routine, .stroll)
        XCTAssertEqual(e.snapshot.action, .walk)
        XCTAssertFalse(e.snapshot.holdsFirstFrame)
        for _ in 0..<30 {
            e.tick(dt: 0.1, minX: 0, maxX: 1000)
        }
        XCTAssertEqual(e.snapshot.elapsedInAction, 3, accuracy: 1e-9)
        XCTAssertEqual(e.stepIndex, 0)
    }

    /// Returns the first `count` routines started after the initial one.
    /// Each 1,000 s tick ends exactly one step, so landing on step 0 means a routine just began.
    private func routinePicks(_ actions: [PetAction], count: Int, seed: UInt64 = 42) -> [Routine] {
        var e = engine(actions, seed: seed)
        var picks: [Routine] = []
        while picks.count < count {
            e.tick(dt: 1_000, minX: 0, maxX: 1000)
            if e.stepIndex == 0 {
                picks.append(e.snapshot.routine)
            }
        }
        return picks
    }

    func testIneligibleRoutineNeverPicked() {
        let noSleep = routinePicks(PetAction.allCases.filter { $0 != .sleep }, count: 2_000)
        XCTAssertFalse(noSleep.contains(.nap))
        let noRun = routinePicks(PetAction.allCases.filter { $0 != .run }, count: 2_000)
        XCTAssertFalse(noRun.contains(.sprint))
        XCTAssertTrue(noRun.contains(.nap))
    }

    func testSameRoutineNotRepeated() {
        var previous = Routine.stroll
        for routine in routinePicks(PetAction.allCases, count: 2_000) {
            XCTAssertNotEqual(routine, previous)
            previous = routine
        }
    }

    func testRoutineWeightsRoughlyHold() {
        var counts: [Routine: Int] = [:]
        for routine in routinePicks(PetAction.allCases, count: 20_000) {
            counts[routine, default: 0] += 1
        }
        let stroll = counts[.stroll, default: 0]
        let sprint = counts[.sprint, default: 0]
        for routine in Routine.allCases where routine != .stroll {
            XCTAssertGreaterThan(stroll, counts[routine, default: 0], "\(routine)")
        }
        for routine in Routine.allCases where routine != .sprint {
            XCTAssertLessThan(sprint, counts[routine, default: 0], "\(routine)")
        }
    }

    func testNapCooldown() {
        var e = engine(PetAction.allCases, seed: 9)
        let dt = 0.5
        var sinceNapEnded: Double?
        var napsChecked = 0
        var previous = e.snapshot.routine
        for _ in 0..<200_000 {
            e.tick(dt: dt, minX: 0, maxX: 1000)
            if let since = sinceNapEnded { sinceNapEnded = since + dt }
            let current = e.snapshot.routine
            guard current != previous else { continue }
            if previous == .nap { sinceNapEnded = 0 }
            if current == .nap, let since = sinceNapEnded {
                XCTAssertGreaterThanOrEqual(since, BehaviorEngine<SplitMix64>.napCooldown - 1e-9)
                napsChecked += 1
            }
            previous = current
        }
        XCTAssertEqual(BehaviorEngine<SplitMix64>.napCooldown, 120)
        XCTAssertGreaterThan(napsChecked, 10)
    }

    func testReactiveActionsNeverChosen() {
        var e = engine(PetAction.allCases)
        for _ in 0..<18_000 {
            e.tick(dt: 1.0 / 30.0, minX: 0, maxX: 1000)
            XCTAssertFalse(e.snapshot.action.isReactive)
        }
    }

    func testSameSeedGivesSameSnapshots() {
        var a = engine(PetAction.allCases, seed: 77)
        var b = engine(PetAction.allCases, seed: 77)
        for i in 0..<20_000 {
            let dt = i % 3 == 0 ? 0.05 : 0.2
            a.tick(dt: dt, minX: 0, maxX: 800)
            b.tick(dt: dt, minX: 0, maxX: 800)
            XCTAssertEqual(a.snapshot, b.snapshot)
        }
    }

    func testStretchLastsOnePlaythrough() {
        var e = engine(PetAction.allCases, seed: 11)
        e.begin(.nap)
        XCTAssertEqual(e.snapshot.action, .stretch)
        XCTAssertEqual(e.snapshot.elapsedInAction, 0)

        for _ in 0..<99 {
            e.tick(dt: 0.01, minX: 0, maxX: 1000)
        }
        XCTAssertEqual(e.snapshot.elapsedInAction, 0.99, accuracy: 1e-6)
        XCTAssertEqual(e.snapshot.action, .stretch)

        e.tick(dt: 0.02, minX: 0, maxX: 1000)
        XCTAssertEqual(e.snapshot.action, .sleep)
    }

    func testShrunkBoundsClampPosition() {
        var e = engine([.walk], startX: 900)
        e.tick(dt: 0.1, minX: 0, maxX: 500)
        XCTAssertLessThanOrEqual(e.snapshot.x, 500)
        XCTAssertGreaterThanOrEqual(e.snapshot.x, 0)
    }

    func testPlaceRestartsAtGivenX() {
        var e = engine(PetAction.allCases)
        for _ in 0..<37 {
            e.tick(dt: 0.1, minX: 0, maxX: 1000)
        }
        e.place(x: 250)
        XCTAssertEqual(e.snapshot.x, 250)
        XCTAssertEqual(e.snapshot.action, .idle)
        XCTAssertFalse(e.snapshot.holdsFirstFrame)
        XCTAssertEqual(e.snapshot.elapsedInAction, 0)
        e.tick(dt: 2.5, minX: 0, maxX: 1000)
        XCTAssertEqual(e.snapshot.x, 250)
        XCTAssertEqual(e.snapshot.action, .idle)

        var walkOnly = engine([.walk])
        walkOnly.tick(dt: 1, minX: 0, maxX: 1000)
        walkOnly.place(x: 40)
        XCTAssertEqual(walkOnly.snapshot.x, 40)
        XCTAssertEqual(walkOnly.snapshot.action, .walk)
        XCTAssertTrue(walkOnly.snapshot.holdsFirstFrame)
        XCTAssertEqual(walkOnly.snapshot.elapsedInAction, 0)
        walkOnly.tick(dt: 2.5, minX: 0, maxX: 1000)
        XCTAssertEqual(walkOnly.snapshot.x, 40)
    }

    func testFrameIndexLoopsAndClamps() {
        let timing = ActionTiming(frameCount: 8, fps: 8)
        XCTAssertEqual(frameIndex(elapsed: 1.0, timing: timing, loops: true), 0)
        XCTAssertEqual(frameIndex(elapsed: 0.5, timing: timing, loops: true), 4)
        XCTAssertEqual(frameIndex(elapsed: 5.0, timing: timing, loops: false), 7)
        XCTAssertEqual(frameIndex(elapsed: 0.5, timing: timing, loops: false), 4)
        XCTAssertEqual(frameIndex(elapsed: 1, timing: ActionTiming(frameCount: 0, fps: 8), loops: true), 0)
        XCTAssertEqual(frameIndex(elapsed: 1, timing: ActionTiming(frameCount: 8, fps: 0), loops: true), 0)
    }

    func testInvalidDeltaIsIgnored() {
        var e = engine([.walk])
        let start = e.snapshot
        e.tick(dt: 0, minX: 0, maxX: 1000)
        e.tick(dt: -1, minX: 0, maxX: 1000)
        e.tick(dt: .nan, minX: 0, maxX: 1000)
        e.tick(dt: .infinity, minX: 0, maxX: 1000)
        XCTAssertEqual(e.snapshot, start)
    }

    func testHugeDeltaMakesOneTransition() {
        var e = engine([.walk, .idle])
        e.tick(dt: 1_000_000, minX: 0, maxX: 1000)
        XCTAssertEqual(e.snapshot.action, .idle)
        XCTAssertEqual(e.snapshot.elapsedInAction, 0)
        XCTAssertGreaterThanOrEqual(e.snapshot.x, 0)
        XCTAssertLessThanOrEqual(e.snapshot.x, 1000)
    }

    func testPetWiderThanScreenStaysAtMinX() {
        var e = engine([.walk], startX: 300)
        for _ in 0..<50 {
            e.tick(dt: 0.1, minX: 20, maxX: 10)
            XCTAssertEqual(e.snapshot.x, 20)
        }
    }
}

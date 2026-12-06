import XCTest
import ScreenPetCore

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

    /// Ticks the engine and returns every (from, to) action change observed.
    private func transitions(
        _ engine: inout BehaviorEngine<SplitMix64>,
        ticks: Int,
        dt: TimeInterval = 0.1
    ) -> [(PetAction, PetAction)] {
        var result: [(PetAction, PetAction)] = []
        for _ in 0..<ticks {
            let before = engine.snapshot.action
            engine.tick(dt: dt, minX: 0, maxX: 1000)
            let after = engine.snapshot.action
            if before != after { result.append((before, after)) }
        }
        return result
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
        e.tick(dt: 0.5, minX: 0, maxX: 1000)
        XCTAssertEqual(e.snapshot.x, 120, accuracy: 1e-9)
        XCTAssertEqual(e.snapshot.action, .walk)
    }

    func testReversesAtEdges() {
        var e = engine([.walk], startX: 150)
        var reachedMax = false
        for _ in 0..<5_000 {
            e.tick(dt: 0.1, minX: 0, maxX: 300)
            XCTAssertGreaterThanOrEqual(e.snapshot.x, 0)
            XCTAssertLessThanOrEqual(e.snapshot.x, 300)
            // A tick that starts a new walk picks a random facing, so only check mid-walk ticks.
            guard e.snapshot.elapsedInAction > 0 else { continue }
            if e.snapshot.x == 300 {
                reachedMax = true
                XCTAssertEqual(e.snapshot.facing, .left)
            }
            if e.snapshot.x == 0 {
                XCTAssertEqual(e.snapshot.facing, .right)
            }
        }
        XCTAssertTrue(reachedMax)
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

    func testFinishedActionIsNotPickedAgain() {
        var e = engine([.walk, .idle, .run])
        var finished = 0
        var previousElapsed = e.snapshot.elapsedInAction
        for _ in 0..<20_000 {
            let before = e.snapshot.action
            e.tick(dt: 0.1, minX: 0, maxX: 1000)
            if e.snapshot.elapsedInAction < previousElapsed {
                finished += 1
                XCTAssertNotEqual(e.snapshot.action, before)
            }
            previousElapsed = e.snapshot.elapsedInAction
        }
        XCTAssertGreaterThan(finished, 100)
    }

    func testSleepOnlyFollowsSit() {
        var e = engine(PetAction.allCases)
        let changes = transitions(&e, ticks: 100_000)
        let intoSleep = changes.filter { $0.1 == .sleep }
        XCTAssertFalse(intoSleep.isEmpty)
        for change in intoSleep {
            XCTAssertEqual(change.0, .sit)
        }
    }

    func testStretchFollowsSleepWhenImported() {
        var e = engine(PetAction.allCases, seed: 7)
        let changes = transitions(&e, ticks: 100_000)
        let outOfSleep = changes.filter { $0.0 == .sleep }
        XCTAssertFalse(outOfSleep.isEmpty)
        for change in outOfSleep {
            XCTAssertEqual(change.1, .stretch)
        }
    }

    func testSleepFallsBackWithoutStretch() {
        var e = engine([.walk, .sit, .sleep], seed: 3)
        let changes = transitions(&e, ticks: 100_000)
        let outOfSleep = changes.filter { $0.0 == .sleep }
        XCTAssertFalse(outOfSleep.isEmpty)
        for change in outOfSleep {
            XCTAssertEqual(change.1, .walk)
        }
    }

    func testStretchLastsOnePlaythrough() {
        var e = engine([.walk, .sit, .sleep, .stretch], seed: 11)
        var guardTicks = 0
        while e.snapshot.action != .stretch && guardTicks < 200_000 {
            e.tick(dt: 0.1, minX: 0, maxX: 1000)
            guardTicks += 1
        }
        XCTAssertEqual(e.snapshot.action, .stretch)
        XCTAssertEqual(e.snapshot.elapsedInAction, 0)

        for _ in 0..<99 {
            e.tick(dt: 0.01, minX: 0, maxX: 1000)
        }
        XCTAssertEqual(e.snapshot.elapsedInAction, 0.99, accuracy: 1e-6)
        XCTAssertEqual(e.snapshot.action, .stretch)

        e.tick(dt: 0.02, minX: 0, maxX: 1000)
        XCTAssertNotEqual(e.snapshot.action, .stretch)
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
        XCTAssertEqual(e.snapshot.elapsedInAction, 0)

        var walkOnly = engine([.walk])
        walkOnly.tick(dt: 1, minX: 0, maxX: 1000)
        walkOnly.place(x: 40)
        XCTAssertEqual(walkOnly.snapshot.x, 40)
        XCTAssertEqual(walkOnly.snapshot.action, .walk)
        XCTAssertEqual(walkOnly.snapshot.elapsedInAction, 0)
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

import XCTest
@testable import ScreenPetCore

final class BehaviorReactionTests: XCTestCase {
    private typealias Engine = BehaviorEngine<SplitMix64>

    private func timings(_ actions: [PetAction]) -> [PetAction: ActionTiming] {
        Dictionary(uniqueKeysWithValues: actions.map {
            ($0, ActionTiming(frameCount: $0.expectedFrameCount, fps: $0.defaultFPS))
        })
    }

    private func engine(_ actions: [PetAction] = PetAction.allCases, startX: Double = 100, seed: UInt64 = 42) -> Engine {
        BehaviorEngine(actions: timings(actions), startX: startX, rng: SplitMix64(seed: seed))
    }

    private func run(_ e: inout Engine, seconds: Double, dt: Double = 1.0 / 120.0, hovered: Bool? = nil,
                     check: (BehaviorSnapshot) -> Void = { _ in }) {
        let ticks = Int((seconds / dt).rounded())
        for _ in 0..<ticks {
            if let hovered { e.setHovered(hovered) }
            e.tick(dt: dt, minX: 0, maxX: 1000)
            check(e.snapshot)
        }
    }

    func testConstants() {
        XCTAssertEqual(Engine.gravity, 2000)
        XCTAssertEqual(Engine.hoverDwell, 0.4)
        XCTAssertEqual(Engine.hoverLinger, 0.6)
    }

    // MARK: - Falling

    func testDropFromThousandPointsLandsAfterOneSecond() {
        var e = engine()
        e.drop(x: 300, height: 1000)
        XCTAssertEqual(e.snapshot.mode, .falling)
        XCTAssertEqual(e.snapshot.height, 1000)
        XCTAssertEqual(e.snapshot.elapsedInAction, 0)
        for i in 1...126 {
            e.tick(dt: 1.0 / 120.0, minX: 0, maxX: 1000)
            XCTAssertEqual(e.snapshot.x, 300)
            if i == 114 {
                XCTAssertEqual(e.snapshot.mode, .falling)
                XCTAssertGreaterThan(e.snapshot.height, 0)
            }
        }
        XCTAssertEqual(e.snapshot.height, 0)
        XCTAssertEqual(e.snapshot.mode, .routine)
    }

    /// Landing time differs from the exact 1.0 s by at most one tick, whatever the tick rate.
    func testLandingTimeDoesNotDependOnTickRate() {
        for dt in [1.0 / 120.0, 1.0 / 60.0, 1.0 / 30.0, 0.3] {
            var e = engine()
            e.drop(x: 300, height: 1000)
            var t = 0.0
            while e.snapshot.mode == .falling, t < 10 {
                e.tick(dt: dt, minX: 0, maxX: 1000)
                t += dt
            }
            XCTAssertEqual(e.snapshot.height, 0, "dt \(dt)")
            XCTAssertGreaterThanOrEqual(t, 1.0 - 1e-9, "dt \(dt)")
            XCTAssertLessThanOrEqual(t, 1.0 + dt + 1e-9, "dt \(dt)")
        }
    }

    func testDropWithZeroHeightDoesNotFall() {
        for height in [0.0, -50, .nan] {
            var e = engine()
            e.tick(dt: 1, minX: 0, maxX: 1000)
            e.drop(x: 200, height: height)
            XCTAssertEqual(e.snapshot.mode, .routine)
            XCTAssertEqual(e.snapshot.height, 0)
            XCTAssertEqual(e.snapshot.x, 200)
            XCTAssertEqual(e.snapshot.action, .idle)
            e.tick(dt: 1, minX: 0, maxX: 1000)
            XCTAssertEqual(e.snapshot.mode, .routine)
            XCTAssertEqual(e.snapshot.x, 200)
        }
    }

    private func assertPose(_ mode: BehaviorMode, _ available: Set<PetAction>,
                            _ action: PetAction, holds: Bool, line: UInt = #line) {
        let pose = mode.reactionAction(available: available)
        XCTAssertEqual(pose.action, action, line: line)
        XCTAssertEqual(pose.holdsFirstFrame, holds, line: line)
    }

    func testFallUsesFallSpriteThenFallbacks() {
        assertPose(.falling, [.walk, .idle, .fall], .fall, holds: false)
        assertPose(.falling, [.walk, .idle], .idle, holds: false)
        assertPose(.falling, [.walk], .walk, holds: true)
    }

    func testPettedFallbackChain() {
        assertPose(.petted, [.walk, .sit, .idle, .petted], .petted, holds: false)
        assertPose(.petted, [.walk, .sit, .idle], .sit, holds: false)
        assertPose(.petted, [.walk, .idle], .idle, holds: false)
        assertPose(.petted, [.walk], .walk, holds: true)
    }

    func testPausePoseIsIdleOrHeldWalk() {
        assertPose(.routine, [.walk, .idle], .idle, holds: false)
        assertPose(.routine, [.walk, .sit], .walk, holds: true)
    }

    func testFallingUsesFallActionWithoutMovement() {
        var e = engine()
        e.drop(x: 300, height: 2000)
        XCTAssertEqual(e.snapshot.action, .fall)
        XCTAssertFalse(e.snapshot.holdsFirstFrame)
        var previousHeight = e.snapshot.height
        run(&e, seconds: 1.2) { s in
            XCTAssertEqual(s.action, .fall)
            XCTAssertEqual(s.x, 300)
            XCTAssertLessThan(s.height, previousHeight)
            previousHeight = s.height
        }
        XCTAssertEqual(e.snapshot.elapsedInAction, 1.2, accuracy: 1e-6)

        var walkOnly = engine([.walk])
        walkOnly.drop(x: 50, height: 100)
        XCTAssertEqual(walkOnly.snapshot.action, .walk)
        XCTAssertTrue(walkOnly.snapshot.holdsFirstFrame)
    }

    func testFallingClampsX() {
        var e = engine()
        e.drop(x: 5_000, height: 500)
        e.tick(dt: 0.1, minX: 0, maxX: 800)
        XCTAssertEqual(e.snapshot.x, 800)
        XCTAssertEqual(e.snapshot.mode, .falling)
    }

    func testLandingPausesBeforeNextRoutine() {
        for actions in [PetAction.allCases, [.walk]] {
            var f = engine(actions)
            f.drop(x: 300, height: 400)
            while f.snapshot.mode == .falling {
                f.tick(dt: 1.0 / 60.0, minX: 0, maxX: 1000)
            }
            XCTAssertEqual(f.snapshot.elapsedInAction, 0)
            run(&f, seconds: 1, dt: 1.0 / 60.0) { s in
                XCTAssertEqual(s.mode, .routine)
                XCTAssertEqual(s.x, 300)
                if actions == [.walk] {
                    XCTAssertEqual(s.action, .walk)
                    XCTAssertTrue(s.holdsFirstFrame)
                } else {
                    XCTAssertEqual(s.action, .idle)
                }
            }
        }
    }

    // MARK: - Petting

    func testPassingMouseDoesNotPet() {
        var e = engine()
        run(&e, seconds: 0.3, hovered: true) { XCTAssertNotEqual($0.mode, .petted) }
        run(&e, seconds: 2, hovered: false) { XCTAssertNotEqual($0.mode, .petted) }
    }

    func testDwellStartsPettingAndLingerEndsIt() {
        var e = engine()
        run(&e, seconds: 0.5, hovered: true)
        XCTAssertEqual(e.snapshot.mode, .petted)
        XCTAssertEqual(e.snapshot.action, .petted)
        run(&e, seconds: 0.5, hovered: false)
        XCTAssertEqual(e.snapshot.mode, .petted)
        run(&e, seconds: 0.2, hovered: false)
        XCTAssertEqual(e.snapshot.mode, .routine)
        XCTAssertEqual(e.snapshot.action, .idle)
        XCTAssertEqual(e.snapshot.elapsedInAction, 0.1, accuracy: 0.02)
    }

    func testPettingStaysWhileHovered() {
        var e = engine()
        run(&e, seconds: 0.5, hovered: true)
        run(&e, seconds: 30, hovered: true) { XCTAssertEqual($0.mode, .petted) }
    }

    func testPettingRestartsElapsed() {
        var e = engine()
        run(&e, seconds: 0.39, hovered: true)
        XCTAssertEqual(e.snapshot.mode, .routine)
        while e.snapshot.mode != .petted {
            e.setHovered(true)
            e.tick(dt: 1.0 / 120.0, minX: 0, maxX: 1000)
        }
        XCTAssertEqual(e.snapshot.elapsedInAction, 0)
    }

    func testSleepingPetIsNotWoken() {
        var e = engine()
        e.begin(.nap)
        while e.snapshot.action != .sleep {
            e.tick(dt: 0.05, minX: 0, maxX: 1000)
        }
        run(&e, seconds: 2, dt: 1.0 / 30.0, hovered: true) { s in
            XCTAssertEqual(s.action, .sleep)
            XCTAssertEqual(s.mode, .routine)
        }
    }

    /// Hover during sleep does not count: the wake-up stretch plays, then petting needs a fresh dwell.
    func testHoverDuringSleepNeedsFreshDwellAfterWaking() {
        var e = engine()
        e.begin(.nap)
        while e.snapshot.action != .sleep {
            e.tick(dt: 0.05, minX: 0, maxX: 1000)
        }
        let dt = 1.0 / 120.0
        var ticks = 0
        while e.snapshot.action == .sleep, ticks < 10_000 {
            e.setHovered(true)
            e.tick(dt: dt, minX: 0, maxX: 1000)
            ticks += 1
        }
        XCTAssertEqual(e.snapshot.action, .stretch)
        XCTAssertEqual(e.snapshot.mode, .routine)
        run(&e, seconds: 0.38, dt: dt, hovered: true) { s in
            XCTAssertEqual(s.mode, .routine)
            XCTAssertEqual(s.action, .stretch)
        }
        run(&e, seconds: 0.05, dt: dt, hovered: true)
        XCTAssertEqual(e.snapshot.mode, .petted)
    }

    func testNoMovementWhilePetted() {
        for actions in [PetAction.allCases, [.walk]] {
            var e = engine(actions, startX: 500)
            XCTAssertEqual(e.snapshot.action, .walk)
            run(&e, seconds: 0.5, hovered: true)
            XCTAssertEqual(e.snapshot.mode, .petted)
            let x = e.snapshot.x
            run(&e, seconds: 3, hovered: true) { s in
                XCTAssertEqual(s.x, x)
                XCTAssertEqual(s.mode, .petted)
            }
            XCTAssertEqual(e.snapshot.holdsFirstFrame, actions == [.walk])
        }
    }

    func testDropDuringPettingFalls() {
        var e = engine()
        run(&e, seconds: 0.5, hovered: true)
        XCTAssertEqual(e.snapshot.mode, .petted)
        e.drop(x: 120, height: 500)
        XCTAssertEqual(e.snapshot.mode, .falling)
        XCTAssertEqual(e.snapshot.action, .fall)
        XCTAssertEqual(e.snapshot.elapsedInAction, 0)
        XCTAssertEqual(e.snapshot.x, 120)
        run(&e, seconds: 0.5, hovered: true) { XCTAssertNotEqual($0.mode, .petted) }
    }

    func testFallingPetIsNotPetted() {
        var e = engine()
        e.drop(x: 120, height: 3000)
        run(&e, seconds: 1.5, hovered: true) { XCTAssertEqual($0.mode, .falling) }
    }

    // MARK: - Robustness

    func testHugeDeltaKeepsEngineValid() {
        var walking = engine(startX: 500)
        XCTAssertEqual(walking.snapshot.action, .walk)
        walking.tick(dt: 10_000, minX: 0, maxX: 1000)
        XCTAssertGreaterThanOrEqual(walking.snapshot.x, 0)
        XCTAssertLessThanOrEqual(walking.snapshot.x, 1000)
        XCTAssertEqual(walking.snapshot.mode, .routine)
        XCTAssertEqual(walking.snapshot.height, 0)

        var falling = engine()
        falling.drop(x: 2_000, height: 800)
        falling.tick(dt: 10_000, minX: 0, maxX: 1000)
        XCTAssertEqual(falling.snapshot.height, 0)
        XCTAssertEqual(falling.snapshot.mode, .routine)
        XCTAssertEqual(falling.snapshot.x, 1000)
        XCTAssertEqual(falling.snapshot.action, .idle)

        for e in [walking, falling] {
            var e = e
            run(&e, seconds: 60, dt: 0.5) { s in
                XCTAssertTrue(s.x >= 0 && s.x <= 1000)
                XCTAssertEqual(s.height, 0)
                XCTAssertTrue(s.elapsedInAction.isFinite)
            }
        }
    }

    func testSameSeedAndCallsGiveSameSnapshots() {
        func play() -> [BehaviorSnapshot] {
            var e = engine(seed: 99)
            var result: [BehaviorSnapshot] = []
            for i in 0..<12_000 {
                e.setHovered((i / 150) % 3 == 0)
                if i % 2_500 == 1_000 { e.drop(x: Double(i % 700), height: 600) }
                if i % 3_100 == 2_000 { e.place(x: Double(i % 500)) }
                e.tick(dt: i % 4 == 0 ? 1.0 / 30.0 : 1.0 / 120.0, minX: 0, maxX: 900)
                result.append(e.snapshot)
            }
            return result
        }
        let first = play()
        XCTAssertEqual(first, play())
        XCTAssertTrue(first.contains { $0.mode == .petted })
        XCTAssertTrue(first.contains { $0.mode == .falling })
    }
}

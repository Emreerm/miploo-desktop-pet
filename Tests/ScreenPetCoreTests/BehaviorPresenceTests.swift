import XCTest
@testable import ScreenPetCore

/// Time of day and the user's presence: night naps, the away sleep and waking on return.
final class BehaviorPresenceTests: XCTestCase {
    private typealias Engine = BehaviorEngine<SplitMix64>
    private static let dt = 1.0 / 30.0
    /// Speed lost per tick when braking as hard as the ramp does at run speed.
    /// Tick slicing can add a little; an instant stop from walking speed (1.33 pt per tick) still fails.
    private static let maxDropPerTick = 1.5 * 110 / SpeedRamp.rampTime * dt * dt

    private func timings(_ actions: [PetAction]) -> [PetAction: ActionTiming] {
        Dictionary(uniqueKeysWithValues: actions.map {
            ($0, ActionTiming(frameCount: $0.expectedFrameCount, fps: $0.defaultFPS))
        })
    }

    private func engine(_ actions: [PetAction] = PetAction.allCases, startX: Double = 500, seed: UInt64 = 42) -> Engine {
        BehaviorEngine(actions: timings(actions), startX: startX, rng: SplitMix64(seed: seed))
    }

    /// Ticks at 30 Hz for `seconds`, or until `until` holds. Fails on a sudden stop (speed lost faster
    /// than the ramp brakes) and on a turn while moving. Returns the distinct actions seen, in order.
    @discardableResult
    private func run(
        _ e: inout Engine, seconds: Double, hovered: Bool? = nil,
        until: (Engine) -> Bool = { _ in false },
        check: (BehaviorSnapshot, BehaviorSnapshot) -> Void = { _, _ in },
        file: StaticString = #filePath, line: UInt = #line
    ) -> [PetAction] {
        var actions = [e.snapshot.action]
        var previous = e.snapshot
        var lastStep = 0.0
        for _ in 0..<Int((seconds / Self.dt).rounded()) {
            if let hovered { e.setHovered(hovered) }
            e.tick(dt: Self.dt, minX: 0, maxX: 1000)
            let s = e.snapshot
            let step = abs(s.x - previous.x)
            // Petting and the user's drags stop the pet at once, as they always have.
            if s.mode == .routine, previous.mode == .routine {
                XCTAssertLessThanOrEqual(lastStep - step, Self.maxDropPerTick, "sudden stop", file: file, line: line)
            }
            if s.facing != previous.facing {
                XCTAssertEqual(lastStep, 0, "turned right after moving", file: file, line: line)
                XCTAssertEqual(step, 0, "turned while moving", file: file, line: line)
            }
            if actions.last != s.action { actions.append(s.action) }
            check(previous, s)
            previous = s
            lastStep = step
            if until(e) { break }
        }
        return actions
    }

    private func observation(_ s: BehaviorSnapshot) -> SpeechObservation {
        SpeechObservation(mode: s.mode, action: s.action, isDragging: false)
    }

    // MARK: - Night

    func testNightValues() {
        XCTAssertEqual(Routine.nap.weight(for: .night), 45)
        XCTAssertEqual(Routine.napCooldown(for: .night), 60)
        XCTAssertEqual(Routine.napSleepLength(for: .night), 60...180)
        for part in [DayPart.morning, .day, .evening] {
            XCTAssertEqual(Routine.nap.weight(for: part), 15)
            XCTAssertEqual(Routine.napCooldown(for: part), 120)
            XCTAssertEqual(Routine.napSleepLength(for: part), 20...60)
        }
        for part in DayPart.allCases {
            for routine in Routine.allCases where routine != .nap {
                XCTAssertEqual(routine.weight(for: part), routine.weight)
            }
        }
    }

    /// Share of nap among picks: with no repeats, picks form a Markov chain whose stationary share is computed.
    private func expectedNapShare(napWeight: Double) -> Double {
        let weights = Routine.allCases.map { $0 == .nap ? napWeight : $0.weight }
        let total = weights.reduce(0, +)
        var share = Array(repeating: 1 / Double(weights.count), count: weights.count)
        for _ in 0..<500 {
            share = weights.indices.map { j in
                weights.indices.filter { $0 != j }.reduce(0) { $0 + share[$1] * weights[j] / (total - weights[$1]) }
            }
        }
        return share[Routine.allCases.firstIndex(of: .nap) ?? 0]
    }

    private func napShare(_ part: DayPart, count: Int) -> Double {
        var e = engine()
        e.setDayPart(part)
        var naps = 0
        var picks = 0
        while picks < count {
            // Each 1,000 s tick ends exactly one step (longer than any night sleep), and clears the cooldown.
            e.tick(dt: 1_000, minX: 0, maxX: 1000)
            guard e.stepIndex == 0 else { continue }
            picks += 1
            if e.snapshot.routine == .nap { naps += 1 }
        }
        return Double(naps) / Double(count)
    }

    func testNightNapWeightIs45() {
        let night = napShare(.night, count: 20_000)
        let day = napShare(.day, count: 20_000)
        XCTAssertEqual(night, expectedNapShare(napWeight: 45), accuracy: 0.015)
        XCTAssertEqual(day, expectedNapShare(napWeight: 15), accuracy: 0.015)
        XCTAssertGreaterThan(night, day + 0.1)
    }

    func testNightNapCooldownIs60() {
        var e = engine(seed: 9)
        e.setDayPart(.night)
        var sinceNapEnded: Double?
        var shortest = Double.infinity
        var napsChecked = 0
        var previous = e.snapshot.routine
        for _ in 0..<200_000 {
            e.tick(dt: 0.5, minX: 0, maxX: 1000)
            if let since = sinceNapEnded { sinceNapEnded = since + 0.5 }
            let current = e.snapshot.routine
            guard current != previous else { continue }
            if previous == .nap { sinceNapEnded = 0 }
            if current == .nap, let since = sinceNapEnded {
                shortest = min(shortest, since)
                napsChecked += 1
            }
            previous = current
        }
        XCTAssertGreaterThan(napsChecked, 10)
        XCTAssertGreaterThanOrEqual(shortest, 60 - 1e-9)
        XCTAssertLessThan(shortest, 120, "the night cooldown is shorter than the day one")
    }

    /// Sleep step length drawn for `part`, before and after whole-cycle rounding (sleep cycle: 2 s).
    private func sleepLengths(_ part: DayPart) -> [TimeInterval] {
        (UInt64(0)..<200).map { seed in
            var e = engine(seed: seed)
            e.setDayPart(part)
            e.begin(.nap)
            e.tick(dt: 1.5, minX: 0, maxX: 1000)
            XCTAssertEqual(e.snapshot.action, .sleep)
            return e.duration
        }
    }

    func testNightSleepStepLasts60To180Seconds() {
        let night = sleepLengths(.night)
        XCTAssertGreaterThanOrEqual(night.min() ?? 0, 60)
        XCTAssertLessThanOrEqual(night.max() ?? .infinity, 182)
        XCTAssertGreaterThan(night.max() ?? 0, 150)
        let day = sleepLengths(.day)
        XCTAssertGreaterThanOrEqual(day.min() ?? 0, 20)
        XCTAssertLessThanOrEqual(day.max() ?? .infinity, 62)
    }

    func testNapAlreadyPlayingKeepsItsLength() {
        var e = engine()
        e.begin(.nap)
        e.tick(dt: 1.5, minX: 0, maxX: 1000)
        let drawn = e.duration
        e.setDayPart(.night)
        e.tick(dt: 1, minX: 0, maxX: 1000)
        XCTAssertEqual(e.snapshot.action, .sleep)
        XCTAssertEqual(e.duration, drawn)
    }

    // MARK: - Away

    func testAwayFinishesTheWalkThenStretchesAndSleeps() {
        var e = engine()
        run(&e, seconds: 1)
        XCTAssertEqual(e.snapshot.action, .walk)
        let routine = e.snapshot.routine
        e.setUserAway(true)
        XCTAssertEqual(e.snapshot.action, .walk, "the playing step goes on")
        var fellAsleep = 0
        let seen = run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping }, check: { before, after in
            if SpeechTriggers.events(from: observation(before), to: observation(after)).contains(.fellAsleep) {
                fellAsleep += 1
            }
        })
        XCTAssertEqual(seen, [.walk, .stretch, .sleep])
        XCTAssertTrue(e.snapshot.isAwaySleeping)
        XCTAssertEqual(e.snapshot.mode, .routine)
        XCTAssertEqual(e.snapshot.routine, routine, "the away sleep is not a routine")
        XCTAssertEqual(fellAsleep, 1)

        let x = e.snapshot.x
        run(&e, seconds: 600, check: { _, after in
            XCTAssertEqual(after.x, x)
            XCTAssertEqual(after.action, .sleep)
            XCTAssertTrue(after.isAwaySleeping)
        })
    }

    func testBackWakesWithStretchPausesThenResumesRoutines() {
        var e = engine()
        e.setUserAway(true)
        run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping })
        run(&e, seconds: 5)
        let asleep = e.snapshot
        e.setUserAway(false)
        // The wake starts at once, without waiting for the end of a sleep cycle.
        XCTAssertEqual(SpeechTriggers.events(from: observation(asleep), to: observation(e.snapshot)), [.woke])
        var woke = 0
        var pause = 0.0
        let x = e.snapshot.x
        let seen = run(&e, seconds: 10, until: { !$0.isPausing }, check: { before, after in
            if SpeechTriggers.events(from: observation(before), to: observation(after)).contains(.woke) { woke += 1 }
            XCTAssertFalse(after.isAwaySleeping)
            XCTAssertEqual(after.x, x)
            if after.action == .idle { pause += Self.dt }
        })
        XCTAssertEqual(Array(seen.prefix(2)), [.stretch, .idle])
        XCTAssertFalse(e.isPausing, "routines resumed")
        XCTAssertEqual(woke, 0, "woke once, when the stretch started")
        XCTAssertGreaterThanOrEqual(pause, 1 - Self.dt)
        XCTAssertLessThanOrEqual(pause, 2 + Self.dt)
    }

    func testFallbackPosesWhileAway() {
        let cases: [([PetAction], [PetAction], Bool)] = [
            (PetAction.allCases.filter { $0 != .stretch }, [.walk, .sleep], false),
            ([.walk, .idle, .sit, .stretch], [.walk, .stretch, .sit], false),
            ([.walk, .idle, .sit], [.walk, .sit], false),
            ([.walk, .idle], [.walk, .idle], false),
            ([.walk], [.walk], true),
        ]
        for (actions, expected, holds) in cases {
            var e = engine(actions)
            run(&e, seconds: 1)
            e.setUserAway(true)
            let seen = run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping })
            XCTAssertEqual(seen, expected, "\(actions)")
            XCTAssertTrue(e.snapshot.isAwaySleeping, "\(actions)")
            XCTAssertEqual(e.snapshot.holdsFirstFrame, holds, "\(actions)")
            let x = e.snapshot.x
            let pose = e.snapshot.action
            run(&e, seconds: 300, hovered: true, check: { _, after in
                XCTAssertEqual(after.x, x, "\(actions)")
                XCTAssertEqual(after.action, pose, "\(actions)")
                XCTAssertEqual(after.mode, .routine, "hovering never pets an away-sleeping pet")
            })
            e.setUserAway(false)
            let woke = run(&e, seconds: 5, hovered: false, until: { !$0.isPausing })
            let standing: PetAction = actions.contains(.idle) ? .idle : .walk
            let expectedWake: [PetAction] = (actions.contains(.stretch) ? [.stretch] : []) + [standing]
            XCTAssertEqual(Array(woke.prefix(expectedWake.count)), expectedWake, "\(actions)")
            XCTAssertFalse(e.isPausing, "\(actions)")
            XCTAssertFalse(e.snapshot.isAwaySleeping, "\(actions)")
        }
    }

    /// Review Focus 5: a pet with only walk stands on its held first frame and never moves while away.
    func testWalkOnlyPetStandsStillWhileAway() {
        var e = engine([.walk])
        run(&e, seconds: 2)
        e.setUserAway(true)
        run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping })
        let x = e.snapshot.x
        run(&e, seconds: 3_600, check: { _, after in
            XCTAssertEqual(after.x, x)
            XCTAssertTrue(after.holdsFirstFrame)
            XCTAssertTrue(after.isAwaySleeping)
        })
    }

    func testAwayDuringSprintSlowsThroughTheWalk() {
        var e = engine()
        e.tick(dt: Self.dt, minX: 0, maxX: 1000)
        e.begin(.sprint)
        run(&e, seconds: 0.5)
        e.setUserAway(true)
        let seen = run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping })
        XCTAssertEqual(seen, [.run, .walk, .stretch, .sleep])
    }

    func testAwayDuringPauseSleepsWhenThePauseEnds() {
        var e = engine()
        run(&e, seconds: 1)
        e.place(x: 300)
        e.setUserAway(true)
        var paused = 0.0
        let seen = run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping }, check: { _, after in
            if after.action == .idle { paused += Self.dt }
        })
        XCTAssertEqual(seen, [.idle, .stretch, .sleep])
        XCTAssertGreaterThanOrEqual(paused, 3 - Self.dt, "the place pause plays out")
        XCTAssertEqual(e.snapshot.x, 300)
    }

    /// Review Focus 5: away while falling waits for the landing and its pause.
    func testAwayWhileFallingWaitsForTheLanding() {
        var e = engine()
        run(&e, seconds: 1)
        e.drop(x: 300, height: 1000)
        e.setUserAway(true)
        let seen = run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping })
        XCTAssertEqual(seen, [.fall, .idle, .stretch, .sleep])
        XCTAssertEqual(e.snapshot.height, 0)
    }

    /// Review Focus 5: away while petted waits for the petting and its pause.
    func testAwayWhilePettedWaitsForThePetting() {
        var e = engine()
        run(&e, seconds: 0.5, hovered: true)
        XCTAssertEqual(e.snapshot.mode, .petted)
        e.setUserAway(true)
        run(&e, seconds: 2, hovered: true, check: { _, after in XCTAssertEqual(after.mode, .petted) })
        let seen = run(&e, seconds: 30, hovered: false, until: { $0.snapshot.isAwaySleeping })
        XCTAssertEqual(seen, [.petted, .idle, .stretch, .sleep])
    }

    /// Review Focus 5: back while still stretching into sleep keeps the stretch going, then pauses.
    func testBackDuringTheStretchIntoSleepWakesCleanly() {
        var e = engine()
        e.setUserAway(true)
        run(&e, seconds: 30, until: { $0.snapshot.action == .stretch })
        run(&e, seconds: 0.3)
        let elapsed = e.snapshot.elapsedInAction
        e.setUserAway(false)
        XCTAssertEqual(e.snapshot.action, .stretch)
        XCTAssertEqual(e.snapshot.elapsedInAction, elapsed, "the stretch does not restart")
        let seen = run(&e, seconds: 10, until: { !$0.isPausing }, check: { _, after in
            XCTAssertNotEqual(after.action, .sleep)
            XCTAssertFalse(after.isAwaySleeping)
        })
        XCTAssertEqual(Array(seen.prefix(2)), [.stretch, .idle])
        XCTAssertFalse(e.isPausing)
    }

    /// Review Focus 5: back one tick after falling asleep wakes with the stretch.
    func testBackOneTickAfterFallingAsleepWakes() {
        var e = engine()
        e.setUserAway(true)
        run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping })
        e.tick(dt: Self.dt, minX: 0, maxX: 1000)
        XCTAssertEqual(e.snapshot.action, .sleep)
        e.setUserAway(false)
        let seen = run(&e, seconds: 10, until: { !$0.isPausing })
        XCTAssertEqual(Array(seen.prefix(2)), [.stretch, .idle])
        XCTAssertFalse(e.snapshot.isAwaySleeping)
    }

    /// Review Focus 5: the away sleep never starts the nap cooldown.
    func testWakingFromAwaySleepStartsTheNapCooldown() {
        var e = engine()
        e.begin(.nap)
        XCTAssertEqual(e.snapshot.action, .stretch)
        e.place(x: 400)
        XCTAssertEqual(e.snapshot.routine, .nap, "the pause keeps the nap as the last routine")
        XCTAssertEqual(e.timeSinceNap, .infinity)
        e.setUserAway(true)
        run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping })
        XCTAssertEqual(e.snapshot.action, .sleep)
        XCTAssertEqual(e.snapshot.routine, .nap)
        run(&e, seconds: 200)
        e.setUserAway(false)
        XCTAssertEqual(e.timeSinceNap, 0, "coming back starts the cooldown, as waking from a nap does")
        run(&e, seconds: 10, until: { !$0.isPausing })
        XCTAssertFalse(e.isPausing)
        XCTAssertLessThan(e.timeSinceNap, 10)
    }

    /// Over many seeds, a pet that woke for the user's return never picks a nap within the cooldown.
    func testNoNapWithinTheCooldownAfterComingBack() {
        var napsAfterCooldown = 0
        for seed in 0..<200 as Range<UInt64> {
            var e = engine(seed: seed)
            e.setUserAway(true)
            run(&e, seconds: 120, until: { $0.snapshot.isAwaySleeping })
            XCTAssertTrue(e.snapshot.isAwaySleeping, "seed \(seed) never fell asleep")
            run(&e, seconds: 30)
            e.setUserAway(false)
            var napped = false
            run(&e, seconds: BehaviorEngine<SplitMix64>.napCooldown - 1, check: { _, after in
                if after.routine == .nap { napped = true }
            })
            XCTAssertFalse(napped, "seed \(seed) napped within the cooldown after coming back")
            // Only whether naps come back is checked here. The ticks skip `run`'s movement checks, which flag the
            // pre-existing edge-brake jolt (a sprint braking into the edge hands over to its slow-down walk; present
            // since change #40 and reproduced identically before this plan) on a few seeds over 600 s.
            for _ in 0..<Int(600 / Self.dt) where !napped {
                e.tick(dt: Self.dt, minX: 0, maxX: 1000)
                napped = e.snapshot.routine == .nap
            }
            if napped { napsAfterCooldown += 1 }
        }
        XCTAssertGreaterThan(napsAfterCooldown, 0, "naps return once the cooldown is over")
    }

    /// Away during a nap's stretch into sleep: that stretch is the only one, then the away sleep.
    func testAwayDuringTheNapsFirstStretchStretchesOnce() {
        var e = engine()
        e.begin(.nap)
        run(&e, seconds: 0.3)
        XCTAssertEqual(e.snapshot.action, .stretch)
        e.setUserAway(true)
        var restarts = 0
        let seen = run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping }, check: { before, after in
            if after.action == .stretch, after.elapsedInAction < before.elapsedInAction { restarts += 1 }
        })
        XCTAssertEqual(seen, [.stretch, .sleep])
        XCTAssertEqual(restarts, 0, "a second stretch started")
        XCTAssertTrue(e.snapshot.isAwaySleeping)
    }

    /// Away during a nap's waking stretch: no second stretch before the away sleep.
    func testAwayDuringTheNapsWakingStretchStretchesOnce() {
        var e = engine()
        e.begin(.nap)
        run(&e, seconds: 200, until: { $0.stepIndex == 2 })
        XCTAssertEqual(e.snapshot.action, .stretch)
        e.setUserAway(true)
        var restarts = 0
        let seen = run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping }, check: { before, after in
            if after.action == .stretch, after.elapsedInAction < before.elapsedInAction { restarts += 1 }
        })
        XCTAssertEqual(seen, [.stretch, .sleep])
        XCTAssertEqual(restarts, 0, "a second stretch started")
        XCTAssertTrue(e.snapshot.isAwaySleeping)
    }

    /// A nap already asleep becomes the away sleep; waking on return starts the cooldown.
    func testNapAsleepStaysAsleepAndWakingStartsTheCooldown() {
        var e = engine()
        e.begin(.nap)
        e.tick(dt: 1.5, minX: 0, maxX: 1000)
        XCTAssertEqual(e.snapshot.action, .sleep)
        let elapsed = e.snapshot.elapsedInAction
        e.setUserAway(true)
        XCTAssertTrue(e.snapshot.isAwaySleeping)
        XCTAssertEqual(e.snapshot.elapsedInAction, elapsed)
        run(&e, seconds: 400, check: { _, after in
            XCTAssertEqual(after.action, .sleep)
            XCTAssertTrue(after.isAwaySleeping)
        })
        e.setUserAway(false)
        let seen = run(&e, seconds: 10, until: { !$0.isPausing })
        XCTAssertEqual(Array(seen.prefix(2)), [.stretch, .idle])
        XCTAssertLessThan(e.timeSinceNap, 10)
    }

    /// Back before the pet got to sleep: nothing visible happens.
    func testBackBeforeSleepingChangesNothing() {
        var a = engine(seed: 7)
        var b = engine(seed: 7)
        run(&a, seconds: 1)
        run(&b, seconds: 1)
        a.setUserAway(true)
        run(&a, seconds: 0.5)
        a.setUserAway(false)
        run(&b, seconds: 0.5)
        for _ in 0..<3_000 {
            a.tick(dt: Self.dt, minX: 0, maxX: 1000)
            b.tick(dt: Self.dt, minX: 0, maxX: 1000)
            XCTAssertEqual(a.snapshot, b.snapshot)
        }
    }

    func testDraggedAwayPetSleepsAgainAfterThePause() {
        var e = engine()
        e.setUserAway(true)
        run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping })
        e.place(x: 200)
        XCTAssertFalse(e.snapshot.isAwaySleeping)
        XCTAssertEqual(e.snapshot.action, .idle)
        let seen = run(&e, seconds: 30, until: { $0.snapshot.isAwaySleeping })
        XCTAssertEqual(seen, [.idle, .stretch, .sleep])
        XCTAssertEqual(e.snapshot.x, 200)
    }
}

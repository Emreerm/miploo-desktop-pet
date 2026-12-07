import XCTest
@testable import ScreenPetCore

/// A run that hands over to a walk without stopping, and braking before the screen edge.
final class BehaviorHandoverTests: XCTestCase {
    private typealias Engine = BehaviorEngine<SplitMix64>
    private static let wide = 1440.0

    private func timings(_ actions: [PetAction]) -> [PetAction: ActionTiming] {
        Dictionary(uniqueKeysWithValues: actions.map {
            ($0, ActionTiming(frameCount: $0.expectedFrameCount, fps: $0.defaultFPS))
        })
    }

    private func engine(startX: Double, seed: UInt64 = 42) -> Engine {
        BehaviorEngine(actions: timings(PetAction.allCases), startX: startX, rng: SplitMix64(seed: seed))
    }

    /// One tick of a recorded run.
    private struct Tick {
        var action: PetAction
        var stepIndex: Int
        var distance: Double
        var x: Double
    }

    /// Plays from the current step until the plan's step 2 (or a new routine) starts.
    private func record(_ e: inout Engine, dt: Double, minX: Double, maxX: Double) -> [Tick] {
        var ticks: [Tick] = []
        for _ in 0..<Int(60 / dt) {
            let before = e.snapshot.x
            e.tick(dt: dt, minX: minX, maxX: maxX)
            ticks.append(Tick(action: e.snapshot.action, stepIndex: e.stepIndex,
                              distance: abs(e.snapshot.x - before), x: e.snapshot.x))
            if e.snapshot.action == .idle { break }
        }
        return ticks
    }

    private let sprintSteps = [
        RoutineStep(.run, .seconds(3...3)), RoutineStep(.walk, .playthrough), RoutineStep(.idle, .seconds(2...2)),
    ]

    // MARK: - Run hands over to walk

    func testRunHandsOverToWalkWithoutStopping() {
        let dt = 1.0 / 30.0
        var e = engine(startX: 0)
        e.tick(dt: 0.01, minX: -1e9, maxX: 1e9)
        e.begin(.sprint, steps: sprintSteps)
        let ticks = record(&e, dt: dt, minX: -1e9, maxX: 1e9)
        let speeds = ticks.map { $0.distance / dt }
        guard let lastFullRun = ticks.indices.last(where: { ticks[$0].action == .run && speeds[$0] > 110 - 1e-6 }),
              let firstWalk = ticks.firstIndex(where: { $0.action == .walk }) else {
            return XCTFail("no run then walk")
        }
        XCTAssertEqual(speeds[firstWalk + 1], 40, accuracy: 1e-6, "the walk starts at full walk speed")
        // The walk lasts one cycle (0.89 s); its ease-out is the last 0.3 s.
        let walkTicks = ticks.indices.filter { ticks[$0].action == .walk }
        let easeOutStart = walkTicks.first! + Int(((8.0 / 9.0 - 0.3) / dt).rounded(.down)) - 1
        for i in lastFullRun...easeOutStart {
            XCTAssertGreaterThanOrEqual(speeds[i], 40 - 1e-6, "tick \(i) \(ticks[i].action)")
        }
        let run = ticks[lastFullRun...].filter { $0.action == .run }.map(\.distance)
        XCTAssertGreaterThan(run.count, 5, "the run eases over 0.3 s")
        XCTAssertEqual(run, run.sorted(by: >), "the run slows down steadily")
        XCTAssertLessThan(speeds[ticks.count - 2], 40 * 0.25, "the walk still eases out to 0")
    }

    func testHandoverTravelDoesNotDependOnTickRate() {
        func travel(_ dt: Double) -> Double {
            var e = engine(startX: 0)
            e.tick(dt: 0.01, minX: -1e9, maxX: 1e9)
            e.begin(.sprint, steps: sprintSteps)
            let start = e.snapshot.x
            _ = record(&e, dt: dt, minX: -1e9, maxX: 1e9)
            return abs(e.snapshot.x - start)
        }
        let fast = travel(1.0 / 30.0)
        let slow = travel(1.0 / 5.0)
        XCTAssertGreaterThan(fast, 300)
        XCTAssertEqual(fast, slow, accuracy: 0.5)
    }

    func testRampWithLevels() {
        let run = SpeedRamp(duration: 2, startLevel: 0, endLevel: 40.0 / 110.0)
        XCTAssertEqual(run.factor(at: 1.85), (1 + 40.0 / 110.0) / 2, accuracy: 1e-12)
        XCTAssertEqual(run.factor(at: 2), 40.0 / 110.0, accuracy: 1e-12)
        XCTAssertEqual(run.distance(from: 1.7, to: 2), 0.3 * (1 + 40.0 / 110.0) / 2, accuracy: 1e-12)
        let walk = SpeedRamp(duration: 1, startLevel: 1, endLevel: 0)
        XCTAssertEqual(walk.factor(at: 0), 1)
        XCTAssertEqual(walk.distance(from: 0, to: 1), 0.85, accuracy: 1e-12)
        XCTAssertEqual(walk.distance(from: 0, to: 0.4) + walk.distance(from: 0.4, to: 1), 0.85, accuracy: 1e-12)
    }

    // MARK: - Braking before the edge

    /// Heads right from `wide - 400` at full speed into the right edge with one long moving step.
    private func approachEdge(_ action: PetAction, dt: Double) -> [Tick] {
        for seed in UInt64(0)..<100 {
            var e = engine(startX: 720, seed: seed)
            e.place(x: Self.wide - 400)
            e.tick(dt: 0.01, minX: 0, maxX: Self.wide)
            e.begin(.sprint, steps: [RoutineStep(action, .seconds(30...30)), RoutineStep(.idle, .seconds(5...5))])
            guard e.snapshot.facing == .right else { continue }
            return record(&e, dt: dt, minX: 0, maxX: Self.wide)
        }
        XCTFail("never faced right")
        return []
    }

    func testBrakesSmoothlyIntoTheEdge() {
        let dt = 1.0 / 30.0
        for (action, speed) in [(PetAction.walk, 40.0), (.run, 110.0)] {
            let ticks = approachEdge(action, dt: dt)
            guard let last = ticks.last, ticks.count > 10 else { return XCTFail("\(action)") }
            XCTAssertEqual(last.x, Self.wide, "\(action) ends at the edge")
            XCTAssertEqual(last.action, .idle, "\(action) stands on arrival")
            XCTAssertTrue(ticks.allSatisfy { $0.x <= Self.wide })
            let fullTick = speed * dt
            let moving = Array(ticks.dropLast())
            guard let braking = moving.lastIndex(where: { $0.distance > fullTick - 1e-6 }) else {
                return XCTFail("\(action) never reached full speed")
            }
            let stretch = moving[braking...].map(\.distance)
            XCTAssertGreaterThan(stretch.count, 3, "\(action) brakes over several ticks")
            for (a, b) in zip(stretch, stretch.dropFirst()) {
                XCTAssertLessThanOrEqual(b, a + 1e-9, "\(action) slows monotonically")
            }
            XCTAssertLessThan(last.distance, 0.25 * fullTick, "\(action) arrival tick")
            XCTAssertLessThan(moving.last!.distance, 0.25 * fullTick, "\(action) tick before the end")
        }
    }

    func testBrakingAtFiveHertzStillEndsAtTheEdge() {
        let dt = 1.0 / 5.0
        for (action, speed) in [(PetAction.walk, 40.0), (.run, 110.0)] {
            let ticks = approachEdge(action, dt: dt)
            guard let last = ticks.last else { return XCTFail("\(action)") }
            XCTAssertEqual(last.x, Self.wide)
            XCTAssertEqual(last.action, .idle)
            XCTAssertTrue(ticks.allSatisfy { $0.x <= Self.wide })
            XCTAssertLessThan(last.distance, 0.5 * speed * dt, "\(action): no jump from full speed to 0")
        }
    }

    func testBrakingNeverCrawls() {
        let ticks = approachEdge(.walk, dt: 1.0 / 120.0)
        XCTAssertEqual(ticks.last?.x, Self.wide)
        let slow = ticks.filter { $0.action == .walk && $0.distance < 1e-3 }
        XCTAssertLessThan(slow.count, 5, "no long crawl toward the edge")
    }
}

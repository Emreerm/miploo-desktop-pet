import XCTest
@testable import ScreenPetCore

/// `HoverRules` decides what the app reports to `BehaviorEngine.setHovered`; these tests drive both together
/// at the app's 30 Hz tick, so "petting" means the engine actually entered `.petted`.
final class HoverRulesTests: XCTestCase {
    private typealias Engine = BehaviorEngine<SplitMix64>
    private let dt = 1.0 / 30.0

    private struct Point {
        var x: Double
        var y: Double
    }

    private func engine() -> Engine {
        let timings = Dictionary(uniqueKeysWithValues: PetAction.allCases.map {
            ($0, ActionTiming(frameCount: $0.expectedFrameCount, fps: $0.defaultFPS))
        })
        return BehaviorEngine(actions: timings, startX: 500, rng: SplitMix64(seed: 42))
    }

    /// One app tick: the rules judge the cursor, the engine gets the result, then advances.
    private func tick(_ rules: inout HoverRules, _ engine: inout Engine, cursor: Point, onPet: Bool) {
        let hovered = rules.update(cursorX: cursor.x, cursorY: cursor.y, onPet: onPet,
                                   isPetted: engine.snapshot.mode == .petted)
        engine.setHovered(hovered)
        engine.tick(dt: dt, minX: 0, maxX: 1000)
    }

    /// Runs `seconds` of ticks; `cursor` gets the tick number.
    private func run(_ rules: inout HoverRules, _ engine: inout Engine, seconds: Double,
                     cursor: (Int) -> Point, onPet: Bool = true,
                     check: (BehaviorSnapshot) -> Void = { _ in }) {
        for i in 0..<Int((seconds / dt).rounded()) {
            tick(&rules, &engine, cursor: cursor(i), onPet: onPet)
            check(engine.snapshot)
        }
    }

    /// The cursor is moved off the pet, then onto it, where it stays at `rest`.
    private func moveOnto(_ rules: inout HoverRules, _ engine: inout Engine, rest: Point) {
        tick(&rules, &engine, cursor: Point(x: rest.x - 300, y: rest.y), onPet: false)
        tick(&rules, &engine, cursor: Point(x: rest.x - 150, y: rest.y), onPet: false)
        tick(&rules, &engine, cursor: rest, onPet: true)
    }

    func testRestTolerance() {
        XCTAssertEqual(HoverRules.restTolerance, 3)
    }

    // MARK: - Starting

    func testPetArrivingUnderAParkedCursorIsNeverPetted() {
        var rules = HoverRules()
        var e = engine()
        let parked = Point(x: 500, y: 10)
        run(&rules, &e, seconds: 1, cursor: { _ in parked }, onPet: false)
        run(&rules, &e, seconds: 10, cursor: { _ in parked }) { XCTAssertNotEqual($0.mode, .petted) }
    }

    func testCursorMovedOntoThePetAndRestingStartsPettingAfterTheDwell() {
        var rules = HoverRules()
        var e = engine()
        let rest = Point(x: 500, y: 10)
        moveOnto(&rules, &e, rest: rest)
        run(&rules, &e, seconds: 0.36, cursor: { _ in rest }) { XCTAssertNotEqual($0.mode, .petted) }
        run(&rules, &e, seconds: 0.1, cursor: { _ in rest })
        XCTAssertEqual(e.snapshot.mode, .petted)
    }

    func testCursorParkedOnThePetMovingWithinItStartsPetting() {
        var rules = HoverRules()
        var e = engine()
        run(&rules, &e, seconds: 2, cursor: { _ in Point(x: 500, y: 10) })
        XCTAssertNotEqual(e.snapshot.mode, .petted)
        let rest = Point(x: 520, y: 14)
        tick(&rules, &e, cursor: rest, onPet: true)
        run(&rules, &e, seconds: 0.5, cursor: { _ in rest })
        XCTAssertEqual(e.snapshot.mode, .petted)
    }

    func testSlowContinuousPassDoesNotPet() {
        for speed in [15.0, 60.0, 200.0] {
            var rules = HoverRules()
            var e = engine()
            run(&rules, &e, seconds: 10, cursor: { Point(x: 100 + speed * Double($0) * self.dt, y: 10) }) {
                XCTAssertNotEqual($0.mode, .petted, "\(speed) pt/s")
            }
        }
    }

    func testSmallJitterWhileRestingStillPets() {
        var rules = HoverRules()
        var e = engine()
        let rest = Point(x: 500, y: 10)
        moveOnto(&rules, &e, rest: rest)
        let jitter = { (i: Int) in Point(x: rest.x + (i.isMultiple(of: 2) ? 2 : -2), y: rest.y + (i % 3 == 0 ? 1 : 0)) }
        run(&rules, &e, seconds: 0.5, cursor: jitter)
        XCTAssertEqual(e.snapshot.mode, .petted)
        run(&rules, &e, seconds: 5, cursor: jitter) { XCTAssertEqual($0.mode, .petted) }
    }

    func testPetReturningUnderAParkedCursorDoesNotCount() {
        var rules = HoverRules()
        var e = engine()
        let rest = Point(x: 500, y: 10)
        moveOnto(&rules, &e, rest: rest)
        run(&rules, &e, seconds: 0.2, cursor: { _ in rest })
        // The pet walks out from under the cursor before the dwell fills, then comes back.
        run(&rules, &e, seconds: 1, cursor: { _ in rest }, onPet: false)
        run(&rules, &e, seconds: 5, cursor: { _ in rest }) { XCTAssertNotEqual($0.mode, .petted) }
    }

    // MARK: - While petted

    func testStrokingThePetKeepsPetting() {
        var rules = HoverRules()
        var e = engine()
        let rest = Point(x: 500, y: 10)
        moveOnto(&rules, &e, rest: rest)
        run(&rules, &e, seconds: 0.5, cursor: { _ in rest })
        XCTAssertEqual(e.snapshot.mode, .petted)
        run(&rules, &e, seconds: 3, cursor: { Point(x: 480 + Double($0 % 20) * 4, y: 10) }) {
            XCTAssertEqual($0.mode, .petted)
        }
    }

    func testLeavingLingersThenEndsPetting() {
        var rules = HoverRules()
        var e = engine()
        let rest = Point(x: 500, y: 10)
        moveOnto(&rules, &e, rest: rest)
        run(&rules, &e, seconds: 0.5, cursor: { _ in rest })
        XCTAssertEqual(e.snapshot.mode, .petted)
        let away = Point(x: 900, y: 400)
        run(&rules, &e, seconds: 0.5, cursor: { _ in away }, onPet: false)
        XCTAssertEqual(e.snapshot.mode, .petted)
        run(&rules, &e, seconds: 0.2, cursor: { _ in away }, onPet: false)
        XCTAssertEqual(e.snapshot.mode, .routine)
    }

    func testSleepingPetIsNotWoken() {
        var rules = HoverRules()
        var e = engine()
        e.begin(.nap)
        while e.snapshot.action != .sleep {
            e.tick(dt: 0.05, minX: 0, maxX: 1000)
        }
        let rest = Point(x: 500, y: 10)
        moveOnto(&rules, &e, rest: rest)
        run(&rules, &e, seconds: 2, cursor: { _ in rest }) { s in
            XCTAssertEqual(s.action, .sleep)
            XCTAssertEqual(s.mode, .routine)
        }
    }

    // MARK: - Pure rule

    func testFirstSampleIsTreatedAsParked() {
        var rules = HoverRules()
        XCTAssertFalse(rules.update(cursorX: 10, cursorY: 10, onPet: true, isPetted: false))
        XCTAssertFalse(rules.update(cursorX: 10, cursorY: 10, onPet: true, isPetted: false))
    }

    func testMovingTickIsNotHoverButTheRestAfterItIs() {
        var rules = HoverRules()
        XCTAssertFalse(rules.update(cursorX: 0, cursorY: 0, onPet: false, isPetted: false))
        XCTAssertFalse(rules.update(cursorX: 50, cursorY: 0, onPet: true, isPetted: false))
        XCTAssertTrue(rules.update(cursorX: 50, cursorY: 0, onPet: true, isPetted: false))
        XCTAssertFalse(rules.update(cursorX: 50, cursorY: 0, onPet: false, isPetted: false))
    }

    func testOffThePetIsNeverHoverEvenWhilePetted() {
        var rules = HoverRules()
        XCTAssertFalse(rules.update(cursorX: 0, cursorY: 0, onPet: false, isPetted: true))
        XCTAssertFalse(rules.update(cursorX: 90, cursorY: 0, onPet: false, isPetted: true))
        XCTAssertTrue(rules.update(cursorX: 90, cursorY: 0, onPet: true, isPetted: true))
    }

    func testNonFiniteCursorIsNotHoverAndForgetsTheRest() {
        var rules = HoverRules()
        _ = rules.update(cursorX: 0, cursorY: 0, onPet: false, isPetted: false)
        _ = rules.update(cursorX: 50, cursorY: 0, onPet: true, isPetted: false)
        XCTAssertFalse(rules.update(cursorX: .nan, cursorY: 0, onPet: true, isPetted: false))
        XCTAssertFalse(rules.update(cursorX: 50, cursorY: 0, onPet: true, isPetted: false))
    }
}

import XCTest
@testable import ScreenPetCore

final class TourScriptTests: XCTestCase {
    private func input(_ events: Set<SpeechEvent> = [], guide: Bool = true, bubbles: Bool = true,
                       away: Bool = false, card: Bool = false, skip: Bool = false) -> TourScript.Input {
        TourScript.Input(events: events, guideIsPresent: guide, bubblesEnabled: bubbles,
                         isUserAway: away, cardIsOpen: card, skipRequested: skip)
    }

    /// A script started at 0 that has just shown `.petMe` (at 3 s).
    private func atPetMe() -> TourScript {
        var script = TourScript(start: 0, bubblesEnabled: true)
        XCTAssertEqual(script.step(now: 0, input: input()), [.show(.hello)])
        XCTAssertEqual(script.step(now: 3, input: input()), [.show(.petMe)])
        return script
    }

    /// A script that has just shown `.liftMe` (at 6.5 s, after petting at 5 s).
    private func atLiftMe() -> TourScript {
        var script = atPetMe()
        XCTAssertEqual(script.step(now: 5, input: input([.petted])), [.cheer(.petMe)])
        XCTAssertEqual(script.step(now: 6.5, input: input()), [.show(.liftMe)])
        return script
    }

    func testValues() {
        XCTAssertEqual(TourScript.limits, [.hello: 3, .petMe: 20, .liftMe: 20, .dropMe: 20,
                                           .lookUp: 2, .makeYourOwn: 120])
        XCTAssertEqual(TourScript.cheerPause, 1.5)
    }

    func testFirstCallShowsHelloAndHelloEndsAfterItsLimit() {
        var script = TourScript(start: 10, bubblesEnabled: true)
        XCTAssertEqual(script.step, .hello)
        XCTAssertEqual(script.step(now: 10, input: input()), [.show(.hello)])
        XCTAssertEqual(script.step(now: 12.9, input: input()), [])
        XCTAssertEqual(script.step(now: 13, input: input()), [.show(.petMe)])
        XCTAssertEqual(script.step, .petMe)
    }

    func testTheWholeTourByTheUsersHand() {
        var script = atLiftMe()
        XCTAssertEqual(script.step(now: 8, input: input([.pickedUp])), [.cheer(.liftMe)])
        XCTAssertEqual(script.step(now: 9.4, input: input()), [])
        XCTAssertEqual(script.step(now: 9.5, input: input()), [.show(.dropMe)])
        XCTAssertEqual(script.step(now: 10, input: input([.landed])), [.cheer(.dropMe)])
        XCTAssertEqual(script.step(now: 11.5, input: input()), [.show(.lookUp)])
        XCTAssertEqual(script.step(now: 13.4, input: input()), [])
        XCTAssertEqual(script.step(now: 13.5, input: input()), [.openCard, .show(.makeYourOwn)])
        XCTAssertEqual(script.step(now: 14, input: input(card: true)), [])
        XCTAssertEqual(script.step(now: 30, input: input(card: true)), [])
        XCTAssertFalse(script.isFinished)
        XCTAssertEqual(script.step(now: 31, input: input()), [.finished])
        XCTAssertTrue(script.isFinished)
        XCTAssertNil(script.step)
        XCTAssertEqual(script.step(now: 32, input: input()), [])
    }

    func testCheerPausesBeforeTheNextStep() {
        var script = atPetMe()
        XCTAssertEqual(script.step(now: 5, input: input([.petted])), [.cheer(.petMe)])
        XCTAssertEqual(script.step(now: 6.4, input: input()), [])
        XCTAssertEqual(script.step(now: 6.5, input: input()), [.show(.liftMe)])
    }

    func testATimedOutStepGivesNoCheer() {
        var script = atPetMe()
        XCTAssertEqual(script.step(now: 22.9, input: input()), [])
        XCTAssertEqual(script.step(now: 23, input: input()), [.show(.liftMe)])
    }

    func testLiftTimedOutSkipsDrop() {
        var script = atLiftMe()
        XCTAssertEqual(script.step(now: 26.4, input: input()), [])
        XCTAssertEqual(script.step(now: 26.5, input: input()), [.show(.lookUp)])
    }

    func testDropTimesOut() {
        var script = atLiftMe()
        XCTAssertEqual(script.step(now: 8, input: input([.pickedUp])), [.cheer(.liftMe)])
        XCTAssertEqual(script.step(now: 9.5, input: input()), [.show(.dropMe)])
        XCTAssertEqual(script.step(now: 29.5, input: input()), [.show(.lookUp)])
    }

    func testPickedUpWhileAskedToPetGoesToDropWithoutCheer() {
        var script = atPetMe()
        XCTAssertEqual(script.step(now: 4, input: input([.pickedUp])), [.show(.dropMe)])
        XCTAssertEqual(script.step(now: 5, input: input([.landed])), [.cheer(.dropMe)])
        XCTAssertEqual(script.step(now: 6.5, input: input()), [.show(.lookUp)])
    }

    func testPickedUpWinsOverPettedInTheSameTick() {
        var script = atPetMe()
        XCTAssertEqual(script.step(now: 4, input: input([.petted, .pickedUp])), [.show(.dropMe)])
    }

    func testLandedWhileAskedToLiftGoesToLookUp() {
        var script = atLiftMe()
        XCTAssertEqual(script.step(now: 7, input: input([.landed])), [.show(.lookUp)])
    }

    func testLandingDuringTheLiftCheerCompletesDrop() {
        var script = atLiftMe()
        XCTAssertEqual(script.step(now: 8, input: input([.pickedUp])), [.cheer(.liftMe)])
        XCTAssertEqual(script.step(now: 8.5, input: input([.landed])), [])
        XCTAssertEqual(script.step(now: 9.5, input: input()), [.cheer(.dropMe)])
        XCTAssertEqual(script.step(now: 11, input: input()), [.show(.lookUp)])
    }

    func testPettingDuringHelloCompletesPetMe() {
        var script = TourScript(start: 0, bubblesEnabled: true)
        XCTAssertEqual(script.step(now: 0, input: input()), [.show(.hello)])
        XCTAssertEqual(script.step(now: 1, input: input([.petted])), [])
        XCTAssertEqual(script.step(now: 3, input: input()), [.cheer(.petMe)])
        XCTAssertEqual(script.step(now: 4.5, input: input()), [.show(.liftMe)])
    }

    func testEventsOutsideTheActionStepsAreIgnored() {
        var script = atLiftMe()
        XCTAssertEqual(script.step(now: 7, input: input([.petted])), [])
        XCTAssertEqual(script.step(now: 26.5, input: input()), [.show(.lookUp)])
        XCTAssertEqual(script.step(now: 27, input: input([.petted, .pickedUp, .landed])), [])
        XCTAssertEqual(script.step(now: 28.5, input: input()), [.openCard, .show(.makeYourOwn)])
        XCTAssertEqual(script.step(now: 29, input: input([.petted, .pickedUp, .landed], card: true)), [])
    }

    func testMakeYourOwnTimesOutAndClosesTheCard() {
        var script = atLiftMe()
        XCTAssertEqual(script.step(now: 26.5, input: input()), [.show(.lookUp)])
        XCTAssertEqual(script.step(now: 28.5, input: input()), [.openCard, .show(.makeYourOwn)])
        XCTAssertEqual(script.step(now: 148.4, input: input(card: true)), [])
        XCTAssertEqual(script.step(now: 148.5, input: input(card: true)), [.closeCard, .finished])
    }

    func testMakeYourOwnTimesOutWhenTheCardNeverOpened() {
        var script = atLiftMe()
        XCTAssertEqual(script.step(now: 26.5, input: input()), [.show(.lookUp)])
        XCTAssertEqual(script.step(now: 28.5, input: input()), [.openCard, .show(.makeYourOwn)])
        XCTAssertEqual(script.step(now: 100, input: input()), [], "a card that never opened has not closed")
        XCTAssertEqual(script.step(now: 148.5, input: input()), [.finished])
    }

    func testAwayStopsTheClockAndReturnShowsTheStepAgain() {
        var script = atPetMe()
        XCTAssertEqual(script.step(now: 10, input: input()), [])
        for now in stride(from: 11.0, through: 100, by: 1) {
            XCTAssertEqual(script.step(now: now, input: input([.petted], away: true)), [], "away at \(now)")
        }
        XCTAssertEqual(script.step(now: 101, input: input()), [.show(.petMe)])
        XCTAssertEqual(script.step(now: 113, input: input()), [])
        XCTAssertEqual(script.step(now: 114, input: input()), [.show(.liftMe)])
    }

    func testReturningDuringACheerPauseGoesOn() {
        var script = atPetMe()
        XCTAssertEqual(script.step(now: 5, input: input([.petted])), [.cheer(.petMe)])
        XCTAssertEqual(script.step(now: 5.5, input: input(away: true)), [])
        XCTAssertEqual(script.step(now: 60, input: input(away: true)), [])
        XCTAssertEqual(script.step(now: 61, input: input()), [.show(.liftMe)])
    }

    func testAwayDuringMakeYourOwnReshowsIt() {
        var script = atLiftMe()
        XCTAssertEqual(script.step(now: 26.5, input: input()), [.show(.lookUp)])
        XCTAssertEqual(script.step(now: 27, input: input(away: true)), [])
        XCTAssertEqual(script.step(now: 50, input: input()), [.show(.lookUp)])
        XCTAssertEqual(script.step(now: 51.9, input: input()), [], "away time is not counted")
        XCTAssertEqual(script.step(now: 52, input: input()), [.openCard, .show(.makeYourOwn)])
        XCTAssertEqual(script.step(now: 53, input: input(away: true, card: true)), [])
        XCTAssertEqual(script.step(now: 500, input: input(card: true)), [.show(.makeYourOwn)])
        XCTAssertEqual(script.step(now: 501, input: input()), [.finished])
    }

    func testSkipFinishes() {
        var script = atPetMe()
        XCTAssertEqual(script.step(now: 4, input: input(skip: true)), [.finished])
        XCTAssertTrue(script.isFinished)
        XCTAssertNil(script.step)
        XCTAssertEqual(script.step(now: 5, input: input(skip: true)), [])
    }

    func testSkipWithTheCardOpenClosesIt() {
        var script = atLiftMe()
        XCTAssertEqual(script.step(now: 26.5, input: input()), [.show(.lookUp)])
        XCTAssertEqual(script.step(now: 28.5, input: input()), [.openCard, .show(.makeYourOwn)])
        XCTAssertEqual(script.step(now: 29, input: input(card: true, skip: true)), [.closeCard, .finished])
    }

    func testGuideGoneOrBubblesOffFinishes() {
        var gone = atPetMe()
        XCTAssertEqual(gone.step(now: 4, input: input(guide: false)), [.finished])
        var silent = atPetMe()
        XCTAssertEqual(silent.step(now: 4, input: input(bubbles: false)), [.finished])
        var awayAndGone = atPetMe()
        XCTAssertEqual(awayAndGone.step(now: 4, input: input(guide: false, away: true)), [.finished])
    }

    func testEndingOnTheFirstCall() {
        var script = TourScript(start: 0, bubblesEnabled: true)
        XCTAssertEqual(script.step(now: 0, input: input(guide: false)), [.finished])
        XCTAssertTrue(script.isFinished)
    }

    func testStartedWithBubblesOffOpensOnlyTheCard() {
        var script = TourScript(start: 0, bubblesEnabled: false)
        XCTAssertEqual(script.step(now: 0, input: input(guide: false, bubbles: false)), [.openCard])
        XCTAssertEqual(script.step(now: 1, input: input(guide: false, bubbles: false, card: true)), [])
        XCTAssertEqual(script.step(now: 50, input: input(guide: false, bubbles: false, card: true)), [])
        XCTAssertEqual(script.step(now: 51, input: input(guide: false, bubbles: false)), [.finished])
        XCTAssertEqual(script.step(now: 52, input: input()), [])
    }

    func testCardOnlyTimesOut() {
        var script = TourScript(start: 0, bubblesEnabled: false)
        XCTAssertEqual(script.step(now: 0, input: input(bubbles: false)), [.openCard])
        XCTAssertEqual(script.step(now: 119.9, input: input(bubbles: false, card: true)), [])
        XCTAssertEqual(script.step(now: 120, input: input(bubbles: false, card: true)), [.closeCard, .finished])
    }

    func testCardOnlySkip() {
        var script = TourScript(start: 0, bubblesEnabled: false)
        XCTAssertEqual(script.step(now: 0, input: input(bubbles: false)), [.openCard])
        XCTAssertEqual(script.step(now: 1, input: input(bubbles: false, card: true, skip: true)),
                       [.closeCard, .finished])
    }

    // MARK: - Random inputs

    /// Whatever the input, the tour is over once the time not spent away reaches the sum of the limits plus
    /// three cheer pauses; `finished` comes exactly once and nothing follows it.
    func testRandomInputsAlwaysEndInTime() {
        let bound = TourScript.limits.values.reduce(0, +) + 3 * TourScript.cheerPause
        for hertz in [30.0, 4.0] {
            for seed in 0..<200 {
                simulate(seed: UInt64(seed), dt: 1 / hertz, bound: bound)
            }
        }
    }

    private func simulate(seed: UInt64, dt: TimeInterval, bound: TimeInterval) {
        var rng = SplitMix64(seed: seed)
        let start = Double(seed)
        var script = TourScript(start: start, bubblesEnabled: Double.random(in: 0..<1, using: &rng) < 0.8)
        var now = start
        var active: TimeInterval = 0
        var wasAway = false
        var away = false
        var card = false
        var finishedCount = 0
        for tick in 0..<Int((bound * 4) / dt) {
            if tick > 0 { now += dt }
            if chance(&rng, perSecond: 0.05, dt: dt) { away.toggle() }
            if chance(&rng, perSecond: 0.05, dt: dt) { card.toggle() }
            if tick > 0, !away, !wasAway { active += dt }
            wasAway = away
            let commands = script.step(now: now, input: randomInput(&rng, dt: dt, away: away, card: card))
            if finishedCount > 0 { XCTAssertEqual(commands, [], "seed \(seed): after finished") }
            finishedCount += commands.filter { $0 == .finished }.count
            if commands.contains(.finished) {
                XCTAssertEqual(commands.last, .finished, "seed \(seed)")
                XCTAssertTrue(script.isFinished)
                XCTAssertNil(script.step)
            }
            if active >= bound {
                XCTAssertTrue(script.isFinished, "seed \(seed) at \(1 / dt) Hz: still running at \(active) s")
                break
            }
        }
        XCTAssertEqual(finishedCount, 1, "seed \(seed) at \(1 / dt) Hz")
    }

    private func randomInput(_ rng: inout SplitMix64, dt: TimeInterval, away: Bool, card: Bool) -> TourScript.Input {
        var events = Set<SpeechEvent>()
        for event in [SpeechEvent.petted, .pickedUp, .landed, .ambient]
        where chance(&rng, perSecond: 0.05, dt: dt) {
            events.insert(event)
        }
        return input(events, guide: !chance(&rng, perSecond: 0.001, dt: dt),
                     bubbles: !chance(&rng, perSecond: 0.001, dt: dt), away: away, card: card,
                     skip: chance(&rng, perSecond: 0.001, dt: dt))
    }

    /// True with the chance of something that happens `perSecond` times a second on average, per tick.
    private func chance(_ rng: inout SplitMix64, perSecond: Double, dt: TimeInterval) -> Bool {
        Double.random(in: 0..<1, using: &rng) < perSecond * dt
    }
}

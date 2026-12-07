import XCTest
@testable import ScreenPetCore

/// Feeds a script as the app's ticker would: one tick per `maxTick` up to the asked time, the asked input's
/// events and skip only on the last tick.
private struct Driver {
    var script: TourScript
    private var now: TimeInterval

    init(start: TimeInterval, bubblesEnabled: Bool) {
        script = TourScript(start: start, bubblesEnabled: bubblesEnabled)
        now = start
    }

    var step: TourStep? { script.step }
    var isFinished: Bool { script.isFinished }

    /// Every command from the ticks up to and including `time`.
    mutating func step(now time: TimeInterval, input: TourScript.Input) -> [TourScript.Command] {
        var quiet = input
        quiet.events = []
        quiet.skipRequested = false
        var commands: [TourScript.Command] = []
        while time - now > TourScript.maxTick {
            now += TourScript.maxTick
            commands += script.step(now: now, input: quiet)
        }
        now = time
        return commands + script.step(now: time, input: input)
    }
}

final class TourScriptTests: XCTestCase {
    private func input(_ events: Set<SpeechEvent> = [], guide: Bool = true, bubbles: Bool = true,
                       away: Bool = false, card: Bool = false, skip: Bool = false) -> TourScript.Input {
        TourScript.Input(events: events, guideIsPresent: guide, bubblesEnabled: bubbles,
                         isUserAway: away, cardIsOpen: card, skipRequested: skip)
    }

    /// A script started at 0 that has just shown `.petMe` (at 3 s).
    private func atPetMe() -> Driver {
        var script = Driver(start: 0, bubblesEnabled: true)
        XCTAssertEqual(script.step(now: 0, input: input()), [.show(.hello)])
        XCTAssertEqual(script.step(now: 3, input: input()), [.show(.petMe)])
        return script
    }

    /// A script that has just shown `.liftMe` (at 6.5 s, after petting at 5 s).
    private func atLiftMe() -> Driver {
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
        var script = Driver(start: 10, bubblesEnabled: true)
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
        XCTAssertEqual(script.step(now: 31, input: input()), [.closeCard, .finished])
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
        var script = Driver(start: 0, bubblesEnabled: true)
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
        XCTAssertEqual(script.step(now: 148.5, input: input()), [.closeCard, .finished],
                       "the app's open flag may lag: the card that was sent open is closed")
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
        XCTAssertEqual(script.step(now: 49, input: input(away: true)), [])
        XCTAssertEqual(script.step(now: 50, input: input()), [.show(.lookUp)])
        XCTAssertEqual(script.step(now: 51.9, input: input()), [], "away time is not counted")
        XCTAssertEqual(script.step(now: 52, input: input()), [.openCard, .show(.makeYourOwn)])
        XCTAssertEqual(script.step(now: 53, input: input(away: true, card: true)), [])
        XCTAssertEqual(script.step(now: 499, input: input(away: true, card: true)), [])
        XCTAssertEqual(script.step(now: 500, input: input(card: true)), [.show(.makeYourOwn)])
        XCTAssertEqual(script.step(now: 501, input: input()), [.closeCard, .finished])
    }

    func testALongGapCountsOneTickOnly() {
        var script = TourScript(start: 0, bubblesEnabled: true)
        XCTAssertEqual(script.step(now: 0, input: input()), [.show(.hello)])
        XCTAssertEqual(script.step(now: 3, input: input()), [], "a 3 s gap counts as one tick")
        XCTAssertEqual(script.step(now: 4, input: input()), [])
        XCTAssertEqual(script.step(now: 5, input: input()), [.show(.petMe)])
        XCTAssertEqual(script.step(now: 5 + 8 * 3600, input: input()), [], "the Mac slept for 8 hours")
        XCTAssertEqual(script.step, .petMe)
        XCTAssertFalse(script.isFinished)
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
        var script = Driver(start: 0, bubblesEnabled: true)
        XCTAssertEqual(script.step(now: 0, input: input(guide: false)), [.finished])
        XCTAssertTrue(script.isFinished)
    }

    func testStartedWithBubblesOffOpensOnlyTheCard() {
        var script = Driver(start: 0, bubblesEnabled: false)
        XCTAssertEqual(script.step(now: 0, input: input(guide: false, bubbles: false)), [.openCard])
        XCTAssertEqual(script.step(now: 1, input: input(guide: false, bubbles: false, card: true)), [])
        XCTAssertEqual(script.step(now: 50, input: input(guide: false, bubbles: false, card: true)), [])
        XCTAssertEqual(script.step(now: 51, input: input(guide: false, bubbles: false)),
                       [.closeCard, .finished])
        XCTAssertEqual(script.step(now: 52, input: input()), [])
    }

    func testCardOnlyTimesOut() {
        var script = Driver(start: 0, bubblesEnabled: false)
        XCTAssertEqual(script.step(now: 0, input: input(bubbles: false)), [.openCard])
        XCTAssertEqual(script.step(now: 119.9, input: input(bubbles: false, card: true)), [])
        XCTAssertEqual(script.step(now: 120, input: input(bubbles: false, card: true)), [.closeCard, .finished])
    }

    func testCardOnlySkip() {
        var script = Driver(start: 0, bubblesEnabled: false)
        XCTAssertEqual(script.step(now: 0, input: input(bubbles: false)), [.openCard])
        XCTAssertEqual(script.step(now: 1, input: input(bubbles: false, card: true, skip: true)),
                       [.closeCard, .finished])
    }

    // MARK: - Simulation

    /// The longest tour: every limit and three cheer pauses.
    private static let bound = TourScript.limits.values.reduce(0, +) + 3 * TourScript.cheerPause

    func testBound() {
        XCTAssertEqual(Self.bound, 189.5)
    }

    func testAnIdleUserFinishesAfterEveryLimitButDrop() {
        for hertz in [30.0, 4.0] {
            let dt = 1 / hertz
            let (commands, end) = run(dt: dt, actLate: false)
            XCTAssertEqual(commands, [.show(.hello), .show(.petMe), .show(.liftMe), .show(.lookUp), .openCard,
                                      .show(.makeYourOwn), .closeCard, .finished], "\(hertz) Hz")
            XCTAssertGreaterThanOrEqual(end, 165 - 1e-6, "\(hertz) Hz")
            XCTAssertLessThan(end, 165 + dt + 1e-6, "\(hertz) Hz")
        }
    }

    func testTheLatestUserFinishesAtTheBound() {
        for hertz in [30.0, 4.0] {
            let dt = 1 / hertz
            let (commands, end) = run(dt: dt, actLate: true)
            XCTAssertEqual(commands, [.show(.hello), .show(.petMe), .cheer(.petMe), .show(.liftMe), .cheer(.liftMe),
                                      .show(.dropMe), .cheer(.dropMe), .show(.lookUp), .openCard,
                                      .show(.makeYourOwn), .closeCard, .finished], "\(hertz) Hz")
            XCTAssertGreaterThanOrEqual(end, Self.bound - 1e-6, "\(hertz) Hz")
            XCTAssertLessThan(end, Self.bound + dt + 1e-6, "\(hertz) Hz")
        }
    }

    /// One user, never away, with a truthful card (it opens on the tick after `openCard`, the user never
    /// closes it): idle, or acting on the very tick each action step would time out. Returns every command and
    /// when the tour finished.
    private func run(dt: TimeInterval, actLate: Bool) -> (commands: [TourScript.Command], end: TimeInterval) {
        let asks: [TourStep: SpeechEvent] = [.petMe: .petted, .liftMe: .pickedUp, .dropMe: .landed]
        var script = TourScript(start: 0, bubblesEnabled: true)
        var all: [TourScript.Command] = []
        var card = false
        var opening = false
        var asked: TourStep?
        for tick in 0..<Int(300 / dt) {
            let now = Double(tick) * dt
            if opening { (card, opening) = (true, false) }
            var events = Set<SpeechEvent>()
            if actLate, let step = asked, let event = asks[step] {
                var probe = script
                _ = probe.step(now: now, input: input(card: card))
                if probe.step != step { (events, asked) = ([event], nil) }
            }
            let commands = script.step(now: now, input: input(events, card: card))
            all += commands
            for case .show(let shown) in commands { asked = shown }
            if commands.contains(.openCard) { opening = true }
            if commands.contains(.closeCard) { card = false }
            if script.isFinished { return (all, now) }
        }
        return (all, .infinity)
    }

    /// Whatever the input, the tour is over once the time not spent away reaches the bound; `finished` comes
    /// exactly once, last, and nothing follows it.
    func testRandomInputsAlwaysEndInTime() {
        for hertz in [30.0, 4.0] {
            for seed in 0..<200 {
                simulate(seed: UInt64(seed), dt: 1 / hertz)
            }
        }
    }

    /// A user with the seed's own rates per second, each possibly 0: tour events, closing the card, leaving
    /// and ending the tour (skip, guide gone, bubbles off). The card opens on the tick after `openCard`.
    private func simulate(seed: UInt64, dt: TimeInterval) {
        var rng = SplitMix64(seed: seed)
        func pick(_ rates: [Double]) -> Double { rates[Int.random(in: 0..<rates.count, using: &rng)] }
        let eventRate = pick([0, 0, 0.02, 0.2, 1])
        let closeRate = pick([0, 0.01, 0.1])
        let awayRate = pick([0, 0, 0.05])
        let endRate = pick([0, 0, 0.002])
        var script = TourScript(start: Double(seed), bubblesEnabled: pick([0, 1, 1, 1]) == 1)
        var (active, away, wasAway, card, opening, finishedCount) = (0.0, false, false, false, false, 0)
        for tick in 0..<Int(Self.bound * 4 / dt) {
            if tick > 0, chance(&rng, perSecond: awayRate, dt: dt) { away.toggle() }
            if opening {
                (card, opening) = (true, false)
            } else if card, chance(&rng, perSecond: closeRate, dt: dt) {
                card = false
            }
            if tick > 0, !away, !wasAway { active += dt }
            wasAway = away
            var events = Set<SpeechEvent>()
            for event in [SpeechEvent.petted, .pickedUp, .landed, .ambient]
            where chance(&rng, perSecond: eventRate, dt: dt) {
                events.insert(event)
            }
            let ending = { (rng: inout SplitMix64) in self.chance(&rng, perSecond: endRate, dt: dt) }
            let tickInput = input(events, guide: !ending(&rng), bubbles: !ending(&rng), away: away, card: card,
                                  skip: ending(&rng))
            let commands = script.step(now: Double(seed) + Double(tick) * dt, input: tickInput)
            if commands.contains(.openCard) { opening = true }
            if commands.contains(.closeCard) { card = false }
            if finishedCount > 0 { XCTAssertEqual(commands, [], "seed \(seed): after finished") }
            finishedCount += commands.filter { $0 == .finished }.count
            if commands.contains(.finished) {
                XCTAssertEqual(commands.last, .finished, "seed \(seed)")
                XCTAssertNil(script.step)
            }
            if active >= Self.bound - 1e-9 {
                XCTAssertTrue(script.isFinished, "seed \(seed) at \(1 / dt) Hz: still running at \(active) s")
                break
            }
        }
        XCTAssertEqual(finishedCount, 1, "seed \(seed) at \(1 / dt) Hz")
    }

    /// True with the chance of something that happens `perSecond` times a second on average, per tick.
    private func chance(_ rng: inout SplitMix64, perSecond: Double, dt: TimeInterval) -> Bool {
        Double.random(in: 0..<1, using: &rng) < perSecond * dt
    }
}

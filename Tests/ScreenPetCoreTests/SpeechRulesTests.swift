import XCTest
@testable import ScreenPetCore

final class SpeechRulesTests: XCTestCase {
    private typealias Rules = SpeechRules<SplitMix64>

    private func obs(_ mode: BehaviorMode = .routine, _ action: PetAction = .idle,
                     dragging: Bool = false) -> SpeechObservation {
        SpeechObservation(mode: mode, action: action, isDragging: dragging)
    }

    // MARK: - Triggers

    func testNoPreviousObservationGivesNoEvents() {
        XCTAssertEqual(SpeechTriggers.events(from: nil, to: obs(.petted, .petted)), [])
    }

    func testTriggerTable() {
        let cases: [(SpeechObservation, SpeechObservation, [SpeechEvent], String)] = [
            (obs(.routine, .idle), obs(.routine, .idle), [], "nothing changed"),
            (obs(.routine, .idle), obs(.routine, .walk), [], "routine action change"),
            (obs(.routine, .idle), obs(.petted, .petted), [.petted], "petting starts"),
            (obs(.petted, .petted), obs(.petted, .petted), [], "petting continues"),
            (obs(.petted, .petted), obs(.routine, .idle), [], "petting ends"),
            (obs(.routine, .walk), obs(.routine, .walk, dragging: true), [.pickedUp], "drag starts"),
            (obs(.routine, .walk, dragging: true), obs(.routine, .walk, dragging: true), [], "drag continues"),
            (obs(.routine, .walk, dragging: true), obs(.falling, .fall), [], "drag ends in a fall"),
            (obs(.falling, .fall), obs(.falling, .fall), [], "still falling"),
            (obs(.falling, .fall), obs(.routine, .idle), [.landed], "fall ends"),
            (obs(.falling, .fall), obs(.falling, .fall, dragging: true), [.pickedUp], "caught mid-fall"),
            (obs(.falling, .fall, dragging: true), obs(.routine, .idle), [], "placed after a catch"),
            (obs(.routine, .idle), obs(.routine, .sleep), [.fellAsleep], "falls asleep"),
            (obs(.routine, .sleep), obs(.routine, .sleep), [], "keeps sleeping"),
            (obs(.routine, .sleep), obs(.routine, .stretch), [.woke], "wakes up"),
            (obs(.routine, .sleep), obs(.routine, .sleep, dragging: true), [.pickedUp], "picked up asleep"),
            (obs(.routine, .sleep, dragging: true), obs(.routine, .idle), [], "placed after a sleeping pickup"),
            (obs(.routine, .sleep), obs(.petted, .petted), [.petted], "petted out of sleep"),
        ]
        for (previous, current, expected, name) in cases {
            XCTAssertEqual(SpeechTriggers.events(from: previous, to: current), expected, name)
        }
    }

    // MARK: - Probabilities

    func testInteractiveEventsArePettedPickedUpAndLanded() {
        XCTAssertEqual(SpeechEvent.allCases.filter { $0.isInteractive }, [.petted, .pickedUp, .landed])
    }

    func testCertainEventsAlwaysSpeakOutsideTheGap() {
        for seed in UInt64(0)..<200 {
            for event in [SpeechEvent.petted, .pickedUp, .landed, .ambient] {
                var rules = Rules(now: 0, rng: SplitMix64(seed: seed))
                XCTAssertNotNil(rules.line(for: event, now: 50, language: "en"), "\(event) seed \(seed)")
            }
        }
    }

    func testUncertainEventsSpeakAtTheirRate() {
        let rates: [(SpeechEvent, Double)] = [(.fellAsleep, 0.6), (.woke, 0.7)]
        for (event, rate) in rates {
            var spoken = 0
            for seed in UInt64(0)..<2000 {
                var rules = Rules(now: 0, rng: SplitMix64(seed: seed))
                if rules.line(for: event, now: 50, language: "en") != nil { spoken += 1 }
            }
            XCTAssertEqual(Double(spoken) / 2000, rate, accuracy: 0.1, "\(event)")
        }
    }

    func testRefusedRollStartsNoGapAndKeepsAmbientDue() throws {
        let seed = try XCTUnwrap((UInt64(0)..<500).first { seed in
            var rules = Rules(now: 0, rng: SplitMix64(seed: seed))
            return rules.line(for: .woke, now: 300, language: "en") == nil
        })
        var rules = Rules(now: 0, rng: SplitMix64(seed: seed))
        XCTAssertNil(rules.line(for: .woke, now: 300, language: "en"))
        XCTAssertTrue(rules.ambientDue(now: 300, observation: obs()))
        XCTAssertNotNil(rules.line(for: .landed, now: 301, language: "en"))
    }

    // MARK: - Gap and repeats

    func testGapBetweenLines() {
        var rules = Rules(now: 0, rng: SplitMix64(seed: 1))
        XCTAssertNotNil(rules.line(for: .ambient, now: 100, language: "en"))
        XCTAssertNil(rules.line(for: .ambient, now: 119.9, language: "en"))
        XCTAssertNil(rules.line(for: .fellAsleep, now: 110, language: "en"))
        XCTAssertNotNil(rules.line(for: .ambient, now: 120, language: "en"))
    }

    // MARK: - Interactive events

    func testLiftThenLandTwoSecondsApartBothSpeak() {
        for seed in UInt64(0)..<200 {
            var rules = Rules(now: 0, rng: SplitMix64(seed: seed))
            XCTAssertNotNil(rules.line(for: .pickedUp, now: 100, language: "en"), "lift, seed \(seed)")
            XCTAssertNotNil(rules.line(for: .landed, now: 102, language: "en"), "land, seed \(seed)")
        }
    }

    func testThreePettingsThreeSecondsApartAllSpeakWithoutRepeating() {
        for language in ["en", "tr"] {
            for seed in UInt64(0)..<200 {
                var rules = Rules(now: 0, rng: SplitMix64(seed: seed))
                var previous: String?
                for now in [100.0, 103, 106] {
                    let line = rules.line(for: .petted, now: now, language: language)
                    XCTAssertNotNil(line, "\(language) seed \(seed) at \(now)")
                    XCTAssertNotEqual(line, previous, "\(language) seed \(seed) at \(now)")
                    previous = line
                }
            }
        }
    }

    func testInteractiveLineStartsTheGapAndRearmsAmbient() {
        var wokeAfterGap = 0
        for seed in UInt64(0)..<200 {
            var rules = Rules(now: 0, rng: SplitMix64(seed: seed))
            XCTAssertNotNil(rules.line(for: .petted, now: 500, language: "en"))
            XCTAssertNil(rules.line(for: .woke, now: 519.9, language: "en"), "seed \(seed)")
            XCTAssertFalse(rules.ambientDue(now: 589.9, observation: obs()), "seed \(seed)")
            XCTAssertTrue(rules.ambientDue(now: 740, observation: obs()), "seed \(seed)")
            if rules.line(for: .woke, now: 520, language: "en") != nil { wokeAfterGap += 1 }
        }
        XCTAssertGreaterThan(wokeAfterGap, 0, "woke speaks again once the gap is over")
    }

    func testNoLineTwiceInARow() {
        for language in ["en", "tr"] {
            var rules = Rules(now: 0, rng: SplitMix64(seed: 7))
            var previous: String?
            for step in 0..<500 {
                let event: SpeechEvent = step % 3 == 0 ? .ambient : .landed
                let line = rules.line(for: event, now: Double(step) * 20, language: language)
                XCTAssertNotNil(line)
                XCTAssertNotEqual(line, previous, "step \(step)")
                previous = line
            }
        }
    }

    func testLinesComeFromTheEventsPoolInTheLanguage() throws {
        var rules = Rules(now: 0, rng: SplitMix64(seed: 3))
        let turkish = try XCTUnwrap(rules.line(for: .petted, now: 0, language: "tr-TR"))
        XCTAssertTrue(SpeechLines.lines(for: .petted, language: "tr-TR").contains(turkish))
        let english = rules.line(for: .landed, now: 30, language: "en-US")
        XCTAssertTrue(SpeechLines.lines(for: .landed, language: "en-US").contains(english ?? "missing"))
    }

    // MARK: - Welcome and greetings

    private let quiet: [SpeechEvent] = [.welcomedBack, .greeting, .greetingReply]

    func testIgnoresGapForInteractiveEventsWelcomeAndGreetings() {
        XCTAssertEqual(SpeechEvent.allCases.filter { $0.ignoresGap },
                       [.petted, .pickedUp, .landed, .welcomedBack, .greeting, .greetingReply])
        XCTAssertTrue(quiet.allSatisfy { !$0.isInteractive }, "they never take the floor")
    }

    func testTriggersNeverProduceWelcomeOrGreetings() {
        let modes: [BehaviorMode] = [.routine, .falling, .petted]
        var all: [SpeechObservation] = []
        for mode in modes {
            for action in PetAction.allCases {
                for dragging in [false, true] { all.append(obs(mode, action, dragging: dragging)) }
            }
        }
        for previous in all {
            for current in all {
                let events = SpeechTriggers.events(from: previous, to: current)
                XCTAssertTrue(events.allSatisfy { !quiet.contains($0) }, "\(previous) -> \(current)")
            }
        }
    }

    func testWelcomeAndGreetingsAlwaysSpeakInsideTheGap() {
        for seed in UInt64(0)..<200 {
            for event in quiet {
                var rules = Rules(now: 0, rng: SplitMix64(seed: seed))
                XCTAssertNotNil(rules.line(for: .ambient, now: 100, language: "en"))
                XCTAssertNotNil(rules.line(for: event, now: 101, language: "en", hour: 9,
                                           isFirstReturnToday: true, pool: nil), "\(event) seed \(seed)")
                XCTAssertNotNil(rules.line(for: event, now: 102, language: "tr", hour: 23,
                                           isFirstReturnToday: false, pool: nil), "\(event) seed \(seed) again")
            }
        }
    }

    func testWelcomeAndGreetingsStartTheGapForOthers() {
        for event in quiet {
            var rules = Rules(now: 0, rng: SplitMix64(seed: 4))
            XCTAssertNotNil(rules.line(for: event, now: 100, language: "en", hour: 15,
                                       isFirstReturnToday: false, pool: nil))
            XCTAssertNil(rules.line(for: .ambient, now: 119.9, language: "en", hour: 15,
                                    isFirstReturnToday: false, pool: nil), "\(event)")
            XCTAssertFalse(rules.ambientDue(now: 189.9, observation: obs()), "\(event) rearms ambient")
            XCTAssertNotNil(rules.line(for: .ambient, now: 120, language: "en", hour: 15,
                                       isFirstReturnToday: false, pool: nil), "\(event)")
        }
    }

    func testWelcomeAndGreetingsNeverRepeatALineInARow() {
        for language in ["en", "tr"] {
            for event in quiet {
                var rules = Rules(now: 0, rng: SplitMix64(seed: 11))
                var previous: String?
                for step in 0..<300 {
                    let line = rules.line(for: event, now: Double(step), language: language, hour: step % 24,
                                          isFirstReturnToday: step % 2 == 0, pool: nil)
                    XCTAssertNotNil(line)
                    XCTAssertNotEqual(line, previous, "\(event) \(language) step \(step)")
                    previous = line
                }
            }
        }
    }

    func testGivenPoolIsUsedAndNotRepeated() {
        let pool = SpeechLines.greetingLines(reply: false, otherName: "Tarçın", language: "tr",
                                             canDraw: { _ in true })
        var rules = Rules(now: 0, rng: SplitMix64(seed: 8))
        var previous: String?
        for step in 0..<100 {
            let line = rules.line(for: .greeting, now: Double(step), language: "tr", hour: 12,
                                  isFirstReturnToday: false, pool: pool)
            XCTAssertTrue(pool.contains(line ?? "missing"), "step \(step)")
            XCTAssertNotEqual(line, previous, "step \(step)")
            previous = line
        }
    }

    func testOneLinePoolSpeaksOnceThenWaitsForAnotherLine() {
        var rules = Rules(now: 0, rng: SplitMix64(seed: 8))
        XCTAssertEqual(rules.line(for: .greeting, now: 0, language: "en", hour: 12,
                                  isFirstReturnToday: false, pool: ["Hi, Bo!"]), "Hi, Bo!")
        XCTAssertNil(rules.line(for: .greeting, now: 1, language: "en", hour: 12,
                                isFirstReturnToday: false, pool: ["Hi, Bo!"]))
        XCTAssertNil(rules.line(for: .greeting, now: 2, language: "en", hour: 12,
                                isFirstReturnToday: false, pool: []))
    }

    func testHourPicksThePool() {
        for seed in UInt64(0)..<100 {
            var rules = Rules(now: 0, rng: SplitMix64(seed: seed))
            let night = rules.line(for: .ambient, now: 100, language: "en", hour: 2,
                                   isFirstReturnToday: false, pool: nil)
            XCTAssertTrue(SpeechLines.lines(for: .ambient, language: "en", hour: 2, isFirstReturnToday: false)
                .contains(night ?? "missing"), "seed \(seed)")
            let welcome = rules.line(for: .welcomedBack, now: 101, language: "en", hour: 8,
                                     isFirstReturnToday: true, pool: nil)
            XCTAssertTrue(SpeechLines.morningWelcome(language: "en").contains(welcome ?? "missing"), "seed \(seed)")
        }
    }

    func testOldEntryUsesTheGeneralPools() {
        for seed in UInt64(0)..<200 {
            var rules = Rules(now: 0, rng: SplitMix64(seed: seed))
            for (index, event) in SpeechEvent.allCases.enumerated() {
                guard let line = rules.line(for: event, now: 100 + 30 * Double(index), language: "en") else { continue }
                XCTAssertTrue(SpeechLines.lines(for: event, language: "en").contains(line), "\(event) seed \(seed)")
            }
            XCTAssertNotNil(rules.line(for: .greeting, now: 1000.5, language: "en"), "gap ignored, seed \(seed)")
        }
    }

    // MARK: - Ambient

    func testFirstAmbientIsDueBetween90And240Seconds() {
        for seed in UInt64(0)..<300 {
            let rules = Rules(now: 1000, rng: SplitMix64(seed: seed))
            XCTAssertFalse(rules.ambientDue(now: 1089.9, observation: obs()), "seed \(seed)")
            XCTAssertTrue(rules.ambientDue(now: 1240, observation: obs()), "seed \(seed)")
        }
    }

    func testAmbientDueOnlyWhenIdleOrSittingInRoutine() {
        let rules = Rules(now: 0, rng: SplitMix64(seed: 5))
        XCTAssertTrue(rules.ambientDue(now: 300, observation: obs(.routine, .idle)))
        XCTAssertTrue(rules.ambientDue(now: 300, observation: obs(.routine, .sit)))
        for action in [PetAction.walk, .run, .stretch, .sleep] {
            XCTAssertFalse(rules.ambientDue(now: 300, observation: obs(.routine, action)), "\(action)")
        }
        XCTAssertFalse(rules.ambientDue(now: 300, observation: obs(.routine, .idle, dragging: true)))
        XCTAssertFalse(rules.ambientDue(now: 300, observation: obs(.petted, .idle)))
        XCTAssertFalse(rules.ambientDue(now: 300, observation: obs(.falling, .idle)))
    }

    func testSpokenLineRearmsTheAmbientTimer() {
        for seed in UInt64(0)..<100 {
            var rules = Rules(now: 0, rng: SplitMix64(seed: seed))
            XCTAssertNotNil(rules.line(for: .landed, now: 500, language: "en"))
            XCTAssertFalse(rules.ambientDue(now: 589.9, observation: obs()), "seed \(seed)")
            XCTAssertTrue(rules.ambientDue(now: 740, observation: obs()), "seed \(seed)")
        }
    }

    func testAmbientLineStillRespectsTheGap() {
        var rules = Rules(now: 0, rng: SplitMix64(seed: 2))
        XCTAssertNotNil(rules.line(for: .landed, now: 10, language: "en"))
        XCTAssertNil(rules.line(for: .ambient, now: 20, language: "en"))
        XCTAssertNotNil(rules.line(for: .ambient, now: 30, language: "en"))
    }

    // MARK: - One hour of chatter

    func testOneHourOfAnIdlePetStaysQuietEnough() {
        var rules = Rules(now: 0, rng: SplitMix64(seed: 42))
        var driver = SplitMix64(seed: 99)
        let idle = obs(.routine, .idle)
        var spoken: [(time: Double, line: String, event: SpeechEvent)] = []
        let dt = 0.1
        for tick in 0..<36_000 {
            let now = Double(tick) * dt
            var event: SpeechEvent?
            if Double.random(in: 0..<1, using: &driver) < 1.0 / 1800 {
                event = [.petted, .pickedUp, .landed, .fellAsleep, .woke].randomElement(using: &driver)
            } else if rules.ambientDue(now: now, observation: idle) {
                event = .ambient
            }
            if let event, let line = rules.line(for: event, now: now, language: "tr") {
                spoken.append((now, line, event))
            }
        }
        XCTAssertGreaterThan(spoken.filter { $0.event == .ambient }.count, 5)
        XCTAssertGreaterThan(spoken.filter { $0.event != .ambient }.count, 5)
        var previousTime = 0.0
        var previousLine: String?
        for (index, bubble) in spoken.enumerated() {
            // Interactive events ignore the gap; every other line waits 20 s after the last one.
            if index > 0, !bubble.event.isInteractive {
                XCTAssertGreaterThanOrEqual(bubble.time - previousTime, 20, "bubble \(index)")
            }
            if bubble.event == .ambient {
                XCTAssertGreaterThanOrEqual(bubble.time - previousTime, 90, "ambient \(index)")
            }
            XCTAssertNotEqual(bubble.line, previousLine, "bubble \(index)")
            previousTime = bubble.time
            previousLine = bubble.line
        }
    }

    // MARK: - Arbiter

    func testArbiterGrantsOneClaimAtATime() {
        var arbiter = SpeechArbiter()
        XCTAssertTrue(arbiter.claim("a", now: 0, until: 5))
        XCTAssertFalse(arbiter.claim("b", now: 0, until: 5), "same tick, second pet")
        XCTAssertFalse(arbiter.claim("b", now: 4.9, until: 9))
        arbiter.release("a")
        XCTAssertTrue(arbiter.claim("b", now: 4.9, until: 9))
        XCTAssertFalse(arbiter.claim("a", now: 5, until: 10))
    }

    func testHolderCanExtendItsClaim() {
        var arbiter = SpeechArbiter()
        XCTAssertTrue(arbiter.claim("a", now: 0, until: 5))
        XCTAssertTrue(arbiter.claim("a", now: 1, until: 8))
        XCTAssertFalse(arbiter.claim("b", now: 6, until: 10))
        XCTAssertTrue(arbiter.claim("b", now: 8, until: 12))
    }

    func testExpiredClaimIsFree() {
        var arbiter = SpeechArbiter()
        XCTAssertTrue(arbiter.claim("a", now: 0, until: 5))
        XCTAssertTrue(arbiter.claim("b", now: 5.1, until: 9))
    }

    func testTakeOverTheFloorFromAnotherPet() {
        var arbiter = SpeechArbiter()
        XCTAssertTrue(arbiter.claim("a", now: 0, until: 5))
        XCTAssertTrue(arbiter.holds("a", now: 1))
        arbiter.take("b", until: 6)
        XCTAssertFalse(arbiter.holds("a", now: 1), "the old holder lost the floor")
        XCTAssertTrue(arbiter.holds("b", now: 1))
        XCTAssertFalse(arbiter.claim("a", now: 2, until: 7), "the old holder cannot claim it back")
        arbiter.release("a")
        XCTAssertTrue(arbiter.holds("b", now: 2), "the old holder's release frees nothing")
        XCTAssertFalse(arbiter.holds("b", now: 6), "an expired claim is held by nobody")
    }

    func testNonInteractiveClaimRefusedWhileAnotherHolds() {
        var arbiter = SpeechArbiter()
        arbiter.take("a", until: 5)
        XCTAssertFalse(arbiter.claim("b", now: 1, until: 6))
        XCTAssertTrue(arbiter.holds("a", now: 1))
        XCTAssertFalse(arbiter.holds("b", now: 1))
    }

    func testReleaseByAnotherPetKeepsTheClaim() {
        var arbiter = SpeechArbiter()
        XCTAssertTrue(arbiter.claim("a", now: 0, until: 5))
        arbiter.release("b")
        XCTAssertFalse(arbiter.claim("b", now: 1, until: 5))
    }
}

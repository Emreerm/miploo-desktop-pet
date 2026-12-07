import XCTest
@testable import ScreenPetCore

/// One greeting as commands: begin both, wait to face, greet, reply, end; interruptions and the 8 s limit.
final class EncounterSessionTests: XCTestCase {
    private typealias Side = EncounterSession.Side

    private func side(_ phase: EncounterPhase? = .facing, present: Bool = true, speaking: Bool = false,
                      floor: Bool = true) -> Side {
        Side(isPresent: present, phase: phase, isSpeaking: speaking, floorIsFree: floor)
    }

    private let gone = Side(isPresent: false, phase: nil, isSpeaking: false, floorIsFree: true)

    /// A session started at `start` whose first step has run.
    private func begun(start: TimeInterval = 0) -> EncounterSession {
        var session = EncounterSession(left: "a", right: "b", start: start)
        XCTAssertEqual(session.step(now: start, left: gone, right: gone, bubblesEnabled: true), [
            .begin(pet: "a", facing: .right), .begin(pet: "b", facing: .left),
        ])
        return session
    }

    private let ended: [EncounterSession.Command] = [
        .end(pet: "a", leave: .left), .end(pet: "b", leave: .right), .finished(recorded: true),
    ]

    func testValues() {
        XCTAssertEqual(EncounterSession.maxHold, 8)
        XCTAssertEqual(EncounterSession.engineHold, 8.5, "the engines hold longer, so the session always ends first")
        XCTAssertEqual(EncounterSession.settleLimit, 1)
        XCTAssertEqual(EncounterSession.floorWait, 2)
    }

    func testHappyPathInOrder() {
        var s = begun()
        XCTAssertEqual(s.left, "a")
        XCTAssertEqual(s.right, "b")
        XCTAssertEqual(s.step(now: 0.1, left: side(.braking), right: side(.braking), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 0.4, left: side(.facing), right: side(.braking), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 0.5, left: side(), right: side(), bubblesEnabled: true),
                       [.say(pet: "a", event: .greeting, otherPet: "b")])
        XCTAssertEqual(s.step(now: 0.6, left: side(speaking: true), right: side(floor: false), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 2.4, left: side(speaking: true), right: side(floor: false), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 2.5, left: side(), right: side(), bubblesEnabled: true),
                       [.say(pet: "b", event: .greetingReply, otherPet: "a")])
        XCTAssertEqual(s.step(now: 2.6, left: side(floor: false), right: side(speaking: true), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 3.5, left: side(), right: side(), bubblesEnabled: true), ended)
        XCTAssertEqual(s.step(now: 3.6, left: side(), right: side(), bubblesEnabled: true), [.finished(recorded: true)])
    }

    func testSettleLimitStartsTheGreetingWhileStillBraking() {
        var s = begun(start: 10)
        XCTAssertEqual(s.step(now: 10.99, left: side(.braking), right: side(.facing), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 11, left: side(.braking), right: side(.facing), bubblesEnabled: true),
                       [.say(pet: "a", event: .greeting, otherPet: "b")])
    }

    func testBubblesOffStandsAboutOnePointTwoSecondsThenLeaves() {
        var s = begun()
        XCTAssertEqual(s.step(now: 0.3, left: side(), right: side(), bubblesEnabled: false), [])
        XCTAssertEqual(s.step(now: 1.49, left: side(), right: side(), bubblesEnabled: false), [])
        XCTAssertEqual(s.step(now: 1.5, left: side(), right: side(), bubblesEnabled: false), ended)
    }

    func testFloorNeverFreeSkipsBothBubblesAndEndsInTime() {
        var s = begun()
        var now = 0.0
        var commands: [EncounterSession.Command] = []
        for tick in 1...200 where commands.isEmpty {
            now = Double(tick) * 0.05
            commands = s.step(now: now, left: side(floor: false), right: side(floor: false), bubblesEnabled: true)
        }
        XCTAssertEqual(commands, ended, "recorded: the greeting was skipped")
        // Settled on the first tick (0.05), then each bubble waited its 2 s.
        XCTAssertEqual(now, 0.05 + 2 * EncounterSession.floorWait, accuracy: 0.05 + 1e-9)
        XCTAssertLessThanOrEqual(now, EncounterSession.maxHold)
    }

    func testGreetingSkippedAfterTwoSecondsThenReplySpeaks() {
        var s = begun()
        XCTAssertEqual(s.step(now: 0.2, left: side(floor: false), right: side(floor: false), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 2.19, left: side(floor: false), right: side(floor: false), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 2.2, left: side(floor: false), right: side(), bubblesEnabled: true),
                       [.say(pet: "b", event: .greeting, otherPet: "a")], "nothing to reply to: the right pet greets")
    }

    func testSayThatNeverShowsMovesOn() {
        var s = begun()
        XCTAssertEqual(s.step(now: 0.2, left: side(), right: side(), bubblesEnabled: true),
                       [.say(pet: "a", event: .greeting, otherPet: "b")])
        XCTAssertEqual(s.step(now: 0.25, left: side(), right: side(), bubblesEnabled: true),
                       [.say(pet: "b", event: .greetingReply, otherPet: "a")])
        XCTAssertEqual(s.step(now: 0.3, left: side(), right: side(), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 1.4, left: side(), right: side(), bubblesEnabled: true), ended,
                       "still stood facing for 1.2 s")
    }

    func testBubblesTurnedOffDuringTheGreetingSkipTheReply() {
        var s = begun()
        _ = s.step(now: 0.2, left: side(), right: side(), bubblesEnabled: true)
        XCTAssertEqual(s.step(now: 0.5, left: side(speaking: true), right: side(floor: false), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 0.6, left: side(), right: side(), bubblesEnabled: false), [])
        XCTAssertEqual(s.step(now: 1.4, left: side(), right: side(), bubblesEnabled: false), ended)
    }

    // MARK: - Interruptions

    func testInterruptedBeforeAnythingIsNotRecorded() {
        var s = begun()
        XCTAssertEqual(s.step(now: 0.1, left: gone, right: side(.braking), bubblesEnabled: true),
                       [.end(pet: "b", leave: .right), .finished(recorded: false)])
        XCTAssertEqual(s.step(now: 0.2, left: gone, right: side(), bubblesEnabled: true), [.finished(recorded: false)])
    }

    func testInterruptedWhileWaitingForTheFloorIsNotRecorded() {
        var s = begun()
        XCTAssertEqual(s.step(now: 0.5, left: side(floor: false), right: side(floor: false), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 1, left: side(floor: false), right: gone, bubblesEnabled: true),
                       [.end(pet: "a", leave: .left), .finished(recorded: false)])
    }

    func testSpeakerGoneOnTheTickItCouldSpeakGetsNoSay() {
        var s = begun()
        XCTAssertEqual(s.step(now: 0.5, left: gone, right: side(), bubblesEnabled: true),
                       [.end(pet: "b", leave: .right), .finished(recorded: false)])
    }

    func testInterruptedDuringTheGreetingIsRecorded() {
        var s = begun()
        _ = s.step(now: 0.2, left: side(), right: side(), bubblesEnabled: true)
        XCTAssertEqual(s.step(now: 0.5, left: gone, right: side(floor: false), bubblesEnabled: true),
                       [.end(pet: "b", leave: .right), .finished(recorded: true)])
    }

    func testInterruptedDuringTheReplyIsRecorded() {
        var s = begun()
        _ = s.step(now: 0.2, left: side(), right: side(), bubblesEnabled: true)
        _ = s.step(now: 2.2, left: side(), right: side(), bubblesEnabled: true)
        XCTAssertEqual(s.step(now: 2.5, left: side(floor: false), right: gone, bubblesEnabled: true),
                       [.end(pet: "a", leave: .left), .finished(recorded: true)])
    }

    func testInterruptedAfterASkippedGreetingIsRecorded() {
        var s = begun()
        _ = s.step(now: 0.1, left: side(floor: false), right: side(floor: false), bubblesEnabled: true)
        _ = s.step(now: 2.1, left: side(floor: false), right: side(floor: false), bubblesEnabled: true)
        XCTAssertEqual(s.step(now: 2.2, left: gone, right: side(floor: false), bubblesEnabled: true),
                       [.end(pet: "b", leave: .right), .finished(recorded: true)])
    }

    func testHiddenSideStillHoldingGetsItsEnd() {
        var s = begun()
        let hidden = Side(isPresent: false, phase: .facing, isSpeaking: false, floorIsFree: true)
        XCTAssertEqual(s.step(now: 0.5, left: hidden, right: side(), bubblesEnabled: true), [
            .end(pet: "a", leave: .left), .end(pet: "b", leave: .right), .finished(recorded: false),
        ], "a hidden pet's engine still holds; it gets its end too")
        var t = begun()
        _ = t.step(now: 0.2, left: side(), right: side(), bubblesEnabled: true)
        let braking = Side(isPresent: false, phase: .braking, isSpeaking: false, floorIsFree: true)
        XCTAssertEqual(t.step(now: 0.5, left: side(), right: braking, bubblesEnabled: true), [
            .end(pet: "a", leave: .left), .end(pet: "b", leave: .right), .finished(recorded: true),
        ])
    }

    func testBothGoneEndsNobody() {
        var s = begun()
        _ = s.step(now: 0.2, left: side(), right: side(), bubblesEnabled: true)
        XCTAssertEqual(s.step(now: 0.3, left: gone, right: gone, bubblesEnabled: true), [.finished(recorded: true)])
    }

    // MARK: - The 8 s limit

    func testEndsAtMaxHoldWhateverItIsDoing() {
        var s = begun(start: 5)
        _ = s.step(now: 5.2, left: side(), right: side(), bubblesEnabled: true)
        XCTAssertEqual(s.step(now: 12.99, left: side(speaking: true), right: side(floor: false), bubblesEnabled: true), [])
        XCTAssertEqual(s.step(now: 13, left: side(speaking: true), right: side(floor: false), bubblesEnabled: true), ended)
    }

    func testEndsAtMaxHoldWhileStillBrakingUnrecorded() {
        var s = begun()
        XCTAssertEqual(s.step(now: 0.5, left: side(.braking), right: side(.braking), bubblesEnabled: true), [])
        var limited = EncounterSession(left: "a", right: "b", start: 0)
        _ = limited.step(now: 0, left: gone, right: gone, bubblesEnabled: true)
        XCTAssertEqual(limited.step(now: 8, left: side(.braking), right: side(.braking), bubblesEnabled: true), [
            .end(pet: "a", leave: .left), .end(pet: "b", leave: .right), .finished(recorded: false),
        ], "nothing was said or skipped yet")
    }

    func testFourHertzTicksStillEndByMaxHold() {
        for (bubbles, floor, speaking) in [(true, false, false), (true, true, true), (false, true, false)] {
            var s = begun()
            var now = 0.0
            var finishedAt: Double?
            for tick in 1...60 {
                now = Double(tick) * 0.25
                let commands = s.step(now: now, left: side(speaking: speaking, floor: floor),
                                      right: side(speaking: speaking, floor: floor), bubblesEnabled: bubbles)
                if commands.contains(.finished(recorded: true)) || commands.contains(.finished(recorded: false)) {
                    finishedAt = now
                    break
                }
            }
            let at = try? XCTUnwrap(finishedAt)
            XCTAssertLessThanOrEqual(at ?? .infinity, EncounterSession.maxHold, "bubbles \(bubbles) floor \(floor)")
        }
    }

    /// Settling 1 s and two 3 s bubbles fit inside the limit.
    func testTwoRealBubblesFitTheHold() {
        var s = begun()
        var said: [EncounterSession.Command] = []
        var ends: [Int: Double] = [:]
        var commands: [EncounterSession.Command] = []
        for tick in 1...300 where !commands.contains(.finished(recorded: true)) {
            let now = Double(tick) / 30
            let speaking = { (index: Int) in ends[index].map { now < $0 } ?? false }
            commands = s.step(now: now, left: side(.braking, speaking: speaking(0)),
                              right: side(.braking, speaking: speaking(1)), bubblesEnabled: true)
            if case let .say(pet, _, _)? = commands.first {
                said.append(commands[0])
                ends[pet == "a" ? 0 : 1] = now + 3
            }
            XCTAssertLessThan(now, EncounterSession.maxHold, "ended by the reply, not by the limit")
        }
        XCTAssertEqual(said, [.say(pet: "a", event: .greeting, otherPet: "b"),
                              .say(pet: "b", event: .greetingReply, otherPet: "a")])
        XCTAssertEqual(commands, ended)
    }

    func testFinishedSessionOnlyRepeatsFinished() {
        var s = begun()
        _ = s.step(now: 0.1, left: gone, right: gone, bubblesEnabled: true)
        for now in [0.2, 1, 5, 100] {
            XCTAssertEqual(s.step(now: now, left: side(), right: side(), bubblesEnabled: true),
                           [.finished(recorded: false)])
        }
    }

    func testFirstStepAfterTheLimitBeginsNothing() {
        var s = EncounterSession(left: "a", right: "b", start: 0)
        XCTAssertEqual(s.step(now: 8, left: gone, right: gone, bubblesEnabled: true), [.finished(recorded: false)])
    }
}

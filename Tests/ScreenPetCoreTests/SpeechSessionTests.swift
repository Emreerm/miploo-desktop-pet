import XCTest
@testable import ScreenPetCore

final class SpeechSessionTests: XCTestCase {
    private let start: TimeInterval = 100

    func testPopsInFirst() {
        let session = SpeechSession(text: "Hop!", event: .pickedUp, start: start)
        XCTAssertEqual(session.phase(at: start), .popIn)
        XCTAssertEqual(session.phase(at: start + 0.079), .popIn)
        XCTAssertNotEqual(session.phase(at: start + 0.08), .popIn)
    }

    func testTypingCountsCharactersAt30PerSecond() {
        let text = "Çok güzel!"
        XCTAssertEqual(text.count, 10)
        XCTAssertGreaterThan(text.utf8.count, 10)
        let session = SpeechSession(text: text, event: .petted, start: start)
        let typingStart = start + SpeechSession.popInDuration
        XCTAssertEqual(session.phase(at: typingStart), .typing(visible: 1))
        XCTAssertEqual(session.phase(at: typingStart + 0.5 / 30), .typing(visible: 1))
        XCTAssertEqual(session.phase(at: typingStart + 1.5 / 30), .typing(visible: 2))
        XCTAssertEqual(session.phase(at: typingStart + 4.5 / 30), .typing(visible: 5))
        XCTAssertEqual(session.phase(at: typingStart + 9.5 / 30), .typing(visible: 10))
        XCTAssertEqual(session.phase(at: typingStart + 10.5 / 30), .holding)
    }

    func testHoldsForReadingTimeThenCloses() {
        let text = "Çok güzel!"
        let session = SpeechSession(text: text, event: .petted, start: start)
        let holdStart = start + SpeechSession.popInDuration + 10.0 / 30
        let hold = 1.8 + 0.05 * 10
        XCTAssertEqual(session.end, holdStart + hold, accuracy: 1e-9)
        XCTAssertEqual(session.phase(at: holdStart + 0.01), .holding)
        XCTAssertEqual(session.phase(at: session.end - 0.01), .holding)
        XCTAssertEqual(session.phase(at: session.end), .closed)
        XCTAssertEqual(session.phase(at: session.end + 10), .closed)
    }

    func testLongestLineLivesAtMostFiveSeconds() {
        let text = String(repeating: "ş", count: SpeechLines.maxLength)
        let session = SpeechSession(text: text, event: .ambient, start: start)
        XCTAssertLessThanOrEqual(session.end - start, SpeechSession.maximumLife)
        XCTAssertGreaterThan(session.end - start, 1.8)
    }

    func testOverlongTextIsCappedAtMaximumLife() {
        let session = SpeechSession(text: String(repeating: "a", count: 200), event: .ambient, start: start)
        XCTAssertEqual(session.end - start, SpeechSession.maximumLife, accuracy: 1e-9)
    }

    func testEveryShippedLineLivesAtMostFiveSeconds() {
        for language in ["en", "tr"] {
            for event in SpeechEvent.allCases {
                for line in SpeechLines.lines(for: event, language: language) {
                    let session = SpeechSession(text: line, event: event, start: 0)
                    XCTAssertLessThanOrEqual(session.end, SpeechSession.maximumLife, line)
                }
            }
        }
    }

    func testSurvivesTable() {
        let cases: [(SpeechEvent, Bool, Bool, Bool, Bool, String)] = [
            (.ambient, true, true, false, true, "normal"),
            (.ambient, false, true, false, false, "bubbles switched off"),
            (.ambient, true, false, false, false, "pet hidden or unloaded"),
            (.ambient, true, true, true, false, "drag began"),
            (.landed, true, true, true, false, "drag began after landing"),
            (.pickedUp, true, true, true, true, "pickedUp bubble rides the drag"),
            (.pickedUp, false, true, true, false, "pickedUp, bubbles off"),
            (.pickedUp, true, false, true, false, "pickedUp, pet hidden"),
            (.petted, true, true, false, true, "petting"),
        ]
        for (event, enabled, shown, dragging, expected, name) in cases {
            let session = SpeechSession(text: "Hi", event: event, start: 0)
            XCTAssertEqual(session.survives(isEnabled: enabled, isPetShown: shown, isDragging: dragging),
                           expected, name)
        }
    }
}

import XCTest
@testable import ScreenPetCore

final class PromptsTests: XCTestCase {
    func testFullPromptStatesFrameCount() {
        for action in PetAction.allCases {
            XCTAssertTrue(
                Prompts.full(for: action).contains("exactly \(action.expectedFrameCount) frames"),
                "\(action) prompt must state its frame count"
            )
        }
    }

    func testFullPromptHasBackgroundRules() {
        for action in PetAction.allCases {
            let prompt = Prompts.full(for: action)
            XCTAssertTrue(prompt.contains("#FF00FF"), "\(action)")
            XCTAssertTrue(prompt.contains("No ground, no shadow"), "\(action)")
        }
    }

    func testFullPromptHasFidelityRules() {
        for action in PetAction.allCases {
            XCTAssertTrue(Prompts.full(for: action).contains("Do NOT make it chibi"), "\(action)")
        }
    }

    func testEachActionHasItsOwnSection() {
        let prompts = PetAction.allCases.map { Prompts.full(for: $0) }
        XCTAssertEqual(Set(prompts).count, PetAction.allCases.count)
    }

    func testFollowUpIsShortAndKeepsCharacter() {
        for action in PetAction.allCases {
            let prompt = Prompts.followUp(for: action)
            XCTAssertTrue(prompt.contains("Same character"), "\(action)")
            XCTAssertTrue(prompt.contains("exactly \(action.expectedFrameCount) frames"), "\(action)")
            XCTAssertLessThan(prompt.count, 900, "\(action)")
        }
    }

    func testStretchIsNotALoop() {
        XCTAssertTrue(Prompts.full(for: .stretch).contains("played once"))
        XCTAssertTrue(Prompts.full(for: .walk).contains("seamless loop"))
    }

    func testGridPromptDescribesEightRows() {
        XCTAssertTrue(Prompts.grid.contains("exactly 8 rows and 6 columns"))
        XCTAssertTrue(Prompts.grid.contains("7. FALL"))
        XCTAssertTrue(Prompts.grid.contains("8. PETTED"))
        XCTAssertTrue(Prompts.grid.contains("#FF00FF"))
    }

    func testGridPromptMatchesPrototypeFile() throws {
        let file = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .appendingPathComponent("docs/prototype/prompt-grid-v2.txt")
        var text = try String(contentsOf: file, encoding: .utf8)
        if text.hasSuffix("\n") { text.removeLast() }
        XCTAssertEqual(Prompts.grid, text)
    }

    func testFallPromptIsNotRunning() {
        XCTAssertTrue(Prompts.full(for: .fall).contains("NOT running"))
    }

    func testFallPromptHasNoBaseline() {
        XCTAssertFalse(Prompts.full(for: .fall).contains("baseline"))
        XCTAssertTrue(Prompts.full(for: .fall).contains("mid-air"))
        XCTAssertFalse(Prompts.followUp(for: .fall).contains("baseline"))
        XCTAssertTrue(Prompts.followUp(for: .fall).contains("mid-air"))
        XCTAssertTrue(Prompts.full(for: .walk).contains("baseline"))
    }

    func testPettedPromptHasNoHand() {
        XCTAssertTrue(Prompts.full(for: .petted).contains("No hand"))
    }

    func testMenuPromptIsFullBeforeAnyImport() {
        XCTAssertEqual(Prompts.menuPrompt(for: .sit, hasImportedActions: false, fullRequested: false),
                       Prompts.full(for: .sit))
    }

    func testMenuPromptIsFollowUpAfterAnImport() {
        XCTAssertEqual(Prompts.menuPrompt(for: .sit, hasImportedActions: true, fullRequested: false),
                       Prompts.followUp(for: .sit))
    }

    func testMenuPromptIsFullWhenRequested() {
        XCTAssertEqual(Prompts.menuPrompt(for: .sit, hasImportedActions: true, fullRequested: true),
                       Prompts.full(for: .sit))
    }
}

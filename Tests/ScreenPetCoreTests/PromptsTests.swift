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

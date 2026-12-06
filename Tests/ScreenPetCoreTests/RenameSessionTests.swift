import XCTest
@testable import ScreenPetCore

final class RenameSessionTests: XCTestCase {
    private let others = ["Mia", "Tom"]

    private func session(_ draft: String) -> RenameSession {
        var session = RenameSession(petID: "pet-a", originalName: "Rex")
        session.draft = draft
        return session
    }

    func testOpensWithTheCurrentNameAndRemembersItsPet() {
        let session = RenameSession(petID: "pet-a", originalName: "Rex")
        XCTAssertEqual(session.draft, "Rex")
        XCTAssertEqual(session.petID, "pet-a")
    }

    func testAValidChangedNameCommitsToThePetItWasOpenedFor() {
        for request in [RenameSession.Request.submit, .focusLoss, .selectOtherPet, .addPet, .deletePet, .closeWindow] {
            XCTAssertEqual(session("  Max ").resolve(before: request, otherNames: others),
                           .commit(petID: "pet-a", name: "Max"), "\(request)")
        }
    }

    func testAChangeOfCaseIsAChange() {
        XCTAssertEqual(session("REX").resolve(before: .selectOtherPet, otherNames: others),
                       .commit(petID: "pet-a", name: "REX"))
    }

    func testAnUnchangedNameJustEnds() {
        XCTAssertEqual(session(" Rex ").resolve(before: .addPet, otherNames: others), .end)
    }

    func testAnInvalidNameKeepsTheFieldAndDoesNotLetTheActionRun() {
        XCTAssertEqual(session("").resolve(before: .selectOtherPet, otherNames: others), .keepOpen(.empty))
        XCTAssertEqual(session("mia").resolve(before: .closeWindow, otherNames: others), .keepOpen(.duplicate))
        XCTAssertEqual(session(String(repeating: "x", count: 31)).resolve(before: .focusLoss, otherNames: others),
                       .keepOpen(.tooLong(max: 30)))
    }

    func testCancelAlwaysEndsWithoutCommitting() {
        XCTAssertEqual(session("Max").resolve(before: .cancel, otherNames: others), .end)
        XCTAssertEqual(session("").resolve(before: .cancel, otherNames: others), .end)
    }

    func testResolutionTellsWhetherTheRequestMayGoOn() {
        XCTAssertTrue(RenameSession.Resolution.end.letsRequestProceed)
        XCTAssertTrue(RenameSession.Resolution.commit(petID: "a", name: "b").letsRequestProceed)
        XCTAssertFalse(RenameSession.Resolution.keepOpen(.empty).letsRequestProceed)
    }

    /// A name stored before the character rules keeps working: opening and closing its field writes nothing.
    func testUnchangedOldNameThatBreaksTheRulesJustEnds() {
        let session = RenameSession(petID: "pet-1", originalName: "Ke\ndi")
        XCTAssertEqual(session.resolve(before: .focusLoss, otherNames: []), .end)
        let bidi = RenameSession(petID: "pet-2", originalName: "\u{202E}Kedi")
        XCTAssertEqual(bidi.resolve(before: .submit, otherNames: []), .end)
    }
}

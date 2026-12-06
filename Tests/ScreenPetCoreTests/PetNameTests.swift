import XCTest
@testable import ScreenPetCore

final class PetNameTests: XCTestCase {
    func testNormalizedTrimsWhitespaceAndNewlines() {
        XCTAssertEqual(PetName.normalized("  Kedi \n"), "Kedi")
    }

    func testEmptyNameIsAProblem() {
        XCTAssertEqual(PetName.problem("", existing: []), .empty)
        XCTAssertEqual(PetName.problem("   \n", existing: []), .empty)
    }

    func testNameLongerThanMaximumIsTooLong() {
        XCTAssertEqual(PetName.maxLength, 30)
        XCTAssertEqual(PetName.problem(String(repeating: "a", count: 31), existing: []), .tooLong(max: 30))
        XCTAssertNil(PetName.problem(String(repeating: "a", count: 30), existing: []))
    }

    func testDuplicateIgnoresCase() {
        XCTAssertEqual(PetName.problem("kedi", existing: ["Kedi"]), .duplicate)
        XCTAssertEqual(PetName.problem(" KEDI ", existing: ["Kedi"]), .duplicate)
        XCTAssertNil(PetName.problem("Köpek", existing: ["Kedi"]))
    }

    /// Turkish dotted and dotless I: a name matches under root or Turkish case folding.
    func testTurkishCaseVariantsAreTheSameName() {
        XCTAssertTrue(PetName.same("kedi", "KEDİ"))
        XCTAssertTrue(PetName.same("kedi", "KEDI"))
        XCTAssertTrue(PetName.same("ışık", "IŞIK"))
        XCTAssertTrue(PetName.same("isik", "ISIK"))
        XCTAssertEqual(PetName.problem("KEDİ", existing: ["kedi"]), .duplicate)
        XCTAssertEqual(PetName.problem("ışık", existing: ["IŞIK"]), .duplicate)
    }

    func testComposedAndDecomposedFormsAreTheSameName() {
        let composed = "Ka\u{015F}"
        let decomposed = "Kas\u{0327}"
        XCTAssertTrue(PetName.same(composed, decomposed))
        XCTAssertEqual(PetName.problem(decomposed, existing: [composed]), .duplicate)
    }

    func testDifferentNamesStayDifferent() {
        XCTAssertFalse(PetName.same("Kedi", "Köpek"))
        XCTAssertFalse(PetName.same("Kaş", "Kas"))
        XCTAssertNil(PetName.problem("Kas", existing: ["Kaş"]))
    }

    func testFirstFreeSkipsTakenNamesIgnoringCase() {
        XCTAssertEqual(PetName.firstFree(existing: ["Pet 1", "pet 3"]), "Pet 2")
        XCTAssertEqual(PetName.firstFree(existing: []), "Pet 1")
        XCTAssertEqual(PetName.firstFree(existing: ["PET 1", "Pet 2"]), "Pet 3")
    }

    // MARK: - Characters

    func testNormalizedCollapsesRunsOfWhitespaceIntoOneSpace() {
        XCTAssertEqual(PetName.normalized("Ke\ndi"), "Ke di")
        XCTAssertEqual(PetName.normalized(" Kedi \t\t  Şans "), "Kedi Şans")
    }

    func testControlAndBidiCharactersAreRejected() {
        XCTAssertEqual(PetName.problem("Ke\u{0}di", existing: []), .invalidCharacters)
        XCTAssertEqual(PetName.problem("Ke\u{7F}di", existing: []), .invalidCharacters)
        XCTAssertEqual(PetName.problem("\u{202E}Kedi", existing: []), .invalidCharacters)
        XCTAssertEqual(PetName.problem("Ke\u{200F}di", existing: []), .invalidCharacters)
        XCTAssertEqual(PetName.problem("Ke\u{2066}di\u{2069}", existing: []), .invalidCharacters)
        XCTAssertNil(PetName.problem("Ke\ndi", existing: []), "a newline becomes a space")
        XCTAssertNil(PetName.problem("Kedi'm Şans", existing: []))
    }

    // MARK: - Matching

    func testExactNameWinsOverCaseFoldedMatches() {
        let names = ["isik", "ısık"]
        XCTAssertEqual(PetName.match("isik", in: names), .one(0))
        XCTAssertEqual(PetName.match(" ısık ", in: names), .one(1))
        XCTAssertEqual(PetName.match("ISIK", in: names), .ambiguous([0, 1]))
        XCTAssertEqual(PetName.match("Kedi", in: names), .none)
    }

    func testCaseFoldedMatchFindsTheOnlyCandidate() {
        XCTAssertEqual(PetName.match("kedi", in: ["Tom", "KEDİ"]), .one(1))
        XCTAssertEqual(PetName.match("Kas\u{0327}", in: ["Ka\u{015F}"]), .one(0), "canonical equivalents match exactly")
    }
}

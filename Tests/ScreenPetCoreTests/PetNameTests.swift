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
}

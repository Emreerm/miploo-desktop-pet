import XCTest
@testable import ScreenPetCore

final class PetSelectionTests: XCTestCase {
    private let rex = PetRecord(id: "pet-a", name: "Rex", hidden: false)
    private let mia = PetRecord(id: "pet-b", name: "Mia", hidden: true)
    private let tom = PetRecord(id: "pet-c", name: "Tom", hidden: false)

    func testPreferredPetIsKeptWhileListed() {
        XCTAssertEqual(PetSelection.resolve(preferred: "pet-b", in: [rex, mia, tom]), "pet-b")
    }

    func testHiddenPetStaysSelectable() {
        XCTAssertEqual(PetSelection.resolve(preferred: mia.id, in: [rex, mia]), mia.id)
    }

    func testMissingOrNoPreferenceFallsBackToTheDefaultPet() {
        XCTAssertEqual(PetSelection.resolve(preferred: "gone", in: [rex, mia]), "pet-a")
        XCTAssertEqual(PetSelection.resolve(preferred: nil, in: [mia, tom]), "pet-b")
    }

    func testNoPetsSelectsNothing() {
        XCTAssertNil(PetSelection.resolve(preferred: "pet-a", in: []))
    }

    func testRemovedWhenThePreferredPetIsNoLongerListed() {
        XCTAssertTrue(PetSelection.wasRemoved(selected: "pet-b", now: [rex, tom]))
        XCTAssertFalse(PetSelection.wasRemoved(selected: "pet-b", now: [rex, mia]))
        XCTAssertFalse(PetSelection.wasRemoved(selected: nil, now: [rex]))
    }

    func testAfterDeletingThePetThatFollowsIsSelected() {
        XCTAssertEqual(PetSelection.afterRemoving("pet-a", from: [rex, mia, tom]), "pet-b")
        XCTAssertEqual(PetSelection.afterRemoving("pet-b", from: [rex, mia, tom]), "pet-c")
    }

    func testAfterDeletingTheLastInLineTheDefaultPetIsSelected() {
        XCTAssertEqual(PetSelection.afterRemoving("pet-c", from: [rex, mia, tom]), "pet-a")
    }

    func testAfterDeletingTheOnlyPetNothingIsSelected() {
        XCTAssertNil(PetSelection.afterRemoving("pet-a", from: [rex]))
    }

    func testAfterDeletingAnUnlistedPetTheDefaultIsSelected() {
        XCTAssertEqual(PetSelection.afterRemoving("gone", from: [rex, mia]), "pet-a")
    }

    func testNewPetCanBeAddedBelowTheLimit() {
        XCTAssertTrue(PetSelection.canAdd(count: 0))
        XCTAssertTrue(PetSelection.canAdd(count: PetLibrary.maximumPets - 1))
        XCTAssertFalse(PetSelection.canAdd(count: PetLibrary.maximumPets))
        XCTAssertFalse(PetSelection.canAdd(count: PetLibrary.maximumPets + 2))
    }

    func testLibraryProblemsAreToldApart() {
        struct Other: Error {}
        XCTAssertEqual(PetSelection.libraryProblemKey(for: PetLibraryError.unsupportedVersion(9)), .petLibraryNewer)
        XCTAssertEqual(PetSelection.libraryProblemKey(for: FileLockError.lockFailed(errno: 5)), .petLibraryLocked)
        XCTAssertEqual(PetSelection.libraryProblemKey(for: Other()), .petLibraryUnreadable)
    }

    func testEachNameProblemHasItsOwnMessage() {
        let keys = [PetNameProblem.empty, .tooLong(max: PetName.maxLength), .duplicate].map(\.messageKey)
        XCTAssertEqual(Set(keys).count, 3)
        XCTAssertEqual(PetNameProblem.tooLong(max: 30).message(language: "en-US"), "Use at most 30 characters.")
        XCTAssertEqual(PetNameProblem.tooLong(max: 30).message(language: "tr-TR"), "En fazla 30 karakter kullanın.")
    }

    // MARK: - The first pet (fix round 1, M6)

    func testTheWindowCreatesAPetOnlyWhenOpeningEmptyOrAfterDeletingTheLastPetItself() {
        XCTAssertTrue(PetSelection.createsFirstPet(after: .windowOpened, petsLeft: 0))
        XCTAssertTrue(PetSelection.createsFirstPet(after: .lastPetDeletedInWindow, petsLeft: 0))
        XCTAssertFalse(PetSelection.createsFirstPet(after: .outsideChange, petsLeft: 0))
        XCTAssertFalse(PetSelection.createsFirstPet(after: .windowOpened, petsLeft: 1))
    }

    func testAPetIsShownOnlyWhenNeitherItNorAllPetsAreHidden() {
        let shown = PetRecord(id: "a", name: "Kedi", hidden: false)
        let hidden = PetRecord(id: "b", name: "Tom", hidden: true)
        XCTAssertTrue(shown.isShown(allHidden: false))
        XCTAssertFalse(shown.isShown(allHidden: true))
        XCTAssertFalse(hidden.isShown(allHidden: false))
        XCTAssertFalse(hidden.isShown(allHidden: true))
    }

    func testInvalidCharactersHaveTheirOwnMessage() {
        XCTAssertEqual(PetNameProblem.invalidCharacters.messageKey, .petNameInvalidCharacters)
        XCTAssertEqual(PetNameProblem.invalidCharacters.message(language: "en"),
                       "This name has characters that can’t be used.")
        XCTAssertEqual(PetNameProblem.invalidCharacters.message(language: "tr"),
                       "Bu adda kullanılamayan karakterler var.")
    }
}

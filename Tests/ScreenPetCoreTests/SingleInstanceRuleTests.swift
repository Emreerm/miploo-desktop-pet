import XCTest
@testable import ScreenPetCore

final class SingleInstanceRuleTests: XCTestCase {
    private let bundleID = "com.emreerim.ScreenPet"

    func testABundledAppWithTheRealHomeChecks() {
        XCTAssertTrue(SingleInstanceRule.checksForOtherCopies(bundleIdentifier: bundleID, environment: [:]))
    }

    func testABinaryWithoutABundleIdentifierNeverChecks() {
        XCTAssertFalse(SingleInstanceRule.checksForOtherCopies(bundleIdentifier: nil, environment: [:]))
        XCTAssertFalse(SingleInstanceRule.checksForOtherCopies(bundleIdentifier: "", environment: [:]))
        XCTAssertFalse(SingleInstanceRule.checksForOtherCopies(
            bundleIdentifier: nil, environment: ["SCREENPET_SINGLE_INSTANCE": "1"]))
    }

    func testATemporaryHomeSkipsTheCheckUnlessAskedFor() {
        let temporary = ["CFFIXED_USER_HOME": "/tmp/home"]
        XCTAssertFalse(SingleInstanceRule.checksForOtherCopies(bundleIdentifier: bundleID, environment: temporary))
        XCTAssertTrue(SingleInstanceRule.checksForOtherCopies(
            bundleIdentifier: bundleID, environment: temporary.merging(["SCREENPET_SINGLE_INSTANCE": "1"]) { $1 }))
        XCTAssertFalse(SingleInstanceRule.checksForOtherCopies(
            bundleIdentifier: bundleID, environment: temporary.merging(["SCREENPET_SINGLE_INSTANCE": "0"]) { $1 }))
    }

    func testQuitsOnlyWhenAnotherLiveCopyRuns() {
        let me: Int32 = 100
        XCTAssertFalse(SingleInstanceRule.anotherCopyIsRunning(ownPID: me, running: [(me, false)]))
        XCTAssertFalse(SingleInstanceRule.anotherCopyIsRunning(ownPID: me, running: [(me, false), (200, true)]),
                       "a copy that already terminated does not count")
        XCTAssertTrue(SingleInstanceRule.anotherCopyIsRunning(ownPID: me, running: [(me, false), (200, false)]))
    }
}

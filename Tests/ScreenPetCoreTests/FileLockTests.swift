import Foundation
import XCTest
@testable import ScreenPetCore

final class FileLockTests: XCTestCase {
    private var lockURL: URL!

    override func setUpWithError() throws {
        lockURL = FileManager.default.temporaryDirectory.appendingPathComponent("FileLockTests-\(UUID().uuidString).lock")
    }

    override func tearDownWithError() throws {
        try? FileManager.default.removeItem(at: lockURL)
    }

    func testWaitsForAShortHolderThenRuns() throws {
        let fd = open(lockURL.path, O_RDWR | O_CREAT, 0o644)
        XCTAssertGreaterThanOrEqual(fd, 0)
        defer { close(fd) }
        XCTAssertEqual(flock(fd, LOCK_EX), 0)
        DispatchQueue.global().asyncAfter(deadline: .now() + 0.2) { flock(fd, LOCK_UN) }

        let ran = try FileLock.withExclusiveLock(at: lockURL, timeout: 3) { true }
        XCTAssertTrue(ran)
    }

    func testGivesUpAfterTheTimeoutWithoutRunning() throws {
        let fd = open(lockURL.path, O_RDWR | O_CREAT, 0o644)
        XCTAssertGreaterThanOrEqual(fd, 0)
        defer { close(fd) }
        XCTAssertEqual(flock(fd, LOCK_EX), 0)

        let start = Date()
        XCTAssertThrowsError(try FileLock.withExclusiveLock(at: lockURL, timeout: 0.25) { XCTFail("must not run") }) {
            XCTAssertEqual($0 as? FileLockError, .timedOut)
        }
        let waited = Date().timeIntervalSince(start)
        XCTAssertGreaterThanOrEqual(waited, 0.25)
        XCTAssertLessThan(waited, 1.5)
    }
}

import Foundation

/// The library's lock file could not be opened or locked; `errno` says why.
public enum FileLockError: Error, Equatable {
    case openFailed(errno: Int32)
    case lockFailed(errno: Int32)
}

/// An exclusive advisory `flock` on a lock file, shared by every process and thread that opens it.
/// Each call opens its own descriptor, so two threads of one process also exclude each other.
enum FileLock {
    /// Creates the lock file (not its folder) when missing, holds `LOCK_EX` while `body` runs.
    static func withExclusiveLock<T>(at url: URL, _ body: () throws -> T) throws -> T {
        let fd = open(url.path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644)
        guard fd >= 0 else { throw FileLockError.openFailed(errno: errno) }
        defer { close(fd) }

        var result = flock(fd, LOCK_EX)
        while result != 0 && errno == EINTR {
            result = flock(fd, LOCK_EX)
        }
        guard result == 0 else { throw FileLockError.lockFailed(errno: errno) }
        defer { flock(fd, LOCK_UN) }

        return try body()
    }
}

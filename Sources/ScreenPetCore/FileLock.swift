import Foundation

/// The library's lock file could not be opened or locked; `errno` says why.
public enum FileLockError: Error, Equatable {
    case openFailed(errno: Int32)
    case lockFailed(errno: Int32)
    /// Another process held the lock for longer than the caller was willing to wait.
    case timedOut
}

/// An exclusive advisory `flock` on a lock file, shared by every process and thread that opens it.
/// Each call opens its own descriptor, so two threads of one process also exclude each other.
enum FileLock {
    /// How long a caller waits for another holder before giving up with `timedOut`.
    static let defaultTimeout: TimeInterval = 5
    /// Pause between two non-blocking attempts.
    private static let retryInterval: TimeInterval = 0.02

    /// Creates the lock file (not its folder) when missing, holds `LOCK_EX` while `body` runs.
    /// Never blocks in the kernel: it tries `LOCK_EX | LOCK_NB` every `retryInterval` and throws `timedOut`
    /// once `timeout` has passed without getting the lock; `body` then does not run.
    static func withExclusiveLock<T>(at url: URL, timeout: TimeInterval = defaultTimeout,
                                     _ body: () throws -> T) throws -> T {
        let fd = open(url.path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644)
        guard fd >= 0 else { throw FileLockError.openFailed(errno: errno) }
        defer { close(fd) }

        try acquire(fd, timeout: timeout)
        defer { flock(fd, LOCK_UN) }

        return try body()
    }

    private static func acquire(_ fd: Int32, timeout: TimeInterval) throws {
        let deadline = ProcessInfo.processInfo.systemUptime + max(timeout, 0)
        while true {
            if flock(fd, LOCK_EX | LOCK_NB) == 0 { return }
            let code = errno
            if code == EINTR { continue }
            guard code == EWOULDBLOCK else { throw FileLockError.lockFailed(errno: code) }
            let remaining = deadline - ProcessInfo.processInfo.systemUptime
            guard remaining > 0 else { throw FileLockError.timedOut }
            Thread.sleep(forTimeInterval: min(retryInterval, remaining))
        }
    }
}

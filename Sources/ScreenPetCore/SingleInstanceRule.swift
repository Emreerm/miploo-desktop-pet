import Foundation

/// Whether a launching Screen Pet must quit because another copy already runs. Two copies would draw every pet
/// twice, and an older copy left running after an update writes where the new one no longer reads.
///
/// The rule: a process with a bundle identifier checks for other running applications with the same bundle
/// identifier (any version, any path); if one that has not terminated exists, the new process quits without
/// activating anything. A binary without a bundle identifier (a `swift build` debug binary) never checks. A launch
/// with a temporary home (`CFFIXED_USER_HOME` set, as for verification) skips the check. The environment variable
/// `SCREENPET_SINGLE_INSTANCE` overrides both home cases: `1` checks, any other value does not.
public enum SingleInstanceRule {
    public static let temporaryHomeVariable = "CFFIXED_USER_HOME"
    public static let forceCheckVariable = "SCREENPET_SINGLE_INSTANCE"

    public static func checksForOtherCopies(bundleIdentifier: String?, environment: [String: String]) -> Bool {
        guard let bundleIdentifier, !bundleIdentifier.isEmpty else { return false }
        if let forced = environment[forceCheckVariable] { return forced == "1" }
        return environment[temporaryHomeVariable] == nil
    }

    /// `running` lists every application with this bundle identifier: process id and whether it terminated.
    public static func anotherCopyIsRunning(ownPID: Int32, running: [(pid: Int32, isTerminated: Bool)]) -> Bool {
        running.contains { $0.pid != ownPID && !$0.isTerminated }
    }
}

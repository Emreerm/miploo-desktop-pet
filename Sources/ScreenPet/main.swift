import AppKit
import os
import ScreenPetCore

MainActor.assumeIsolated {
    // Another copy (any version, any path) already shows the pets: quit before anything is shown or activated.
    let bundleIdentifier = Bundle.main.bundleIdentifier
    if SingleInstanceRule.checksForOtherCopies(bundleIdentifier: bundleIdentifier,
                                               environment: ProcessInfo.processInfo.environment),
       let bundleIdentifier {
        let running = NSRunningApplication.runningApplications(withBundleIdentifier: bundleIdentifier)
            .map { (pid: $0.processIdentifier, isTerminated: $0.isTerminated) }
        if SingleInstanceRule.anotherCopyIsRunning(ownPID: ProcessInfo.processInfo.processIdentifier, running: running) {
            Logger(subsystem: "com.emreerim.ScreenPet", category: "launch").notice(
                "Another copy of Screen Pet (\(bundleIdentifier, privacy: .public)) is already running; quitting")
            exit(0)
        }
    }

    let app = NSApplication.shared
    let delegate = AppDelegate()
    app.delegate = delegate
    app.setActivationPolicy(.accessory)
    // `NSApplication.delegate` is weak; keep the delegate alive for the whole run.
    withExtendedLifetime(delegate) {
        app.run()
    }
}

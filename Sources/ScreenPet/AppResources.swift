import CoreText
import Foundation
import os

/// Files shipped beside the app: in an assembled app they sit flat in `Contents/Resources/`; in a `swift build`
/// product they sit in `ScreenPet_ScreenPet.bundle` next to the executable, nested one folder deeper.
/// Never uses `Bundle.module`, which traps when its bundle is missing.
enum AppResources {
    private static let bundleName = "ScreenPet_ScreenPet.bundle"
    private static let logger = Logger(subsystem: "com.emreerim.ScreenPet", category: "resources")

    /// The bundled file `name` (for example "bubble.png"), or nil when neither location has it.
    static func url(_ name: String) -> URL? {
        candidates(for: name).first { FileManager.default.fileExists(atPath: $0.path) }
    }

    private static func candidates(for name: String) -> [URL] {
        var urls: [URL] = []
        if let resources = Bundle.main.resourceURL {
            urls.append(resources.appendingPathComponent(name))
        }
        let executableDirectory = Bundle.main.executableURL?.deletingLastPathComponent()
            ?? URL(fileURLWithPath: CommandLine.arguments.first ?? ".").deletingLastPathComponent()
        let bundle = executableDirectory.appendingPathComponent(bundleName)
        // `.copy("Resources")` keeps the folder, under `Contents/Resources/` on macOS or at the bundle's top.
        urls.append(bundle.appendingPathComponent("Contents/Resources/Resources").appendingPathComponent(name))
        urls.append(bundle.appendingPathComponent("Resources").appendingPathComponent(name))
        return urls
    }

    /// Registers the bundled pixel font for this process only; never installs it.
    /// On failure the bubbles fall back to the system monospaced font.
    static func registerFonts() {
        guard let url = url(PixelFont.fileName) else {
            logger.error("Bubble font \(PixelFont.fileName, privacy: .public) not found; using the system font")
            return
        }
        var error: Unmanaged<CFError>?
        guard CTFontManagerRegisterFontsForURL(url as CFURL, .process, &error) else {
            let reason = error.map { String(describing: $0.takeRetainedValue()) } ?? "unknown error"
            logger.error("Could not register the bubble font: \(reason, privacy: .public); using the system font")
            return
        }
    }
}

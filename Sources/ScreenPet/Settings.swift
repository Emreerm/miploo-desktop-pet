import CoreGraphics
import Foundation
import ScreenPetCore
import ServiceManagement

enum PetSize: String, CaseIterable {
    case small, medium, large

    /// Height of the walk content on screen, in points.
    var walkHeightPoints: CGFloat {
        switch self {
        case .small: return 64
        case .medium: return 96
        case .large: return 128
        }
    }
}

/// User preferences stored in `UserDefaults`. Posts `changedNotification` when a value changes.
final class Settings {
    static let shared = Settings()
    static let changedNotification = Notification.Name("com.emreerim.ScreenPet.settingsChanged")

    private enum Key {
        static let petSize = "petSize"
        static let isHidden = "isHidden"
        static let speechBubbles = "speechBubbles"
        static let language = "language"
        static let tourSeen = "tourSeen"
        static let samplePetInstalled = "samplePetInstalled"
    }

    private let defaults: UserDefaults
    /// `speechBubbles` as last read or set; pets read it on every tick.
    private var speechBubblesCache: Bool?

    private init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
    }

    var petSize: PetSize {
        get { defaults.string(forKey: Key.petSize).flatMap(PetSize.init(rawValue:)) ?? .medium }
        set {
            guard newValue != petSize else { return }
            defaults.set(newValue.rawValue, forKey: Key.petSize)
            postChanged()
        }
    }

    var isHidden: Bool {
        get { defaults.bool(forKey: Key.isHidden) }
        set {
            guard newValue != isHidden else { return }
            defaults.set(newValue, forKey: Key.isHidden)
            postChanged()
        }
    }

    /// Pets now and then say a short line in a pixel bubble. On unless the user turned it off.
    var speechBubbles: Bool {
        // `bool(forKey:)` also reads "NO"/"0" given as a launch argument (`-speechBubbles NO`).
        get {
            if let cached = speechBubblesCache { return cached }
            let value = defaults.object(forKey: Key.speechBubbles) == nil ? true : defaults.bool(forKey: Key.speechBubbles)
            speechBubblesCache = value
            return value
        }
        set {
            guard newValue != speechBubbles else { return }
            defaults.set(newValue, forKey: Key.speechBubbles)
            speechBubblesCache = newValue
            postChanged()
        }
    }

    /// The app's language; `system` follows macOS. Read also from the argument domain (`-language tr`).
    var language: AppLanguage {
        get { defaults.string(forKey: Key.language).flatMap(AppLanguage.init(rawValue:)) ?? .system }
        set {
            guard newValue != language else { return }
            defaults.set(newValue.rawValue, forKey: Key.language)
            L10n.setLanguage(newValue)
            postChanged()
        }
    }

    /// The first-run tour was finished or skipped; it then never starts by itself again (the menu still offers it).
    /// Read also from the argument domain (`-tourSeen YES`). Never written under `--demo-tour`.
    var tourSeen: Bool {
        get { defaults.bool(forKey: Key.tourSeen) }
        set {
            guard newValue != tourSeen else { return }
            defaults.set(newValue, forKey: Key.tourSeen)
        }
    }

    /// Whether the sample pet was ever installed, so a user who deleted every pet before the tour was seen does
    /// not get it again at launch. Read also from the argument domain. Never written under `--demo-tour`.
    var samplePetInstalled: Bool {
        get { defaults.bool(forKey: Key.samplePetInstalled) }
        set {
            guard newValue != samplePetInstalled else { return }
            defaults.set(newValue, forKey: Key.samplePetInstalled)
        }
    }

    /// Hands the stored language to `L10n`; called at launch before the first string is built.
    func applyLanguage() {
        L10n.setLanguage(language)
    }

    // MARK: - Launch at login

    enum LaunchAtLogin: Equatable {
        /// Not running from an app bundle, or registration failed: the menu item is disabled.
        case unavailable
        case on
        case off
    }

    /// Set once registration throws, so the menu stops offering an item that cannot work.
    private var launchAtLoginFailed = false

    var launchAtLogin: LaunchAtLogin {
        guard !launchAtLoginFailed, Bundle.main.bundleURL.pathExtension == "app" else { return .unavailable }
        switch SMAppService.mainApp.status {
        case .enabled, .requiresApproval: return .on
        // `.notFound` is also what an app that has never registered reports (seen on an ad-hoc signed and on a
        // sandboxed build), so the item stays available; a registration that throws turns it off below.
        case .notRegistered, .notFound: return .off
        @unknown default: return .unavailable
        }
    }

    /// Registers or unregisters the app as a login item. A registration that needs the user's
    /// approval opens the Login Items pane of System Settings.
    func setLaunchAtLogin(_ enabled: Bool) {
        let service = SMAppService.mainApp
        guard enabled else {
            // On failure the item keeps showing the real status, so the user can retry.
            try? service.unregister()
            return
        }
        do {
            try service.register()
            if service.status == .requiresApproval {
                SMAppService.openSystemSettingsLoginItems()
            }
        } catch {
            launchAtLoginFailed = true
        }
    }

    private func postChanged() {
        NotificationCenter.default.post(name: Self.changedNotification, object: self)
    }
}

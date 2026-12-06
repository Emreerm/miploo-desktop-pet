import CoreGraphics
import Foundation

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
    }

    private let defaults: UserDefaults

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

    private func postChanged() {
        NotificationCenter.default.post(name: Self.changedNotification, object: self)
    }
}

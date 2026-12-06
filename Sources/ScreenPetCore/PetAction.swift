import Foundation

/// The six things a pet can do. Raw values name the on-disk folders and manifest keys.
public enum PetAction: String, CaseIterable, Codable, Sendable {
    case idle, sit, walk, run, stretch, sleep

    /// Number of frames the sprite sheet prompt asks for.
    public var expectedFrameCount: Int {
        switch self {
        case .idle, .sit, .sleep: return 6
        case .walk, .run, .stretch: return 8
        }
    }

    public var defaultFPS: Double {
        switch self {
        case .idle, .sit: return 5
        case .walk: return 9
        case .run: return 12
        case .stretch: return 8
        case .sleep: return 3
        }
    }

    public var loops: Bool {
        self != .stretch
    }
}

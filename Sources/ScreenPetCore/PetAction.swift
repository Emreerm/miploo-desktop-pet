import Foundation

/// Everything a pet can do. Raw values name the on-disk folders and manifest keys.
public enum PetAction: String, CaseIterable, Codable, Sendable {
    case idle, sit, walk, run, stretch, sleep, fall, petted

    /// Row order of a grid sprite sheet, top to bottom.
    public static let gridOrder: [PetAction] = [.walk, .run, .idle, .sit, .stretch, .sleep, .fall, .petted]

    /// Frames per row in a grid sprite sheet.
    public static let gridFrameCount = 6

    /// Number of frames the sprite sheet prompt asks for.
    public var expectedFrameCount: Int {
        switch self {
        case .idle, .sit, .sleep, .fall, .petted: return 6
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
        case .fall: return 10
        case .petted: return 8
        }
    }

    public var loops: Bool {
        self != .stretch
    }

    /// Played only in reaction to the user (dropping, petting), never chosen spontaneously.
    public var isReactive: Bool {
        self == .fall || self == .petted
    }
}

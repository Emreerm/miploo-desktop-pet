import Foundation

/// What the import window would lose if it dropped what is on screen: a sheet loaded from a file
/// (or re-split) and not saved since, frame marks that differ from what is stored, or a changed scale.
/// Switching pets, loading another file and closing the window ask first when `needsConfirmation`.
public struct UnsavedChanges: Equatable, Sendable {
    public enum Loss: Equatable, Sendable {
        /// A loaded sheet that has not been saved, with whatever marks it has.
        case image
        /// Which frames are left out differs from what is saved.
        case frameMarks
        /// Only the scale differs from what is saved.
        case scale
    }

    /// Scales closer than this count as the same; the window shows two decimals.
    public static let scaleTolerance = 0.005

    /// A sheet on screen that came from a file or a re-split and has not been saved since.
    public var hasFreshImage: Bool
    /// Frames left out now, per action (one action for a single sheet, every row for a grid).
    public var marks: [PetAction: Set<Int>]
    /// Frames left out as last stored or saved, per action.
    public var savedMarks: [PetAction: Set<Int>]
    /// The effective scale on screen and as stored, for a stored single action; nil otherwise.
    public var scale: Double?
    public var savedScale: Double?

    public init(hasFreshImage: Bool = false, marks: [PetAction: Set<Int>] = [:],
                savedMarks: [PetAction: Set<Int>] = [:], scale: Double? = nil, savedScale: Double? = nil) {
        self.hasFreshImage = hasFreshImage
        self.marks = marks
        self.savedMarks = savedMarks
        self.scale = scale
        self.savedScale = savedScale
    }

    /// An action without marks counts the same as an action not listed.
    public var loss: Loss? {
        if hasFreshImage { return .image }
        if Self.withoutEmpty(marks) != Self.withoutEmpty(savedMarks) { return .frameMarks }
        if let scale, let savedScale, abs(scale - savedScale) >= Self.scaleTolerance { return .scale }
        return nil
    }

    public var needsConfirmation: Bool { loss != nil }

    /// Showing another action tab replaces what is on screen with that action's stored sheet, unless the
    /// window keeps the sheet across tabs (`keepsSheet`: a file loaded in this window, or a grid sheet).
    public func needsConfirmationToShowAnotherAction(keepsSheet: Bool) -> Bool {
        !keepsSheet && needsConfirmation
    }

    private static func withoutEmpty(_ marks: [PetAction: Set<Int>]) -> [PetAction: Set<Int>] {
        marks.filter { !$0.value.isEmpty }
    }
}

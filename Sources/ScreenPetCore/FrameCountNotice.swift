import Foundation

/// When the import window shows "N found, M expected" for a single-action sheet.
public enum FrameCountNotice {
    /// Where the sheet shown came from.
    public enum Origin: Equatable, Sendable {
        /// A file chosen or dropped in this window.
        case fresh
        /// The stored sheet of an action, with the frame-count hint its entry was saved with.
        case stored(frameCountHint: Int?)
    }

    /// True when something was detected, it differs from the action's single-sheet count, and the sheet is not a
    /// stored action that came from an eight-row sheet (saved with hint `PetAction.gridFrameCount`: 6 frames by
    /// design, whatever an unhinted re-detection of its row returns).
    public static func shows(for action: PetAction, detected: Int, origin: Origin) -> Bool {
        guard detected > 0, detected != action.expectedFrameCount else { return false }
        if case .stored(let hint) = origin, hint == PetAction.gridFrameCount { return false }
        return true
    }
}

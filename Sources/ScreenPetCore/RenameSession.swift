import Foundation

/// A pet name open for editing in the import window. It remembers the pet it was opened for and its own
/// draft, so a commit always lands on that pet, whatever is selected by then.
public struct RenameSession: Equatable, Sendable {
    /// What is about to happen while the name is open.
    public enum Request: Equatable, Sendable {
        case submit, focusLoss, selectOtherPet, addPet, deletePet, closeWindow
        /// Escape or the field's cancel button.
        case cancel
    }

    public enum Resolution: Equatable, Sendable {
        /// Save `name` on `petID`, end the session, then let the request run.
        case commit(petID: String, name: String)
        /// End the session without writing, then let the request run.
        case end
        /// Keep the field open with this reason; the request does not run.
        case keepOpen(PetNameProblem)

        public var letsRequestProceed: Bool {
            if case .keepOpen = self { return false }
            return true
        }
    }

    public let petID: String
    public let originalName: String
    public var draft: String

    public init(petID: String, originalName: String) {
        self.petID = petID
        self.originalName = originalName
        self.draft = originalName
    }

    /// The same rule for every request but cancel: a valid changed name is committed to `petID`,
    /// an unchanged one just ends, an invalid one keeps the field open and stops the request.
    /// `otherNames` are the other pets' names (not this one's). An unchanged name is compared after normalizing
    /// both sides, so a name stored before the current rules is never rewritten or refused just by closing the field.
    public func resolve(before request: Request, otherNames: [String]) -> Resolution {
        if request == .cancel { return .end }
        let name = PetName.normalized(draft)
        if name == PetName.normalized(originalName) { return .end }
        if let problem = PetName.problem(draft, existing: otherNames) { return .keepOpen(problem) }
        return .commit(petID: petID, name: name)
    }
}

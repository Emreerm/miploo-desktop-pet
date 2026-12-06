import Foundation

/// What a pet folder's `pet.json` looked like at one moment: its bytes, modification date and file number.
/// Every write to a pet (`saveAction`, which also covers new exclusions, `setScale`, `removeAction`)
/// rewrites `pet.json` atomically, so an unchanged fingerprint means the stored pet is unchanged —
/// even a re-save with byte-identical manifest replaces the file and so changes its date and file number.
public struct PetFingerprint: Equatable, Sendable {
    /// `nil` when `pet.json` is missing or unreadable.
    public let manifest: Data?
    public let modified: Date?
    public let fileNumber: UInt64?

    public init(manifest: Data?, modified: Date?, fileNumber: UInt64?) {
        self.manifest = manifest
        self.modified = modified
        self.fileNumber = fileNumber
    }

    /// True when the pet must be loaded again: nothing was attempted yet, or the folder changed since.
    public func changed(since previous: PetFingerprint?) -> Bool {
        previous != self
    }
}

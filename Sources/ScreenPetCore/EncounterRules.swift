import Foundation

/// One pet as the encounter rule sees it: its visible pixels' horizontal span and whether it is free to greet.
public struct EncounterCandidate: Equatable, Sendable {
    public var id: String
    public var opaqueMinX: Double
    public var opaqueMaxX: Double
    /// engine.canEncounter && shown && not dragging
    public var canEncounter: Bool

    public init(id: String, opaqueMinX: Double, opaqueMaxX: Double, canEncounter: Bool) {
        self.id = id
        self.opaqueMinX = opaqueMinX
        self.opaqueMaxX = opaqueMaxX
        self.canEncounter = canEncounter
    }

    fileprivate var isUsable: Bool {
        canEncounter && opaqueMinX.isFinite && opaqueMaxX.isFinite
    }

    fileprivate var center: Double {
        (opaqueMinX + opaqueMaxX) / 2
    }
}

/// Which two pets greet: the closest free pair whose visible areas do not overlap and are less than `maxGap`
/// points apart,
/// neither pet greeted in the last `petCooldown` seconds and the pair not in the last `pairCooldown`.
public struct EncounterRules: Sendable {
    public static let maxGap: Double = 24
    public static let petCooldown: TimeInterval = 60
    public static let pairCooldown: TimeInterval = 180

    /// Two ids in a fixed order, so a pair is the same whichever pet is named first.
    private struct Pair: Hashable, Sendable {
        let first: String
        let second: String

        init(_ a: String, _ b: String) {
            first = min(a, b)
            second = max(a, b)
        }
    }

    private var petGreeted: [String: TimeInterval] = [:]
    private var pairGreeted: [Pair: TimeInterval] = [:]

    public init() {}

    /// The closest eligible pair, left pet first, or nil. Does not record anything.
    public func pair(among pets: [EncounterCandidate], now: TimeInterval,
                     isUserAway: Bool) -> (left: String, right: String)? {
        guard !isUserAway else { return nil }
        let free = pets.filter { $0.isUsable && !isCooling($0.id, now: now) }
        var best: (left: EncounterCandidate, right: EncounterCandidate, gap: Double)?
        for (index, a) in free.enumerated() {
            for b in free[(index + 1)...] where a.id != b.id {
                let gap = max(a.opaqueMinX, b.opaqueMinX) - min(a.opaqueMaxX, b.opaqueMaxX)
                // Overlapping pets would greet standing on top of each other; they may greet once apart.
                guard gap >= 0, gap < Self.maxGap, !isCooling(Pair(a.id, b.id), now: now) else { continue }
                if let best, best.gap <= gap { continue }
                best = Self.leftFirst(a, b, gap: gap)
            }
        }
        return best.map { ($0.left.id, $0.right.id) }
    }

    /// Records that `a` and `b` greeted at `now`.
    public mutating func record(_ a: String, _ b: String, now: TimeInterval) {
        petGreeted[a] = now
        petGreeted[b] = now
        pairGreeted[Pair(a, b)] = now
    }

    /// Forgets pets that no longer exist.
    public mutating func keep(only ids: Set<String>) {
        petGreeted = petGreeted.filter { ids.contains($0.key) }
        pairGreeted = pairGreeted.filter { ids.contains($0.key.first) && ids.contains($0.key.second) }
    }

    private func isCooling(_ id: String, now: TimeInterval) -> Bool {
        guard let last = petGreeted[id] else { return false }
        return now - last < Self.petCooldown
    }

    private func isCooling(_ pair: Pair, now: TimeInterval) -> Bool {
        guard let last = pairGreeted[pair] else { return false }
        return now - last < Self.pairCooldown
    }

    /// The pet whose center is further left first; equal centers fall back to the id.
    private static func leftFirst(_ a: EncounterCandidate, _ b: EncounterCandidate,
                                  gap: Double) -> (left: EncounterCandidate, right: EncounterCandidate, gap: Double) {
        if a.center < b.center || (a.center == b.center && a.id < b.id) {
            return (a, b, gap)
        }
        return (b, a, gap)
    }
}

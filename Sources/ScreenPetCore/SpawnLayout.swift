/// Where newly shown pets start walking, so several pets do not start stacked on one spot.
public enum SpawnLayout {
    /// `count` centers spread evenly strictly inside `minX…maxX`: the range is cut into `count + 1`
    /// equal gaps. One pet starts in the middle. An empty or reversed range puts every pet in its middle;
    /// a non-finite range puts every pet at 0.
    public static func startPositions(count: Int, minX: Double, maxX: Double) -> [Double] {
        guard count > 0 else { return [] }
        guard minX.isFinite, maxX.isFinite else { return Array(repeating: 0, count: count) }
        guard maxX > minX else { return Array(repeating: (minX + maxX) / 2, count: count) }
        let gap = (maxX - minX) / Double(count + 1)
        return (1...count).map { minX + gap * Double($0) }
    }

    /// Start centers for `count` new pets while pets already walk at `occupied`: the even spread for
    /// every pet, new and running, and each new pet takes the free slot farthest from all pets placed so
    /// far (the leftmost on a tie). Running pets keep their own positions; non-finite ones are ignored.
    public static func positions(forNew count: Int, occupied: [Double], minX: Double, maxX: Double) -> [Double] {
        guard count > 0 else { return [] }
        var placed = occupied.filter(\.isFinite)
        var free = startPositions(count: placed.count + count, minX: minX, maxX: maxX)
        var chosen: [Double] = []
        for _ in 0..<count {
            guard let best = free.indices.max(by: { lhs, rhs in
                let left = distance(from: free[lhs], to: placed)
                let right = distance(from: free[rhs], to: placed)
                // `max(by:)` keeps the last of equal elements; ordering ties by index descending keeps the leftmost.
                return left == right ? lhs > rhs : left < right
            }) else { break }
            let x = free.remove(at: best)
            chosen.append(x)
            placed.append(x)
        }
        return chosen
    }

    /// Distance to the nearest of `others`; unbounded when there are none.
    private static func distance(from x: Double, to others: [Double]) -> Double {
        others.map { abs($0 - x) }.min() ?? .infinity
    }
}

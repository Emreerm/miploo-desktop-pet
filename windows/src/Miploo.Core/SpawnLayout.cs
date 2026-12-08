namespace Miploo.Core;

/// <summary>Where newly shown pets start walking, so several pets do not start stacked on one spot.
/// Positions are pet centres.</summary>
public static class SpawnLayout
{
    /// <summary><paramref name="count"/> centres spread evenly strictly inside minX…maxX: the range is cut
    /// into count + 1 equal gaps. One pet starts in the middle. An empty or reversed range puts every pet in
    /// its middle; a non-finite range puts every pet at 0.</summary>
    public static IReadOnlyList<double> StartPositions(int count, double minX, double maxX)
    {
        if (count <= 0)
        {
            return [];
        }
        if (!double.IsFinite(minX) || !double.IsFinite(maxX))
        {
            return Enumerable.Repeat(0.0, count).ToArray();
        }
        if (!(maxX > minX))
        {
            return Enumerable.Repeat((minX + maxX) / 2, count).ToArray();
        }
        var gap = (maxX - minX) / (count + 1.0);
        var result = new double[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = minX + gap * (i + 1);
        }
        return result;
    }

    /// <summary>Start centres for <paramref name="forNew"/> new pets while pets already walk at
    /// <paramref name="occupied"/>: the even spread for every pet, new and running, and each new pet takes the
    /// free slot farthest from all pets placed so far (the leftmost on a tie). Running pets keep their own
    /// positions; non-finite ones are ignored.</summary>
    public static IReadOnlyList<double> Positions(int forNew, IEnumerable<double> occupied, double minX, double maxX)
    {
        ArgumentNullException.ThrowIfNull(occupied);
        if (forNew <= 0)
        {
            return [];
        }
        var placed = occupied.Where(double.IsFinite).ToList();
        var free = StartPositions(placed.Count + forNew, minX, maxX).ToList();
        var chosen = new List<double>(forNew);
        for (var n = 0; n < forNew && free.Count > 0; n++)
        {
            // Swift uses max(by:) with ties ordered by index descending, which keeps the leftmost slot;
            // here a strictly greater distance replaces the best, so the first (leftmost) tie wins.
            var best = 0;
            var bestDistance = Distance(free[0], placed);
            for (var i = 1; i < free.Count; i++)
            {
                var d = Distance(free[i], placed);
                if (d > bestDistance)
                {
                    best = i;
                    bestDistance = d;
                }
            }
            var x = free[best];
            free.RemoveAt(best);
            chosen.Add(x);
            placed.Add(x);
        }
        return chosen;
    }

    /// <summary>Distance to the nearest of <paramref name="others"/>; unbounded when there are none.
    /// Swift <c>others.map { abs($0 - x) }.min() ?? .infinity</c>: <c>Sequence.min()</c> starts from the first
    /// element and replaces it only when a later one is smaller, so a NaN first distance stays NaN.</summary>
    private static double Distance(double x, List<double> others)
    {
        if (others.Count == 0)
        {
            return double.PositiveInfinity;
        }
        var nearest = Math.Abs(others[0] - x);
        for (var i = 1; i < others.Count; i++)
        {
            var d = Math.Abs(others[i] - x);
            if (d < nearest)
            {
                nearest = d;
            }
        }
        return nearest;
    }
}

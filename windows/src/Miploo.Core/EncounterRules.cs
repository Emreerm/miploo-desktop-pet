namespace Miploo.Core;

/// <summary>One pet as the encounter rule sees it: its visible pixels' horizontal span and whether it is free to
/// greet.</summary>
/// <param name="Id">The pet's id.</param>
/// <param name="OpaqueMinX">Left edge of the visible pixels, in points.</param>
/// <param name="OpaqueMaxX">Right edge of the visible pixels, in points.</param>
/// <param name="CanEncounter"><c>engine.CanEncounter</c> and shown and not dragging.</param>
public readonly record struct EncounterCandidate(string Id, double OpaqueMinX, double OpaqueMaxX, bool CanEncounter)
{
    internal bool IsUsable => CanEncounter && double.IsFinite(OpaqueMinX) && double.IsFinite(OpaqueMaxX);

    internal double Center => (OpaqueMinX + OpaqueMaxX) / 2;
}

/// <summary>Which two pets greet: the closest free pair whose visible areas do not overlap and are less than
/// <see cref="MaxGap"/> points apart, neither pet greeted in the last <see cref="PetCooldown"/> seconds and the pair
/// not in the last <see cref="PairCooldown"/>. A mutable Swift struct, so a class here. Ids compare ordinally (Swift
/// <c>String &lt;</c> agrees for the ASCII <c>pet-xxxxxxxx</c> ids).</summary>
public sealed class EncounterRules
{
    public const double MaxGap = 24;
    public const double PetCooldown = 60;
    public const double PairCooldown = 180;

    private readonly Dictionary<string, double> _petGreeted = new(StringComparer.Ordinal);
    private readonly Dictionary<(string First, string Second), double> _pairGreeted = [];

    /// <summary>The closest eligible pair, left pet first, or null. Does not record anything.</summary>
    public (string Left, string Right)? Pair(IReadOnlyList<EncounterCandidate> pets, double now, bool isUserAway)
    {
        ArgumentNullException.ThrowIfNull(pets);
        if (isUserAway)
        {
            return null;
        }
        var free = pets.Where(pet => pet.IsUsable && !IsCooling(pet.Id, now)).ToList();
        (EncounterCandidate Left, EncounterCandidate Right, double Gap)? best = null;
        for (var index = 0; index < free.Count; index++)
        {
            var a = free[index];
            for (var other = index + 1; other < free.Count; other++)
            {
                var b = free[other];
                if (string.Equals(a.Id, b.Id, StringComparison.Ordinal))
                {
                    continue;
                }
                var gap = SwiftMath.Max(a.OpaqueMinX, b.OpaqueMinX) - SwiftMath.Min(a.OpaqueMaxX, b.OpaqueMaxX);
                // Overlapping pets would greet standing on top of each other; they may greet once apart.
                if (!(gap >= 0) || !(gap < MaxGap) || IsCooling(PairKey(a.Id, b.Id), now))
                {
                    continue;
                }
                if (best is { } current && current.Gap <= gap)
                {
                    continue;
                }
                best = LeftFirst(a, b, gap);
            }
        }
        return best is { } found ? (found.Left.Id, found.Right.Id) : null;
    }

    /// <summary>Records that <paramref name="a"/> and <paramref name="b"/> greeted at <paramref name="now"/>.</summary>
    public void Record(string a, string b, double now)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        _petGreeted[a] = now;
        _petGreeted[b] = now;
        _pairGreeted[PairKey(a, b)] = now;
    }

    /// <summary>Forgets pets that no longer exist.</summary>
    public void Keep(IReadOnlySet<string> only)
    {
        ArgumentNullException.ThrowIfNull(only);
        foreach (var id in _petGreeted.Keys.Where(id => !only.Contains(id)).ToList())
        {
            _petGreeted.Remove(id);
        }
        foreach (var pair in _pairGreeted.Keys.Where(pair => !only.Contains(pair.First) || !only.Contains(pair.Second)).ToList())
        {
            _pairGreeted.Remove(pair);
        }
    }

    /// <summary>Two ids in a fixed order, so a pair is the same whichever pet is named first.</summary>
    private static (string First, string Second) PairKey(string a, string b) =>
        string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);

    private bool IsCooling(string id, double now) =>
        _petGreeted.TryGetValue(id, out var last) && now - last < PetCooldown;

    private bool IsCooling((string First, string Second) pair, double now) =>
        _pairGreeted.TryGetValue(pair, out var last) && now - last < PairCooldown;

    /// <summary>The pet whose center is further left first; equal centers fall back to the id.</summary>
    private static (EncounterCandidate Left, EncounterCandidate Right, double Gap) LeftFirst(
        EncounterCandidate a, EncounterCandidate b, double gap)
    {
        if (a.Center < b.Center || (a.Center == b.Center && string.CompareOrdinal(a.Id, b.Id) < 0))
        {
            return (a, b, gap);
        }
        return (b, a, gap);
    }
}

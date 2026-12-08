using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>A pet as the coordinator last applied it, in the index order of that time.</summary>
/// <param name="Fingerprint">Of <c>pet.json</c>, taken BEFORE the pet was loaded (Swift <c>attempted</c>,
/// PetController.swift:102-103, so a write racing the load shows as a change); null when the pet was not loaded
/// (hidden), so there is nothing to compare.</param>
public sealed record KnownPet(string Id, string Name, bool Hidden, PetFingerprint? Fingerprint);

/// <summary>A pet as the library lists it now.</summary>
/// <param name="Fingerprint"><see cref="PetStore.Fingerprint"/> now; null when not taken (a pet that is not
/// loaded need not be looked at).</param>
public sealed record CurrentPet(PetRecord Record, PetFingerprint? Fingerprint);

/// <summary>A pet's own <c>hidden</c> flag changed to <paramref name="Hidden"/>.</summary>
public sealed record HiddenChange(string Id, bool Hidden);

/// <summary>A pet's name changed to <paramref name="Name"/>.</summary>
public sealed record PetRename(string Id, string Name);

/// <summary>What changed in the library between the pets the coordinator applied and the library's records now
/// (the pure part of Swift <c>PetCoordinator.reload</c>, PetCoordinator.swift:92-143). Ids compare exactly
/// (ordinal); a repeated id counts once, at its first place (PetCoordinator.swift:110). The global
/// <c>isHidden</c> setting is not part of it: that goes through the visibility path.</summary>
/// <param name="Added">Records not known before, in index order (hidden or not).</param>
/// <param name="Removed">Ids no longer listed, in their former order.</param>
/// <param name="Changed">Ids listed on both sides whose <c>pet.json</c> fingerprint differs (both fingerprints
/// present): reload the pet in place (Swift <c>reloadIfChanged</c>).</param>
/// <param name="HiddenChanged">Ids on both sides whose own <c>hidden</c> flag changed, with the new flag.</param>
/// <param name="Renamed">Ids on both sides whose name changed, with the new name (speech uses names).</param>
/// <param name="Reordered">The pets on both sides are in another relative order now.</param>
/// <param name="Order">Every id now, in index order (the order to lay out new pets and to keep).</param>
public sealed record LibraryDiff(
    IReadOnlyList<PetRecord> Added,
    IReadOnlyList<string> Removed,
    IReadOnlyList<string> Changed,
    IReadOnlyList<HiddenChange> HiddenChanged,
    IReadOnlyList<PetRename> Renamed,
    bool Reordered,
    IReadOnlyList<string> Order)
{
    /// <summary>Nothing to apply.</summary>
    public bool IsEmpty =>
        Added.Count == 0 && Removed.Count == 0 && Changed.Count == 0 && HiddenChanged.Count == 0
        && Renamed.Count == 0 && !Reordered;

    public static LibraryDiff Between(IReadOnlyList<KnownPet> known, IReadOnlyList<CurrentPet> current)
    {
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(current);
        var before = FirstById(known, pet => pet.Id);
        var now = FirstById(current, pet => pet.Record.Id);

        var added = now.Values.Where(pet => !before.ContainsKey(pet.Record.Id)).Select(pet => pet.Record).ToList();
        var removed = before.Keys.Where(id => !now.ContainsKey(id)).ToList();
        var changed = new List<string>();
        var hidden = new List<HiddenChange>();
        var renamed = new List<PetRename>();
        foreach (var (id, pet) in now)
        {
            if (!before.TryGetValue(id, out var old))
            {
                continue;
            }
            if (old.Fingerprint is { } then && pet.Fingerprint is { } fresh && fresh.Changed(then))
            {
                changed.Add(id);
            }
            if (old.Hidden != pet.Record.Hidden)
            {
                hidden.Add(new HiddenChange(id, pet.Record.Hidden));
            }
            if (!string.Equals(old.Name, pet.Record.Name, StringComparison.Ordinal))
            {
                renamed.Add(new PetRename(id, pet.Record.Name));
            }
        }
        var keptBefore = before.Keys.Where(now.ContainsKey);
        var keptNow = now.Keys.Where(before.ContainsKey);
        var reordered = !keptBefore.SequenceEqual(keptNow, StringComparer.Ordinal);
        return new LibraryDiff(added, removed, changed, hidden, renamed, reordered, [.. now.Keys]);
    }

    /// <summary>Insertion-ordered: the first occurrence of each id, in list order.</summary>
    private static OrderedDictionary<string, T> FirstById<T>(IReadOnlyList<T> items, Func<T, string> id)
    {
        var result = new OrderedDictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            result.TryAdd(id(item), item);
        }
        return result;
    }

    public bool Equals(LibraryDiff? other) =>
        other is not null
        && Added.SequenceEqual(other.Added)
        && Removed.SequenceEqual(other.Removed, StringComparer.Ordinal)
        && Changed.SequenceEqual(other.Changed, StringComparer.Ordinal)
        && HiddenChanged.SequenceEqual(other.HiddenChanged)
        && Renamed.SequenceEqual(other.Renamed)
        && Reordered == other.Reordered
        && Order.SequenceEqual(other.Order, StringComparer.Ordinal);

    public override int GetHashCode() =>
        HashCode.Combine(Added.Count, Removed.Count, Changed.Count, HiddenChanged.Count, Renamed.Count, Reordered, Order.Count);
}

namespace Miploo.Core;

/// <summary>Which pet the import window works on, and whether another can be added. The window only presents these
/// answers; it does not restate them.</summary>
public static class PetSelection
{
    /// <summary>What led the window to find how many pets are left.</summary>
    public enum Occasion
    {
        WindowOpened,
        LastPetDeletedInWindow,
        OutsideChange,
    }

    /// <summary><paramref name="preferred"/> while the library still lists it (hidden pets included), otherwise the
    /// default pet (the first in the index); null when there are no pets.</summary>
    public static string? Resolve(string? preferred, IReadOnlyList<PetRecord> pets)
    {
        ArgumentNullException.ThrowIfNull(pets);
        if (preferred is not null && pets.Any(pet => pet.Id == preferred))
        {
            return preferred;
        }
        return pets.Count > 0 ? pets[0].Id : null;
    }

    /// <summary>True when <paramref name="selected"/> was being worked on and the library no longer lists it, so its
    /// unsaved work must be dropped rather than saved into another pet.</summary>
    public static bool WasRemoved(string? selected, IReadOnlyList<PetRecord> now)
    {
        ArgumentNullException.ThrowIfNull(now);
        return selected is not null && !now.Any(pet => pet.Id == selected);
    }

    /// <summary>The pet to select once <paramref name="removed"/> is deleted from the window: the one that followed
    /// it, or the default pet when it was last in line; null when no other pet is left. <paramref name="before"/> is
    /// the list that still holds it.</summary>
    public static string? AfterRemoving(string removed, IReadOnlyList<PetRecord> before)
    {
        ArgumentNullException.ThrowIfNull(before);
        var index = before.Select(pet => pet.Id).ToList().IndexOf(removed);
        if (index >= 0 && index + 1 < before.Count)
        {
            return before[index + 1].Id;
        }
        return before.FirstOrDefault(pet => pet.Id != removed)?.Id;
    }

    /// <summary>The line that says why the library cannot be read: written by a newer version, locked (in use,
    /// timed out or not openable), or unreadable.</summary>
    public static L10n.Key LibraryProblemKey(Exception error) => error switch
    {
        PetLibraryException { Error.Kind: PetLibraryErrorKind.UnsupportedVersion } => L10n.Key.PetLibraryNewer,
        FileLockException => L10n.Key.PetLibraryLocked,
        _ => L10n.Key.PetLibraryUnreadable,
    };

    /// <summary>The window creates an empty "Pet 1" only when it opens with none or when the user deleted the last pet
    /// in it. An outside change that empties the library leaves the window empty, with New Pet.</summary>
    public static bool CreatesFirstPet(Occasion after, int petsLeft) => petsLeft == 0 && after != Occasion.OutsideChange;

    /// <summary>Whether "New Pet" may add one more. Pets adopted from disk can push <paramref name="count"/> past the
    /// limit.</summary>
    public static bool CanAdd(int count) => count < PetLibrary.MaximumPets;
}

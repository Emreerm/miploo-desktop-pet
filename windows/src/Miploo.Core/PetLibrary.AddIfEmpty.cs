namespace Miploo.Core;

public sealed partial class PetLibrary
{
    /// <summary>Adds a pet named <paramref name="name"/> only when the library, after repair, has no pet at all; the
    /// check and the add are one locked index update, so a pet added meanwhile by another window is never joined by
    /// this one. Returns null, writing nothing, when the library has a pet.</summary>
    /// <remarks><paramref name="filling"/>, when given, writes the pet's files into an empty <see cref="PetStore"/> in
    /// a staging folder beside the index. The folder is then moved into place and only after that is the pet listed,
    /// so a listed pet is complete. If <paramref name="filling"/> throws, the staging folder is removed and nothing is
    /// added. If the process ends between the move and the listing, the next read adopts the complete folder as an
    /// ordinary pet ("Pet N"); a staging folder left by a crash is removed by the next change.
    /// <para><paramref name="filling"/> must be synchronous, as the body of <see cref="Writing{T}"/>: the store stops
    /// writing when it returns. An async lambda binds here as <c>async void</c>; it is detected when it returns and
    /// throws <see cref="InvalidOperationException"/>, and nothing is added. Blocks like every locked call (see the
    /// class remarks).</para></remarks>
    /// <exception cref="PetLibraryException"><c>InvalidName</c> for a name <see cref="PetName.Problem"/> refuses
    /// (checked only when the library is empty); <c>UnsupportedVersion</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null and the library is empty.</exception>
    /// <exception cref="InvalidOperationException">This thread already holds this library's lock; or
    /// <paramref name="filling"/> was async.</exception>
    /// <exception cref="FileLockException"><c>TimedOut</c>: another holder kept the lock past the lock timeout (busy);
    /// <c>OpenFailed</c>: <c>pets.lock</c> cannot be opened or created.</exception>
    /// <exception cref="IOException">From the index, from moving the staging folder into place, or from
    /// <paramref name="filling"/>'s store calls.</exception>
    /// <exception cref="UnauthorizedAccessException">From the same places.</exception>
    /// <exception cref="Exception">Whatever else <paramref name="filling"/> throws, unchanged (nothing is
    /// added).</exception>
    public PetRecord? AddPetIfEmpty(string name, Action<PetStore>? filling = null) =>
        WithLockedIndex<PetRecord?>(records =>
        {
            if (records.Count > 0)
            {
                return null;
            }
            if (PetName.Problem(name, []) is { } problem)
            {
                throw new PetLibraryException(PetLibraryError.InvalidName(problem));
            }
            var record = new PetRecord(NewId(records), PetName.Normalized(name), Hidden: false);
            if (filling is not null)
            {
                Place(record.Id, filling);
            }
            records.Add(record);
            return record;
        }).Value;

    /// <summary>As <see cref="AddPetIfEmpty"/> for several pets at once (development: <c>--demo-pets</c>): when the
    /// library has no pet, adds one pet per name of <paramref name="names"/>, in that order, each filled by
    /// <paramref name="filling"/> in its own staging folder, all in one locked index update and listed only after
    /// every folder is in place. Returns the new records, or an empty list, writing nothing, when the library has a
    /// pet. If a filling or a move fails, the folders already moved are removed and nothing is listed; if the
    /// process ends before the listing, the next read adopts the complete folders as ordinary pets ("Pet N").</summary>
    /// <exception cref="PetLibraryException"><c>InvalidName</c> when a name is refused by <see cref="PetName.Problem"/>
    /// against the names before it; <c>LimitReached</c> for more than <see cref="MaximumPets"/> names;
    /// <c>UnsupportedVersion</c>.</exception>
    /// <exception cref="Exception">As <see cref="AddPetIfEmpty"/>.</exception>
    public IReadOnlyList<PetRecord> AddPetsIfEmpty(IReadOnlyList<string> names, Action<PetStore> filling)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(filling);
        return WithLockedIndex<IReadOnlyList<PetRecord>>(records =>
        {
            if (records.Count > 0)
            {
                return [];
            }
            if (names.Count > MaximumPets)
            {
                throw new PetLibraryException(PetLibraryError.LimitReached(MaximumPets));
            }
            var added = new List<PetRecord>(names.Count);
            foreach (var name in names)
            {
                if (PetName.Problem(name, added.Select(record => record.Name).ToList()) is { } problem)
                {
                    throw new PetLibraryException(PetLibraryError.InvalidName(problem));
                }
                added.Add(new PetRecord(NewId([.. records, .. added]), PetName.Normalized(name), Hidden: false));
            }
            var placed = new List<string>(added.Count);
            try
            {
                foreach (var record in added)
                {
                    Place(record.Id, filling);
                    placed.Add(record.Id);
                }
            }
            catch
            {
                foreach (var id in placed)
                {
                    PetFolder.TryDeleteDirectory(FolderOf(id), retry: true);
                }
                throw;
            }
            records.AddRange(added);
            return added;
        }).Value;
    }

    /// <summary>Fills a staging folder and moves it to the pet's folder (never over an existing one); on any failure
    /// the staging folder is removed.</summary>
    private void Place(string id, Action<PetStore> filling)
    {
        var staging = Path.Combine(Root, $"{AddingPrefix}{Guid.NewGuid():D}");
        try
        {
            using (var hold = new LibraryLockHold())
            {
                var store = new PetStore(staging, PetStoreAccess.LibraryLock, _storeSignal, faults: null, hold);
                RunSynchronousBody(() =>
                {
                    filling(store);
                    return true;
                }, nameof(AddPetIfEmpty));
            }
            Directory.CreateDirectory(PetsFolder);
            var destination = FolderOf(id);
            IoErrors.Retrying(() => Directory.Move(staging, destination));
        }
        catch
        {
            PetFolder.TryDeleteDirectory(staging, retry: true);
            throw;
        }
    }
}

namespace Miploo.Core;

/// <summary>Several pet folders and their index: <c>&lt;root&gt;/pets.json</c>, <c>&lt;root&gt;/pets/&lt;id&gt;/</c> (each a
/// <see cref="PetStore"/> root), <c>&lt;root&gt;/pets.lock</c>.</summary>
/// <remarks>
/// <para>Every read adopts unindexed folders that have a <c>pet.json</c> (a lost index loses no pet), drops entries
/// whose id is unsafe or repeated (keeping a <c>pets.json.corrupt-&lt;ms&gt;</c> copy of the original) and sets aside an
/// index that does not decode. An index of a newer version throws <see cref="PetLibraryErrorKind.UnsupportedVersion"/>
/// and is never rewritten. A clean read takes no lock and writes nothing.</para>
/// <para>Every change happens under <see cref="FileLock"/> on <c>pets.lock</c>: lock, re-read, change, durable
/// atomic write, unlock, then <see cref="IChangeSignal.Post"/>. Waiting for the lock gives up after the lock timeout
/// with <see cref="FileLockError.TimedOut"/>. <see cref="Writing{T}"/> runs the caller's store writes under the same
/// lock; every store write must go through it (see <see cref="PetRecovery"/>), so <see cref="Store"/> hands out a
/// read-only store and the store given to <see cref="Writing{T}"/> stops writing when the call returns.</para>
/// <para>A signal that throws never fails a change that was written: the exception goes to
/// <see cref="SignalFailed"/> and the call returns (or throws) as it would have without it.</para>
/// <para>Re-entrancy: a locked call made by a thread that already holds this library's lock (for example
/// <see cref="AddPet"/> inside a <see cref="Writing{T}"/> body) throws <see cref="InvalidOperationException"/> at once.
/// Swift's <c>flock</c> would wait for itself until the timeout; allowing it would let the inner change be lost when
/// the outer one writes its own copy of the index. A clean <see cref="Pets"/> read needs no lock and works there.
/// The check is per thread: a body that waits for another thread making a locked call times out instead.</para>
/// <para>One process per library root. Reads (<see cref="Pets"/> and every <see cref="PetStore"/> load) run crash
/// recovery on disk without taking the lock, and recovery tells a live save from a dead one only by the claims this
/// process keeps in memory (<see cref="PetRecovery"/>). A second process on the same root has none of them: its reads
/// can roll the first process's save back or forward in the middle of the folder swap, and its locked writers treat
/// that save as dead whatever its date. The lock serialises writers, not readers, so it cannot prevent this, and the
/// core does not enforce the rule. The Windows app enforces it: before its first call on a library it takes a named
/// mutex keyed by the normalised library root (the same name for every build of the app), always, never skipped
/// because of an environment variable (<see cref="SingleInstanceRule"/> is not that mechanism). A second copy started
/// for verification must use a different root. Several instances on one root inside one process are fine: the claims
/// are per process.</para>
/// <para>Threads. Thread-safe: every field is immutable, the lock is taken per call and the re-entrancy check is per
/// thread, so any method may be called from any thread, and several instances on one root may be used at once.
/// Every method except <see cref="Store"/> and <see cref="Root"/> can block: on disk I/O, on the Windows retry pauses
/// of a file move or delete (up to 1.91 s per operation), and on the lock for up to the lock timeout whenever it
/// changes something, including a read that finds something to repair (an unindexed pet folder, a corrupt index).
/// Call them off the UI thread; the tray menu's <see cref="Pets"/> included. <see cref="IChangeSignal.Post"/> and
/// <see cref="SignalFailed"/> run on the thread that made the change, so the app marshals them to the UI thread
/// itself.</para>
/// <para>Errors. Every public method lets file-system errors through unwrapped: <see cref="IOException"/> and
/// <see cref="UnauthorizedAccessException"/>, which is not an <see cref="IOException"/> (access denied, Controlled
/// Folder Access, a read-only file). Callers should catch <see cref="Exception"/> and map it:
/// <see cref="FileLockException"/> with <see cref="FileLockError.TimedOut"/> means the library is busy,
/// <see cref="PetLibraryException"/> with <see cref="PetLibraryErrorKind.UnknownPet"/> means the pet is gone, anything
/// else means the operation failed. No <c>JsonException</c> escapes: an undecodable index is repaired, an
/// undecodable manifest is <see cref="PetStoreErrorKind.CorruptManifest"/>.</para>
/// <para>Not ported: the legacy <c>&lt;root&gt;/pet</c> migration and the tombstone file (no pre-library data exists
/// on Windows), and <c>defaultRoot</c> (the app chooses the folder).</para>
/// </remarks>
public sealed partial class PetLibrary
{
    public const int MaximumPets = 5;

    private const int CurrentVersion = 1;
    private const string IndexName = "pets.json";
    private const string IndexTempPrefix = "." + IndexName + "-";
    private const string CorruptPrefix = IndexName + ".corrupt-";
    private const string AddingPrefix = ".adding-";

    /// <summary>Windows device names: a folder cannot carry them (with or without an extension).</summary>
    private static readonly HashSet<string> DeviceNames = new(StringComparer.Ordinal)
    {
        "con", "prn", "aux", "nul",
        "com0", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt0", "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
    };

    /// <summary>Lock files this thread holds through some library (full paths).</summary>
    [ThreadStatic]
    private static HashSet<string>? t_heldLocks;

    private readonly IRecycleBin _recycleBin;
    private readonly IChangeSignal _signal;
    private readonly IChangeSignal _storeSignal;
    private readonly TimeSpan _lockTimeout;
    private readonly IPetLibraryFaults? _faults;

    /// <param name="root">The library folder; created by the first change, not by reads.</param>
    /// <param name="recycleBin">Moves a removed pet's folder out of the library.</param>
    /// <param name="signal">Posted after each successful index write, once the lock is released; also given to every
    /// store this library hands out.</param>
    /// <param name="lockTimeout">How long a call waits for another holder of the lock.</param>
    public PetLibrary(string root, IRecycleBin recycleBin, IChangeSignal signal, TimeSpan lockTimeout)
        : this(root, recycleBin, signal, lockTimeout, faults: null)
    {
    }

    internal PetLibrary(string root, IRecycleBin recycleBin, IChangeSignal signal, TimeSpan lockTimeout,
                        IPetLibraryFaults? faults)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(recycleBin);
        ArgumentNullException.ThrowIfNull(signal);
        Root = Path.GetFullPath(root);
        _recycleBin = recycleBin;
        _signal = signal;
        _storeSignal = new GuardedSignal(this);
        _lockTimeout = lockTimeout;
        _faults = faults;
    }

    /// <summary>Diagnostic hook: receives an exception thrown by the change signal after a change was committed
    /// (by this library or by <see cref="PetStore.PostChanged"/> of a store it handed out). The exception is never
    /// rethrown, since the change is on disk and a caller that retried could repeat it (add a second pet). Null
    /// ignores it. The hook runs on the thread that made the change; an exception from the hook is ignored too.</summary>
    public Action<Exception>? SignalFailed { get; init; }

    public string Root { get; }

    internal string PetsFolder => Path.Combine(Root, "pets");

    private string IndexPath => Path.Combine(Root, IndexName);

    private string LockPath => Path.Combine(Root, "pets.lock");

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>The index in order, after repair. Never creates a pet; a clean read writes nothing and takes no
    /// lock. A read that finds something to repair takes the lock and writes the repaired index, so it can wait for
    /// up to the lock timeout.</summary>
    /// <exception cref="PetLibraryException"><c>UnsupportedVersion</c>: the index was written by a newer version.</exception>
    /// <exception cref="IOException">Reading <c>pets.json</c> or listing <c>pets/</c> failed, or a repair failed to
    /// write.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the index or <c>pets/</c> was denied.</exception>
    /// <exception cref="FileLockException">Only when the read needs a repair (which takes the lock): <c>TimedOut</c>
    /// or <c>OpenFailed</c>.</exception>
    /// <exception cref="InvalidOperationException">Only when the read needs a repair and this thread already holds this
    /// library's lock.</exception>
    public IReadOnlyList<PetRecord> Pets()
    {
        var index = ReadIndex();
        if (index.State == IndexState.Valid && !NeedsRepair(index.Records))
        {
            return index.Records;
        }
        if (index.State == IndexState.Missing && !NeedsRepair([]))
        {
            return [];
        }
        return WithLockedIndex(_ => true).Records;
    }

    /// <summary>The store of pet <paramref name="id"/> for reading; <see cref="PetStore.PostChanged"/> posts this
    /// library's signal. It takes no lock and is read-only (<see cref="PetStore.IsReadOnly"/>): its write methods throw
    /// <see cref="InvalidOperationException"/>. Write through <see cref="Writing{T}"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not a safe folder name.</exception>
    public PetStore Store(string id) => new(FolderOf(id), PetStoreAccess.ReadOnly, _storeSignal);

    /// <summary>The pet <paramref name="name"/> refers to by <see cref="PetName.Match"/>: the exact name first,
    /// otherwise the one pet whose name matches ignoring case.</summary>
    /// <exception cref="PetLibraryException"><c>AmbiguousName</c> when several match ignoring case and none exactly;
    /// <c>UnsupportedVersion</c> as <see cref="Pets"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="IOException">As <see cref="Pets"/>.</exception>
    /// <exception cref="UnauthorizedAccessException">As <see cref="Pets"/>.</exception>
    /// <exception cref="FileLockException">As <see cref="Pets"/>.</exception>
    /// <exception cref="InvalidOperationException">As <see cref="Pets"/>.</exception>
    public PetRecord? PetNamed(string name)
    {
        var records = Pets();
        var match = PetName.Match(name, records.Select(record => record.Name).ToList());
        return match.Kind switch
        {
            PetNameMatchKind.None => null,
            PetNameMatchKind.One => records[match.Index],
            _ => throw new PetLibraryException(PetLibraryError.AmbiguousName(match.Indices.Select(i => records[i].Name).ToList())),
        };
    }

    /// <summary>The first pet in the index. With <paramref name="createIfNone"/>, an empty library gets an empty
    /// "Pet 1".</summary>
    /// <exception cref="PetLibraryException"><c>UnsupportedVersion</c>: the index was written by a newer version.</exception>
    /// <exception cref="IOException">Reading <c>pets.json</c> or listing <c>pets/</c> failed, or a repair failed to
    /// write.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the index or <c>pets/</c> was denied.</exception>
    /// <exception cref="FileLockException">When the read needs a repair, or a pet is created: <c>TimedOut</c>
    /// or <c>OpenFailed</c>.</exception>
    /// <exception cref="InvalidOperationException">When the lock is needed and this thread already holds this
    /// library's lock.</exception>
    public PetRecord? DefaultPet(bool createIfNone)
    {
        if (Pets() is [var first, ..])
        {
            return first;
        }
        if (!createIfNone)
        {
            return null;
        }
        return WithLockedIndex(records =>
        {
            if (records.Count == 0)
            {
                records.Add(new PetRecord(NewId(records), PetName.FirstFree([]), Hidden: false));
            }
            return records[0];
        }).Value;
    }

    /// <summary>Adds an empty pet (no folder yet). Null takes the first free "Pet N".</summary>
    /// <exception cref="PetLibraryException"><c>LimitReached</c> at <see cref="MaximumPets"/> pets;
    /// <c>InvalidName</c> for a name <see cref="PetName.Problem"/> refuses; <c>UnsupportedVersion</c>.</exception>
    /// <exception cref="FileLockException"><c>TimedOut</c>: another holder kept the lock past the lock timeout (busy);
    /// <c>OpenFailed</c>: <c>pets.lock</c> cannot be opened or created.</exception>
    /// <exception cref="InvalidOperationException">This thread already holds this library's lock (a locked call
    /// inside <see cref="Writing{T}"/> or an <see cref="AddPetIfEmpty"/> filling).</exception>
    /// <exception cref="IOException">Creating the root, reading, writing or replacing <c>pets.json</c>, or listing
    /// <c>pets/</c> failed (disk full, a sharing violation that outlasted the retries).</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the root, the index or <c>pets/</c> was denied.</exception>
    public PetRecord AddPet(string? name) => WithLockedIndex(records =>
    {
        if (records.Count >= MaximumPets)
        {
            throw new PetLibraryException(PetLibraryError.LimitReached(MaximumPets));
        }
        var names = records.Select(record => record.Name).ToList();
        string finalName;
        if (name is not null)
        {
            if (PetName.Problem(name, names) is { } problem)
            {
                throw new PetLibraryException(PetLibraryError.InvalidName(problem));
            }
            finalName = PetName.Normalized(name);
        }
        else
        {
            finalName = PetName.FirstFree(names);
        }
        var record = new PetRecord(NewId(records), finalName, Hidden: false);
        records.Add(record);
        return record;
    }).Value;

    /// <summary>Renames pet <paramref name="id"/> to <paramref name="name"/>, normalised.</summary>
    /// <exception cref="PetLibraryException"><c>UnknownPet</c> when the index does not list <paramref name="id"/>;
    /// <c>InvalidName</c> for a name <see cref="PetName.Problem"/> refuses; <c>UnsupportedVersion</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="name"/> is null.</exception>
    /// <exception cref="FileLockException"><c>TimedOut</c>: another holder kept the lock past the lock timeout (busy);
    /// <c>OpenFailed</c>: <c>pets.lock</c> cannot be opened or created.</exception>
    /// <exception cref="InvalidOperationException">This thread already holds this library's lock (a locked call
    /// inside <see cref="Writing{T}"/> or an <see cref="AddPetIfEmpty"/> filling).</exception>
    /// <exception cref="IOException">Creating the root, reading, writing or replacing <c>pets.json</c>, or listing
    /// <c>pets/</c> failed (disk full, a sharing violation that outlasted the retries).</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the root, the index or <c>pets/</c> was denied.</exception>
    public void Rename(string id, string name) => WithLockedIndex(records =>
    {
        var index = Position(id, records);
        var others = records.Where((_, i) => i != index).Select(record => record.Name).ToList();
        if (PetName.Problem(name, others) is { } problem)
        {
            throw new PetLibraryException(PetLibraryError.InvalidName(problem));
        }
        records[index] = records[index] with { Name = PetName.Normalized(name) };
        return true;
    });

    /// <summary>Hides or shows pet <paramref name="id"/>.</summary>
    /// <exception cref="PetLibraryException"><c>UnknownPet</c> when the index does not list <paramref name="id"/>;
    /// <c>UnsupportedVersion</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    /// <exception cref="FileLockException"><c>TimedOut</c>: another holder kept the lock past the lock timeout (busy);
    /// <c>OpenFailed</c>: <c>pets.lock</c> cannot be opened or created.</exception>
    /// <exception cref="InvalidOperationException">This thread already holds this library's lock (a locked call
    /// inside <see cref="Writing{T}"/> or an <see cref="AddPetIfEmpty"/> filling).</exception>
    /// <exception cref="IOException">Creating the root, reading, writing or replacing <c>pets.json</c>, or listing
    /// <c>pets/</c> failed (disk full, a sharing violation that outlasted the retries).</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the root, the index or <c>pets/</c> was denied.</exception>
    public void SetHidden(bool hidden, string id) => WithLockedIndex(records =>
    {
        var index = Position(id, records);
        records[index] = records[index] with { Hidden = hidden };
        return true;
    });

    /// <summary>Moves the pet's folder to the recycle bin, then drops its record. A pet without a folder just loses
    /// its record.</summary>
    /// <exception cref="PetLibraryException"><c>TrashFailed</c> when the recycle bin throws (its exception is the inner
    /// exception); <c>UnknownPet</c> when the index does not list <paramref name="id"/>; <c>UnsupportedVersion</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    /// <exception cref="FileLockException"><c>TimedOut</c>: another holder kept the lock past the lock timeout (busy);
    /// <c>OpenFailed</c>: <c>pets.lock</c> cannot be opened or created.</exception>
    /// <exception cref="InvalidOperationException">This thread already holds this library's lock (a locked call
    /// inside <see cref="Writing{T}"/> or an <see cref="AddPetIfEmpty"/> filling).</exception>
    /// <exception cref="IOException">Creating the root, reading, writing or replacing <c>pets.json</c>, or listing
    /// <c>pets/</c> failed (disk full, a sharing violation that outlasted the retries).</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the root, the index or <c>pets/</c> was denied.</exception>
    public void Remove(string id) => WithLockedIndex(records =>
    {
        var index = Position(id, records);
        var folder = FolderOf(id);
        if (Path.Exists(folder))
        {
            try
            {
                _recycleBin.MoveToRecycleBin(folder);
            }
            catch (Exception error)
            {
                throw new PetLibraryException(PetLibraryError.TrashFailed, error);
            }
        }
        records.RemoveAt(index);
        return true;
    });

    /// <summary>Runs <paramref name="body"/> on the pet's store while holding the library lock, right after checking
    /// that the index still lists the pet. When it does not (removed by another window or the menu), throws
    /// <c>UnknownPet</c> and runs nothing, so a save never recreates a removed pet or lands in another one. The store
    /// counts as a lock holder (see <see cref="PetRecovery"/>) only until this call returns; kept past it, it is
    /// read-only (its write methods throw <see cref="InvalidOperationException"/>).</summary>
    /// <remarks><paramref name="body"/> must be synchronous. The lock is released when <paramref name="body"/>
    /// returns, so an async body would go on writing after its first <c>await</c> without it. Encode first, off the
    /// lock (<see cref="PetStore.Encode"/>, <see cref="GridImporter.Prepare"/>), then write inside this call. An async
    /// body throws <see cref="InvalidOperationException"/> as soon as it returns to this call: one that returns a
    /// <see cref="Task"/> or <see cref="ValueTask"/> (an async lambda binds here with <c>T = Task</c>), and an
    /// <c>async void</c> one (detected through a <see cref="SynchronizationContext"/> installed on the calling thread
    /// while <paramref name="body"/> runs; the previous one is put back afterwards). The rest of such a body still
    /// runs later, on the thread pool, where the store's writes throw. Blocks (see the class remarks): run it off the
    /// UI thread.</remarks>
    /// <exception cref="PetLibraryException"><c>UnknownPet</c> when the index no longer lists <paramref name="id"/>
    /// (<paramref name="body"/> does not run); <c>UnsupportedVersion</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="body"/> is null.</exception>
    /// <exception cref="InvalidOperationException">This thread already holds this library's lock; or
    /// <paramref name="body"/> was async.</exception>
    /// <exception cref="FileLockException"><c>TimedOut</c>: another holder kept the lock past the lock timeout (busy);
    /// <c>OpenFailed</c>: <c>pets.lock</c> cannot be opened or created.</exception>
    /// <exception cref="IOException">From the index, or from <paramref name="body"/>'s store calls (see
    /// <see cref="PetStore"/>).</exception>
    /// <exception cref="UnauthorizedAccessException">From the index, or from <paramref name="body"/>'s store
    /// calls.</exception>
    /// <exception cref="Exception">Whatever else <paramref name="body"/> throws, unchanged: with
    /// <see cref="PetStore"/> writes that is <see cref="PetStoreException"/> and <see cref="ImageError"/>.</exception>
    public T Writing<T>(string id, Func<PetStore, T> body)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(body);
        return WithLockedIndex(records =>
        {
            Position(id, records);
            using var hold = new LibraryLockHold();
            var store = new PetStore(FolderOf(id), PetStoreAccess.LibraryLock, _storeSignal, faults: null, hold);
            return RunSynchronousBody(() => body(store), nameof(Writing));
        }).Value;
    }

    /// <inheritdoc cref="Writing{T}"/>
    public void Writing(string id, Action<PetStore> body)
    {
        ArgumentNullException.ThrowIfNull(body);
        Writing(id, store =>
        {
            body(store);
            return true;
        });
    }

    private const string AsyncBodyMessage =
        "The body must be synchronous: the library lock is released at its first await. Encode first (PetStore.Encode / GridImporter.Prepare), then write inside the call.";

    /// <summary>Runs a caller's body that writes under the lock and throws when it turned out to be async (it
    /// returned a task, or an <c>async void</c> lambda started): the rest of it would write without the lock.</summary>
    /// <exception cref="InvalidOperationException">The body was async.</exception>
    private static T RunSynchronousBody<T>(Func<T> body, string method)
    {
        var previous = SynchronizationContext.Current;
        var detector = new AsyncVoidDetector();
        SynchronizationContext.SetSynchronizationContext(detector);
        T value;
        try
        {
            value = body();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        if (detector.Started || value is Task or ValueTask
            || (value is not null && value.GetType() is { IsGenericType: true } type
                && type.GetGenericTypeDefinition() == typeof(ValueTask<>)))
        {
            throw new InvalidOperationException($"{method}: {AsyncBodyMessage}");
        }
        return value;
    }

    /// <summary>An <c>async void</c> method calls <see cref="SynchronizationContext.OperationStarted"/> on the current
    /// context when it starts; that is all this records. Everything else (posting continuations to the thread pool)
    /// is the default context's behaviour.</summary>
    private sealed class AsyncVoidDetector : SynchronizationContext
    {
        public bool Started { get; private set; }

        public override void OperationStarted() => Started = true;
    }

    // Layout

    /// <summary>The folder of pet <paramref name="id"/>, built only from a safe id.</summary>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not a safe folder name.</exception>
    internal string FolderOf(string id) =>
        IsValidId(id) ? Path.Combine(PetsFolder, id) : throw new ArgumentException($"not a pet id: \"{id}\"", nameof(id));

    /// <summary>Swift's rule (ASCII <c>a-z</c>, <c>0-9</c>, <c>-</c>, not empty), plus no Windows device name. Ids
    /// become folder names, so this runs before any path is built from an id read from disk; the rule already rules
    /// out separators, dots (so <c>..</c> and trailing dots), spaces and upper case (Windows folders ignore case).</summary>
    internal static bool IsValidId(string? id) =>
        !string.IsNullOrEmpty(id) && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-') && !DeviceNames.Contains(id);

    private static bool HasManifest(string folder) => File.Exists(Path.Combine(folder, PetStore.ManifestName));

    private static int Position(string id, List<PetRecord> records)
    {
        var index = records.FindIndex(record => string.Equals(record.Id, id, StringComparison.Ordinal));
        return index >= 0 ? index : throw new PetLibraryException(PetLibraryError.UnknownPet(id));
    }

    /// <summary>A fresh <c>pet-xxxxxxxx</c> id (8 lowercase hex digits) used by no record and no folder.</summary>
    internal string NewId(IReadOnlyCollection<PetRecord> records)
    {
        var taken = records.Select(record => record.Id).ToHashSet(StringComparer.Ordinal);
        while (true)
        {
            var id = "pet-" + Guid.NewGuid().ToString("N")[..8];
            if (!taken.Contains(id) && !Path.Exists(FolderOf(id)))
            {
                return id;
            }
        }
    }
}

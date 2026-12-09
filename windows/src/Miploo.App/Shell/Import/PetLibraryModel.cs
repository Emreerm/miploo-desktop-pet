using Miploo.Core;

namespace Miploo.App.Shell.Import;

/// <summary>The pets as the import window sees them: the list, which one the window works on, a thumbnail per pet and
/// the one-line notices of the strip (Swift <c>PetLibraryModel</c>, PetLibraryModel.swift). Decisions come from the
/// core (<see cref="PetSelection"/>, <see cref="PetName"/>, <see cref="RenameSession"/>); this only applies them.
/// <para>Port differences: every library call runs through <see cref="IImportWork"/> (the Mac calls the library on the
/// main thread); one change runs at a time (<see cref="IsWorking"/>), and New Pet, Delete and a rename commit asked
/// for during another change of the window's own are ignored (a second click); a <see cref="Reload"/> asked for
/// meanwhile runs once after it. New Pet and Delete asked for while an outside change is read (a reload) run after it,
/// in order, each checked again then (review p5 M-4: a confirmed Delete must not vanish). Ending a rename takes the action to run next (<see cref="EndRename"/>) instead of returning
/// whether it may run, because a commit finishes later. Outside changes arrive as <see cref="Reload"/> calls from the
/// window (the coordinator's library reload), not through notifications of its own.</para>
/// <para>Call every member on the UI thread. <see cref="Changed"/> is raised after every change, on the UI thread.</para>
/// </summary>
public sealed class PetLibraryModel
{
    private readonly PetLibrary _library;
    private readonly SettingsStore _settings;
    private readonly IImportWork _work;
    private readonly Action<string>? _log;

    private IReadOnlyDictionary<string, RgbaImage> _thumbnails = new Dictionary<string, RgbaImage>();
    private IReadOnlyDictionary<string, PetFingerprint> _fingerprints = new Dictionary<string, PetFingerprint>();
    private LocalizedText? _notice;
    private bool _reloadAgain;
    private bool _reloading;
    private bool _runningWaiting;
    private readonly Queue<Action> _afterReload = new();
    private bool _stopped;
    private int _thumbnailGeneration;

    /// <param name="library">The pets.</param>
    /// <param name="settings">Keeps the selected pet (<c>selectedPetID</c>).</param>
    /// <param name="work">Runs every library call off the UI thread.</param>
    /// <param name="log">Hears why the library could not be read or changed (the Mac's logger).</param>
    public PetLibraryModel(PetLibrary library, SettingsStore settings, IImportWork work, Action<string>? log = null)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _work = work ?? throw new ArgumentNullException(nameof(work));
        _log = log;
    }

    /// <summary>Something shown changed.</summary>
    public event Action? Changed;

    /// <summary>Called with the selected pet just before an outside change removes it, so its unsaved work can be
    /// dropped (never saved into another pet) and the user told.</summary>
    public Action<PetRecord>? SelectedPetRemoved { get; set; }

    public IReadOnlyList<PetRecord> Pets { get; private set; } = [];

    /// <summary>The pet every import, save, rename and delete in the window applies to.</summary>
    public string? SelectedId { get; private set; }

    public PetRecord? SelectedPet => Pets.FirstOrDefault(pet => pet.Id == SelectedId);

    /// <summary>First walk frame per pet id, cropped to its opaque part; a pet without walk has none and shows a
    /// placeholder.</summary>
    public IReadOnlyDictionary<string, RgbaImage> Thumbnails => _thumbnails;

    /// <summary>Set while the library cannot be read: the strip and Save are disabled until a clean read.</summary>
    public L10n.Key? LibraryProblem { get; private set; }

    /// <summary>One line about the last thing that went wrong or changed under the window (shown in the footer), drawn
    /// in the language current when shown.</summary>
    public LocalizedText? Notice
    {
        get => _notice;
        set
        {
            if (Equals(_notice, value))
            {
                return;
            }
            _notice = value;
            Raise();
        }
    }

    /// <summary>The name open for editing in the strip: the pet it belongs to and its own draft.</summary>
    public RenameSession? Rename { get; private set; }

    /// <summary>Why the open name cannot be used, shown beside the field until the draft changes.</summary>
    public PetNameProblem? RenameProblem { get; private set; }

    /// <summary>A library change or read is running.</summary>
    public bool IsWorking { get; private set; }

    public bool IsLibraryReadable => LibraryProblem is null;

    public bool CanAdd => IsLibraryReadable && PetSelection.CanAdd(Pets.Count);

    public string? RenamingId => Rename?.PetId;

    public PetStore Store(string id) => _library.Store(id);

    /// <summary>The library's check that <paramref name="id"/> still exists, held while the write runs
    /// (PetLibraryModel.swift:52-55). Blocks: call it off the UI thread.</summary>
    public ImportModel.GuardedWrite GuardedWrite(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        var library = _library;
        return write => library.Writing(id, write);
    }

    // MARK: - Lifecycle (PetLibraryModel.swift:59-98)

    /// <summary>Reads the library as the window opens: creates "Pet 1" when there is none, then selects the pet named
    /// <paramref name="preferredName"/> (launch argument), else the last one selected, else the default pet.</summary>
    public void Open(string? preferredName)
    {
        IReadOnlyList<PetRecord> records = [];
        string? named = null;
        Change(() =>
        {
            records = ReadPets(_library, PetSelection.Occasion.WindowOpened);
            if (preferredName is not null
                && PetName.Match(preferredName, records.Select(record => record.Name).ToList()) is { Kind: PetNameMatchKind.One } match)
            {
                named = records[match.Index].Id;
            }
        }, failure =>
        {
            if (failure is not null)
            {
                Fail(failure);
                return;
            }
            Apply(records, named ?? _settings.SelectedPetId);
        });
    }

    /// <summary>The window closed: nothing running is applied any more and nothing new starts.</summary>
    public void Stop() => _stopped = true;

    /// <summary>Re-reads the library; a selected pet that is gone falls back to the default pet. An outside change
    /// that leaves no pets leaves the window empty (with New Pet); see <see cref="PetSelection.CreatesFirstPet"/>.
    /// Asked for while a change runs, it runs once afterwards.</summary>
    public void Reload()
    {
        if (_stopped)
        {
            return;
        }
        if (IsWorking)
        {
            _reloadAgain = true;
            return;
        }
        IReadOnlyList<PetRecord> records = [];
        Change(() => records = ReadPets(_library, PetSelection.Occasion.OutsideChange), failure => ApplyRead(records, failure),
            isReload: true);
    }

    // MARK: - Changes (PetLibraryModel.swift:102-204)

    /// <summary>End an open rename first (<see cref="EndRename"/> with <c>SelectOtherPet</c>).</summary>
    public void Select(string id)
    {
        if (id == SelectedId || !Pets.Any(pet => pet.Id == id))
        {
            return;
        }
        SetSelection(id);
        Raise();
    }

    /// <summary>Opens <paramref name="id"/>'s name for editing. A launch-argument <paramref name="draft"/> is placed in
    /// the field and checked, not saved.</summary>
    public void BeginRename(string id, string? draft = null)
    {
        if (Pets.FirstOrDefault(pet => pet.Id == id) is not { } pet)
        {
            return;
        }
        var session = new RenameSession(id, pet.Name);
        RenameProblem = null;
        if (draft is not null)
        {
            session = session with { Draft = draft };
            RenameProblem = PetName.Problem(draft, OtherNames(id));
        }
        Rename = session;
        Raise();
    }

    public void UpdateDraft(string draft)
    {
        if (Rename is not { } session || session.Draft == draft || IsWorking)
        {
            return;
        }
        Rename = session with { Draft = draft };
        RenameProblem = null;
        Raise();
    }

    /// <summary>Ends an open rename before <paramref name="request"/> by the core rule, then runs
    /// <paramref name="proceed"/> when the request may go on (PetLibraryModel.swift:128-157): at once with no rename
    /// open or an unchanged name; after the commit for a valid changed name (saved on the pet the field was opened for);
    /// never for an invalid name, which stays open with its reason, or while another change runs.</summary>
    public void EndRename(RenameSession.Request request, Action proceed)
    {
        ArgumentNullException.ThrowIfNull(proceed);
        if (Rename is not { } session)
        {
            proceed();
            return;
        }
        if (IsWorking || _stopped)
        {
            return;
        }
        var resolution = session.Resolve(request, OtherNames(session.PetId));
        switch (resolution.Kind)
        {
            case RenameSession.ResolutionKind.End:
                CloseRename();
                Raise();
                proceed();
                return;
            case RenameSession.ResolutionKind.KeepOpen:
                RenameProblem = resolution.Problem;
                Raise();
                return;
        }
        var (id, name) = (resolution.PetId!, resolution.Name!);
        IReadOnlyList<PetRecord> records = [];
        Exception? readFailure = null;
        Change(() =>
        {
            _library.Rename(id, name);
            readFailure = Catching(() => records = ReadPets(_library, PetSelection.Occasion.OutsideChange));
        }, failure =>
        {
            if (failure is PetLibraryException { Error: { Kind: PetLibraryErrorKind.InvalidName, Problem: { } problem } })
            {
                // Another process took the name meanwhile.
                RenameProblem = problem;
                return;
            }
            CloseRename();
            if (failure is not null)
            {
                FailChange(failure, LocalizedText.Key(L10n.Key.PetRenameFailed));
            }
            else
            {
                ApplyRead(records, readFailure);
            }
            proceed();
        });
    }

    /// <summary>Adds the first free "Pet N", selects it and opens its name for editing.</summary>
    public void Add()
    {
        if (!CanAdd)
        {
            return;
        }
        if (WaitForReload(Add))
        {
            return;
        }
        PetRecord? added = null;
        IReadOnlyList<PetRecord> records = [];
        Exception? readFailure = null;
        Change(() =>
        {
            added = _library.AddPet(name: null);
            readFailure = Catching(() => records = ReadPets(_library, PetSelection.Occasion.OutsideChange));
        }, failure =>
        {
            if (failure is not null || added is null)
            {
                FailChange(failure, LocalizedText.Key(L10n.Key.PetAddFailed));
                return;
            }
            _notice = null;
            ApplyRead(records, readFailure);
            SetSelection(added.Id);
            BeginRename(added.Id);
        });
    }

    /// <summary>Moves the pet to the Recycle Bin; the pet after it (or the default) is selected. When the Recycle Bin
    /// refuses, nothing changes and the footer says so. Deleting the last pet leaves the window on a new "Pet 1".</summary>
    public void Delete(string id)
    {
        if (Pets.FirstOrDefault(pet => pet.Id == id) is not { } record)
        {
            return;
        }
        if (WaitForReload(() => Delete(id)))
        {
            return;
        }
        var before = Pets;
        IReadOnlyList<PetRecord> records = [];
        Exception? readFailure = null;
        Change(() =>
        {
            _library.Remove(id);
            readFailure = Catching(() => records = ReadPets(_library, PetSelection.Occasion.LastPetDeletedInWindow));
        }, failure =>
        {
            var failed = LocalizedText.Key(L10n.Key.PetDeleteFailed, new LocalizedText.Argument.Text(record.Name));
            switch (failure)
            {
                case null:
                    break;
                case PetLibraryException { Error.Kind: PetLibraryErrorKind.TrashFailed }:
                    _log?.Invoke($"import: the Recycle Bin refused {id} ({LogText.Failure(failure)})");
                    _notice = failed;
                    return;
                case PetLibraryException { Error.Kind: PetLibraryErrorKind.UnknownPet }:
                    Reload();
                    return;
                default:
                    FailChange(failure, failed);
                    return;
            }
            CloseRename();
            _notice = null;
            // Null when it was the only pet: the read then created "Pet 1" and selects it.
            SetSelection(PetSelection.AfterRemoving(id, before));
            ApplyRead(records, readFailure);
        });
    }

    // MARK: - Private (PetLibraryModel.swift:208-251)

    /// <summary>Runs one library job unless one is running or the window closed; afterwards runs a reload asked for
    /// meanwhile.</summary>
    private void Change(Action background, Action<Exception?> thenOnUi, bool isReload = false)
    {
        if (_stopped || IsWorking)
        {
            return;
        }
        IsWorking = true;
        _reloading = isReload;
        _work.Run(background, failure =>
        {
            IsWorking = false;
            if (_stopped)
            {
                return;
            }
            thenOnUi(failure);
            Raise();
            // Asked for during a reload: each checks itself again (the reload may have removed the pet); the first
            // starts its change and the others wait behind it again, in order.
            var waiting = _afterReload.ToList();
            _afterReload.Clear();
            _runningWaiting = true;
            try
            {
                foreach (var request in waiting)
                {
                    request();
                }
            }
            finally
            {
                _runningWaiting = false;
            }
            if (_reloadAgain)
            {
                _reloadAgain = false;
                Reload();
            }
        });
    }

    /// <summary>While a reload is read, keeps <paramref name="request"/> for after it (and a request that waited
    /// for one behind the change the one before it started); true when kept.</summary>
    private bool WaitForReload(Action request)
    {
        if (!IsWorking || !(_reloading || _runningWaiting))
        {
            return false;
        }
        _afterReload.Enqueue(request);
        return true;
    }

    /// <summary>The Mac's <c>reload</c> after its read: tells about a removed selected pet, then applies.</summary>
    private void ApplyRead(IReadOnlyList<PetRecord> records, Exception? failure)
    {
        if (failure is not null)
        {
            Fail(failure);
            return;
        }
        if (PetSelection.WasRemoved(SelectedId, records) && SelectedPet is { } removed)
        {
            SelectedPetRemoved?.Invoke(removed);
        }
        Apply(records, SelectedId);
    }

    private void Apply(IReadOnlyList<PetRecord> records, string? preferred)
    {
        LibraryProblem = null;
        Pets = records;
        if (RenamingId is { } renaming && !records.Any(record => record.Id == renaming))
        {
            CloseRename();
        }
        SetSelection(PetSelection.Resolve(preferred, records));
        RefreshThumbnails();
    }

    private void SetSelection(string? id)
    {
        SelectedId = id;
        if (id is not null)
        {
            _settings.SelectedPetId = id;
        }
    }

    private void CloseRename()
    {
        Rename = null;
        RenameProblem = null;
    }

    private List<string> OtherNames(string id) => Pets.Where(pet => pet.Id != id).Select(pet => pet.Name).ToList();

    /// <summary>A library that cannot be read keeps what is on screen and disables the strip and Save.</summary>
    private void Fail(Exception error)
    {
        _log?.Invoke($"import: could not read the pet library ({LogText.Failure(error)})");
        LibraryProblem = PetSelection.LibraryProblemKey(error);
        CloseRename();
    }

    /// <summary>A change that failed: a library-level problem disables the strip, anything else is one line.</summary>
    private void FailChange(Exception? error, LocalizedText message)
    {
        if (error is PetLibraryException { Error.Kind: PetLibraryErrorKind.UnsupportedVersion } or FileLockException)
        {
            Fail(error);
            return;
        }
        _log?.Invoke($"import: pet change failed ({LogText.Failure(error)})");
        _notice = message;
        Reload();
    }

    /// <summary>Decodes the first walk frame of each pet whose folder changed, off the UI thread
    /// (PetLibraryModel.swift:282-303). A newer refresh makes an older one stale.</summary>
    private void RefreshThumbnails()
    {
        var ids = Pets.Select(pet => pet.Id).ToHashSet();
        _thumbnails = _thumbnails.Where(pair => ids.Contains(pair.Key)).ToDictionary();
        _fingerprints = _fingerprints.Where(pair => ids.Contains(pair.Key)).ToDictionary();
        var current = ++_thumbnailGeneration;
        var known = _fingerprints;
        var library = _library;
        var found = new List<(string Id, PetFingerprint Fingerprint, RgbaImage? Frame)>();
        _work.Run(() =>
        {
            foreach (var id in ids)
            {
                if (ReadThumbnail(library, id, known.GetValueOrDefault(id)) is { } read)
                {
                    found.Add((id, read.Fingerprint, read.Frame));
                }
            }
        }, failure =>
        {
            if (_stopped || failure is not null || current != _thumbnailGeneration || found.Count == 0)
            {
                return;
            }
            var thumbnails = _thumbnails.ToDictionary();
            var fingerprints = _fingerprints.ToDictionary();
            foreach (var (id, fingerprint, frame) in found)
            {
                fingerprints[id] = fingerprint;
                if (frame is null)
                {
                    thumbnails.Remove(id);
                }
                else
                {
                    thumbnails[id] = frame;
                }
            }
            _thumbnails = thumbnails;
            _fingerprints = fingerprints;
            Raise();
        });
    }

    /// <summary>The pet's fingerprint and first walk frame when its folder changed since <paramref name="known"/>; null
    /// when it did not. A frame that cannot be read is none (the placeholder).</summary>
    private static (PetFingerprint Fingerprint, RgbaImage? Frame)? ReadThumbnail(PetLibrary library, string id,
                                                                               PetFingerprint? known)
    {
        PetStore store;
        PetFingerprint fingerprint;
        try
        {
            store = library.Store(id);
            fingerprint = store.Fingerprint();
        }
#pragma warning disable CA1031 // A pet whose folder cannot be looked at keeps what it shows until the next read.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
        if (!fingerprint.Changed(known))
        {
            return null;
        }
        try
        {
            var first = store.LoadFirstFrame(PetAction.Walk);
            return (fingerprint, first?.OpaqueBounds() is { } bounds ? first.Cropped(bounds) : first);
        }
#pragma warning disable CA1031 // Swift `try?`: a pet whose frame cannot be read shows the placeholder.
        catch (Exception)
#pragma warning restore CA1031
        {
            return (fingerprint, null);
        }
    }

    /// <summary>The pets, after creating "Pet 1" when the core rule says the window should.</summary>
    private static IReadOnlyList<PetRecord> ReadPets(PetLibrary library, PetSelection.Occasion occasion)
    {
        var records = library.Pets();
        if (!PetSelection.CreatesFirstPet(occasion, records.Count))
        {
            return records;
        }
        _ = library.DefaultPet(createIfNone: true);
        return library.Pets();
    }

    private static Exception? Catching(Action read)
    {
        try
        {
            read();
            return null;
        }
#pragma warning disable CA1031 // Handed to the UI half as the read's failure.
        catch (Exception error)
#pragma warning restore CA1031
        {
            return error;
        }
    }

    private void Raise() => Changed?.Invoke();
}

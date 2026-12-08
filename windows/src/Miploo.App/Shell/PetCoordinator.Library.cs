using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

// The library followed live (Swift PetCoordinator.reload, PetCoordinator.swift:92-143; inventory 4.14).
public sealed partial class PetCoordinator
{
    /// <summary>Every pet as last applied, in index order (<see cref="LibraryDiff"/>'s left side). UI thread.</summary>
    private IReadOnlyList<KnownPet> _known = [];
    /// <summary>What <see cref="LoadShown"/> read, for <see cref="Start"/> to adopt as <see cref="_known"/>.</summary>
    private LibraryRead? _launchRead;
    /// <summary>Where each pet stood when it stopped this session (Swift <c>lastX</c>, :53, :253-258): a pet that
    /// comes back (unhidden, its folder restored) returns there.</summary>
    private readonly Dictionary<string, double> _lastX = new(StringComparer.Ordinal);
    private IUiThread? _libraryUi;
    private Action<Action>? _background;
    /// <summary>1 while a <see cref="Reload"/> is posted and has not run yet (any thread).</summary>
    private int _reloadPosted;
    /// <summary>A read is in progress off the UI thread.</summary>
    private bool _reloading;
    /// <summary>A reload was asked for during the read in progress: one more runs after it.</summary>
    private bool _reloadAgain;
    /// <summary>The last read of the library index failed; the pets shown stay as they were (Windows rule: the Mac
    /// stops every pet then, PetCoordinator.swift:100-104). Only decides when "could not be read" and "readable again"
    /// are logged.</summary>
    private bool _libraryUnreadable;

    /// <summary>Raised on the UI thread after each applied reload, including one that found the index unreadable;
    /// listeners read the library themselves (the tray menu does its own read), so one watcher serves the pets and
    /// the menu. A handler that throws is logged; the others still run.</summary>
    public event Action? LibraryChanged;

    /// <summary>Every pet's name by id, as last read.</summary>
    internal IReadOnlyDictionary<string, string> Names => Volatile.Read(ref _names);

    /// <summary>Reloads are read with <paramref name="background"/> (off the UI thread, as the launch's
    /// <see cref="LoadShown"/>) and applied on <paramref name="ui"/>. Call once, on the UI thread; before it
    /// <see cref="RequestReload"/> does nothing.</summary>
    public void FollowLibrary(IUiThread ui, Action<Action> background)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(background);
        _libraryUi = ui;
        _background = background;
    }

    /// <summary>The library changed (the <see cref="LibraryWatcher"/>'s callback, any thread): posts one
    /// <see cref="Reload"/> to the UI thread; requests made before it runs share it.</summary>
    public void RequestReload()
    {
        if (_libraryUi is not { } ui || Interlocked.Exchange(ref _reloadPosted, 1) == 1)
        {
            return;
        }
        ui.Post(() =>
        {
            Volatile.Write(ref _reloadPosted, 0);
            Reload();
        });
    }

    /// <summary>Swift <c>reload</c>: reads the library off the UI thread, then applies what changed (see
    /// <see cref="ApplyLibrary"/>). One read at a time: a reload asked for during one runs once more after it. UI
    /// thread; does nothing before <see cref="Start"/>, after <see cref="Stop"/> or without
    /// <see cref="FollowLibrary"/>.</summary>
    public void Reload()
    {
        if (!_started || _stopped || _background is not { } background || _libraryUi is not { } ui)
        {
            return;
        }
        if (_reloading)
        {
            _reloadAgain = true;
            return;
        }
        _reloading = true;
        var known = _known;
        try
        {
            background(() =>
            {
                LibraryRead read;
                try
                {
                    read = ReadLibrary(known, throwIfUnreadable: false);
                }
                catch (Exception error)
                {
                    read = LibraryRead.Failed(error);
                }
                ui.Post(() => FinishReload(read));
            });
        }
        catch (Exception error)
        {
            _reloading = false;
            Write($"library: reload not started ({error.GetType().Name}: {error.Message})");
        }
    }

    private void FinishReload(LibraryRead read)
    {
        _reloading = false;
        if (_stopped)
        {
            return;
        }
        try
        {
            ApplyLibrary(read);
        }
        catch (Exception error)
        {
            _errors.Report($"library|{error.GetType().Name}",
                FormattableString.Invariant($"library: reload failed ({error.GetType().Name}: {error.Message})"));
        }
        // Swift reload's `defer { tour?.pump() }` (:94): a guide hidden or removed ends the tour even with no pet left
        // ticking.
        StepTour();
        RaiseLibraryChanged();
        if (_reloadAgain)
        {
            _reloadAgain = false;
            Reload();
        }
    }

    private void RaiseLibraryChanged()
    {
        foreach (var handler in LibraryChanged?.GetInvocationList() ?? [])
        {
            try
            {
                ((Action)handler)();
            }
            catch (Exception error)
            {
                _errors.Report($"library-changed|{error.GetType().Name}", FormattableString.Invariant(
                    $"library: a listener failed ({error.GetType().Name}: {error.Message})"));
            }
        }
    }

    /// <summary>Off the UI thread (it touches no coordinator state but the names map, replaced whole): reads the
    /// index, takes the fingerprint of every pet to show (Swift <c>attempted</c>, before the load,
    /// PetController.swift:102-103), and loads the pets that are new to the shown set or whose <c>pet.json</c> changed
    /// since <paramref name="known"/>. Unchanged pets are not decoded again.</summary>
    /// <param name="throwIfUnreadable">Throw when the index cannot be read (the launch); otherwise the result says so.
    /// </param>
    internal LibraryRead ReadLibrary(IReadOnlyList<KnownPet> known, bool throwIfUnreadable)
    {
        IReadOnlyList<PetRecord> records;
        try
        {
            records = _library.Pets();
        }
        catch (Exception error) when (!throwIfUnreadable)
        {
            return LibraryRead.Failed(error);
        }
        // Swift `names` (:110): every pet, shown or not, the first of a repeated id kept.
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            names.TryAdd(record.Id, record.Name);
        }
        Volatile.Write(ref _names, names);
        var shown = records.Where(record => record.IsShown(allHidden: false)).Select(record => record.Id)
            .Distinct(StringComparer.Ordinal).Take(PetLibrary.MaximumPets).ToArray();
        var fingerprints = new Dictionary<string, PetFingerprint>(StringComparer.Ordinal);
        foreach (var id in shown)
        {
            fingerprints[id] = _library.Store(id).Fingerprint();
        }
        var current = records
            .Select(record => new CurrentPet(record, fingerprints.GetValueOrDefault(record.Id)))
            .ToArray();
        var diff = LibraryDiff.Between(known, current);
        var knownById = known.GroupBy(pet => pet.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var loaded = new Dictionary<string, LoadedPet?>(StringComparer.Ordinal);
        foreach (var id in shown)
        {
            // Not loaded before (new, unhidden, or within the limit now), or pet.json changed (Swift reloadIfChanged).
            var attempted = knownById.TryGetValue(id, out var old) && old.Fingerprint is not null;
            if (!attempted || diff.Changed.Contains(id, StringComparer.Ordinal))
            {
                loaded[id] = LoadPet(id);
            }
        }
        return new LibraryRead(records, shown, fingerprints, loaded, diff, null);
    }

    /// <summary>Loads one pet; null when it cannot be shown (logged).</summary>
    private LoadedPet? LoadPet(string id)
    {
        try
        {
            var pet = PetLoader.Load(_library.Store(id), (action, error) =>
                Write($"pet {id}: could not read {(action is { } a ? a.RawValue : "pet.json")} ({error.GetType().Name})"));
            if (pet is null)
            {
                Write($"pet {id}: not shown, it has no usable walk");
            }
            return pet;
        }
        catch (Exception error)
        {
            Write($"pet {id}: not shown, loading failed ({error.GetType().Name}: {error.Message})");
            return null;
        }
    }

    /// <summary>The pets as <paramref name="read"/> found them, applied on the UI thread (Swift <c>reload</c>,
    /// :92-143): pets no longer shown (removed, hidden on their own, past the limit) stop through the close path
    /// (a held pet released, its line ended and the floor freed, its greeting ended now) and remember where they
    /// stood; a pet whose <c>pet.json</c> changed is made again where it stands, keeping its speech timers; pets new to
    /// the shown set start where they last stood this session, or spread over the screen; every other pet is left as
    /// it is. The order follows the index. An index that cannot be read keeps the pets shown and logs once.</summary>
    private void ApplyLibrary(LibraryRead read)
    {
        if (read.Records is not { } records)
        {
            if (!_libraryUnreadable)
            {
                _libraryUnreadable = true;
                Write($"library: could not be read ({read.Error}); the pets shown stay");
            }
            return;
        }
        if (_libraryUnreadable)
        {
            _libraryUnreadable = false;
            Write($"library: readable again");
        }
        var now = _platform.Clock.Seconds;
        // Swift :111-112: every existing pet keeps its cooldowns, shown or not; only removed pets are forgotten.
        _encounters?.Rules.Keep(records.Select(record => record.Id).ToHashSet(StringComparer.Ordinal));
        var shown = read.Shown.ToHashSet(StringComparer.Ordinal);
        var changed = false;
        // Swift stopControllers { !shownIDs.contains($0) } (:117).
        foreach (var entry in _entries.Where(entry => !shown.Contains(entry.Id)).ToArray())
        {
            Write($"library: pet {entry.Id} {(records.Any(record => record.Id == entry.Id) ? "hidden on its own" : "removed")}");
            StopPet(entry);
            changed = true;
        }
        // Pets still waiting for a screen: gone ones dropped, changed ones taken from this read below.
        _pending = _pending?.Where(pet => shown.Contains(pet.Id) && !read.Loaded.ContainsKey(pet.Id)).ToArray();
        var replaced = new List<(LoadedPet Pet, double X, SpeechRules? Rules)>();
        foreach (var entry in _entries.ToArray())
        {
            // Swift reloadIfChanged (:119-121): only a pet whose own folder changed is touched.
            if (!read.Diff.Changed.Contains(entry.Id, StringComparer.Ordinal)
                || !read.Loaded.TryGetValue(entry.Id, out var pet))
            {
                continue;
            }
            var x = entry.Controller.Snapshot.X;
            var rules = entry.Speech?.Rules;
            Write($"library: pet {entry.Id} changed; loaded again");
            StopPet(entry);
            changed = true;
            if (pet is not null)
            {
                replaced.Add((pet, x, rules));
            }
        }
        var present = _entries.Select(entry => entry.Id).Concat(replaced.Select(item => item.Pet.Id))
            .Concat(_pending?.Select(pet => pet.Id) ?? []).ToHashSet(StringComparer.Ordinal);
        var added = read.Shown
            .Where(id => !present.Contains(id) && read.Loaded.GetValueOrDefault(id) is not null)
            .Select(id => read.Loaded[id]!)
            .ToArray();
        _known = Known(read);
        if (replaced.Count > 0 || added.Length > 0)
        {
            StartReloaded(replaced, added);
        }
        Reorder(read.Shown);
        if (changed)
        {
            // As Hide Pets: a greeting with a pet that went ends now, not at the next tick.
            StepEncounters(now);
        }
    }

    /// <summary>Stops one pet for a reload (Swift <c>stopControllers</c>, :253-262): where it stood is remembered, a
    /// press or drag ends as a lost release would, then the close path (line ended, floor freed, window closed).
    /// </summary>
    private void StopPet(Entry entry)
    {
        var x = entry.Controller.Snapshot.X;
        if (double.IsFinite(x))
        {
            _lastX[entry.Id] = x;
        }
        try
        {
            if (entry.Controller.IsPressed || entry.Controller.IsDragging)
            {
                entry.Window?.Apply(entry.Controller.ReleaseHeld());
            }
        }
        catch (Exception error)
        {
            Write($"pet {entry.Id}: releasing the press failed ({error.GetType().Name})");
        }
        entry.Failed = true;
        _entries.Remove(entry);
        _ticker.Remove(entry);
        Close(entry);
    }

    /// <summary>Starts the pets made again and the new ones (Swift :123-141): presence sampled first, a pet made again
    /// where it stood, a new pet where it last stood this session, the others spread away from the pets on screen.
    /// Without a usable screen they wait with the launch's pending pets.</summary>
    private void StartReloaded(List<(LoadedPet Pet, double X, SpeechRules? Rules)> replaced, LoadedPet[] added)
    {
        if (_space is not { } space)
        {
            _pending = [.. _pending ?? [], .. replaced.Select(item => item.Pet), .. added];
            return;
        }
        SamplePresence(_platform.Clock.Seconds, force: true);
        foreach (var (pet, x, rules) in replaced)
        {
            StartPet(pet, space, x, rules: rules, launch: false);
        }
        var unseen = added.Where(pet => !_lastX.ContainsKey(pet.Id)).ToArray();
        var occupied = _entries.Select(entry => entry.Controller.Snapshot.X)
            .Concat(added.Where(pet => _lastX.ContainsKey(pet.Id)).Select(pet => _lastX[pet.Id]));
        var visible = space.VisibleFrame;
        var spawns = SpawnLayout.Positions(unseen.Length, occupied, visible.MinX, visible.MaxX).ToArray();
        var next = 0;
        foreach (var pet in added)
        {
            var x = _lastX.TryGetValue(pet.Id, out var last) ? last : next < spawns.Length ? spawns[next++] : double.NaN;
            StartPet(pet, space, x, launch: false);
        }
    }

    /// <summary>The running pets in index order.</summary>
    private void Reorder(IReadOnlyList<string> order)
    {
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < order.Count; index++)
        {
            rank.TryAdd(order[index], index);
        }
        var sorted = _entries.OrderBy(entry => rank.GetValueOrDefault(entry.Id, int.MaxValue)).ToArray();
        _entries.Clear();
        _entries.AddRange(sorted);
    }

    /// <summary>The pets as now applied: a shown pet's fingerprint as of its last load attempt; none for the others.
    /// </summary>
    private IReadOnlyList<KnownPet> Known(LibraryRead read)
    {
        var before = _known.GroupBy(pet => pet.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Fingerprint, StringComparer.Ordinal);
        var shown = read.Shown.ToHashSet(StringComparer.Ordinal);
        return read.Records!.Select(record =>
        {
            PetFingerprint? fingerprint = null;
            if (shown.Contains(record.Id))
            {
                fingerprint = read.Loaded.ContainsKey(record.Id)
                    ? read.Fingerprints[record.Id]
                    : before.GetValueOrDefault(record.Id) ?? read.Fingerprints[record.Id];
            }
            return new KnownPet(record.Id, record.Name, record.Hidden, fingerprint);
        }).ToArray();
    }
}

/// <summary>One read of the library for a reload or the launch (made off the UI thread).</summary>
/// <param name="Records">The index; null when it could not be read.</param>
/// <param name="Shown">The ids to show, in index order (not hidden, at most <see cref="PetLibrary.MaximumPets"/>).
/// </param>
/// <param name="Fingerprints">Each shown pet's <c>pet.json</c> fingerprint, taken before any load.</param>
/// <param name="Loaded">The pets loaded by this read (null: it cannot be shown).</param>
/// <param name="Diff">Against the pets known when the read began.</param>
/// <param name="Error">Why the index could not be read.</param>
internal sealed record LibraryRead(
    IReadOnlyList<PetRecord>? Records,
    IReadOnlyList<string> Shown,
    IReadOnlyDictionary<string, PetFingerprint> Fingerprints,
    IReadOnlyDictionary<string, LoadedPet?> Loaded,
    LibraryDiff Diff,
    string? Error)
{
    private static readonly LibraryDiff NoDiff = new([], [], [], [], [], false, []);

    public static LibraryRead Failed(Exception error) => new(null, [], new Dictionary<string, PetFingerprint>(),
        new Dictionary<string, LoadedPet?>(), NoDiff, $"{error.GetType().Name}: {error.Message}");
}

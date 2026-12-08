namespace Miploo.App.Shell;

/// <summary>Runs an action once after a delay; disposing the result cancels it (best effort: an action already
/// started or queued may still run, so the caller checks whether it is still the newest).</summary>
internal interface ISettleScheduler
{
    IDisposable Schedule(TimeSpan delay, Action action);
}

/// <summary>Watches the library folder for changes made by anyone (Explorer, the Recycle Bin's Restore, a folder
/// moved by hand, the app's own writes) and calls back once things settle (Swift <c>LibraryWatcher</c>; on Windows it
/// also stands in for the Mac's per-write notification, inventory 4.14).</summary>
/// <remarks>
/// <para>What counts: <c>pets.json</c>; the <c>pets</c> folder created, deleted or renamed; a folder directly in
/// <c>pets</c> created, deleted or renamed; <c>pets/&lt;folder&gt;/pet.json</c> in any way. A rename counts by
/// either name. Frames, settings, the log and temp files do not. A lost-events error (buffer overflow) counts as
/// a change.</para>
/// <para>One callback per burst: <see cref="DefaultSettle"/> (the Mac's 0.3 s) after the last event that counts.
/// After each burst the watch is set up again, so a root or <c>pets</c> folder that appears, disappears or is
/// replaced is followed. While the root does not exist its nearest existing parent is watched (only for the
/// folders on the way to the root); while it exists its parent is watched too, so its deletion is seen.</para>
/// <para>The callback runs on a background (thread-pool) thread, never two at once: the caller marshals to the
/// UI thread, with a post, never a blocking invoke. No callback starts after <see cref="Dispose"/> returns;
/// Dispose waits for one in progress (so a callback that blocks on the thread calling Dispose deadlocks). An
/// exception from the callback is caught and dropped, so the watching goes on.</para>
/// </remarks>
public sealed class LibraryWatcher : IDisposable
{
    /// <summary>Swift <c>settleDelay</c> (LibraryWatcher.swift:16).</summary>
    public static readonly TimeSpan DefaultSettle = TimeSpan.FromSeconds(0.3);

    /// <summary>When no folder could be watched at all (a race with a deletion, a watch limit), set up again after
    /// this long.</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    private const string IndexName = "pets.json";
    private const string PetsFolderName = "pets";
    private const string ManifestName = "pet.json";

    private readonly string _root;
    private readonly TimeSpan _settle;
    private readonly Action _changed;
    private readonly ISettleScheduler _scheduler;
    /// <summary>Guards the state below.</summary>
    private readonly Lock _lock = new();
    /// <summary>Held while a callback runs and by <see cref="Dispose"/>.</summary>
    private readonly Lock _gate = new();
    private readonly List<FileSystemWatcher> _watchers = [];
    private IDisposable? _pending;
    private long _generation;
    private bool _disposed;

    /// <param name="root">The library folder (the data root); it may not exist yet.</param>
    /// <param name="settle">How long after the last event to call back.</param>
    /// <param name="changed">Called on a background thread once per settled burst.</param>
    public LibraryWatcher(string root, TimeSpan settle, Action changed)
        : this(root, settle, changed, TimerScheduler.Instance)
    {
    }

    internal LibraryWatcher(string root, TimeSpan settle, Action changed, ISettleScheduler scheduler)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentOutOfRangeException.ThrowIfLessThan(settle, TimeSpan.Zero);
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _settle = settle;
        _changed = changed;
        _scheduler = scheduler;
        lock (_lock)
        {
            Arm();
        }
    }

    /// <summary>Whether an event with this change and name (relative to the root) concerns the library.</summary>
    internal static bool IsLibraryEvent(WatcherChangeTypes change, string? relativeName)
    {
        var parts = Parts(relativeName);
        var structural = change is WatcherChangeTypes.Created or WatcherChangeTypes.Deleted or WatcherChangeTypes.Renamed;
        return parts switch
        {
            [var name] when Is(name, IndexName) => true,
            [var name] when Is(name, PetsFolderName) => structural,
            [var pets, _] when Is(pets, PetsFolderName) => structural,
            [var pets, _, var file] when Is(pets, PetsFolderName) => Is(file, ManifestName),
            _ => false,
        };
    }

    /// <summary>A rename concerns the library when its old or its new name does.</summary>
    internal static bool IsLibraryRename(string? oldRelativeName, string? newRelativeName) =>
        IsLibraryEvent(WatcherChangeTypes.Renamed, oldRelativeName) || IsLibraryEvent(WatcherChangeTypes.Renamed, newRelativeName);

    /// <summary>Tests: what an event from the root's watcher does.</summary>
    internal void Observe(WatcherChangeTypes change, string relativeName)
    {
        if (IsLibraryEvent(change, relativeName))
        {
            Restart();
        }
    }

    /// <summary>Tests: what a watcher error does.</summary>
    internal void ObserveError() => Restart();

    /// <summary>Stops watching. No callback starts after this returns; one in progress is waited for.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
                _generation++;
                _pending?.Dispose();
                _pending = null;
                Disarm();
            }
        }
    }

    // MARK: settling

    /// <summary>An event that counts: (re)starts the settle delay.</summary>
    private void Restart()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }
            Schedule(_settle, callBack: true);
        }
    }

    /// <summary>Call under <see cref="_lock"/>.</summary>
    private void Schedule(TimeSpan delay, bool callBack)
    {
        _pending?.Dispose();
        var generation = ++_generation;
        _pending = _scheduler.Schedule(delay, () => Settled(generation, callBack));
    }

    private void Settled(long generation, bool callBack)
    {
        lock (_gate)
        {
            lock (_lock)
            {
                if (_disposed || generation != _generation)
                {
                    return;
                }
                _pending = null;
                Arm();
            }
            if (!callBack)
            {
                return;
            }
            try
            {
                _changed();
            }
#pragma warning disable CA1031 // The caller's bug must not stop the watching; the caller logs on its own thread.
            catch (Exception)
#pragma warning restore CA1031
            {
            }
        }
    }

    // MARK: watching

    /// <summary>Sets up the watchers for the folders as they are now. Call under <see cref="_lock"/>.</summary>
    private void Arm()
    {
        Disarm();
        if (Directory.Exists(_root))
        {
            TryWatch(_root, recursive: true);
            if (Path.GetDirectoryName(_root) is { } parent)
            {
                TryWatch(parent, recursive: false);
            }
        }
        else if (NearestExistingParent(_root) is { } ancestor)
        {
            TryWatch(ancestor, recursive: false);
        }
        if (_watchers.Count == 0)
        {
            // Nothing could be watched (the folder vanished meanwhile, or no watch could be made): look again later.
            Schedule(RetryDelay, callBack: false);
        }
    }

    /// <summary>Call under <see cref="_lock"/>.</summary>
    private void Disarm()
    {
        foreach (var watcher in _watchers)
        {
            watcher.EnableRaisingEvents = false;
            watcher.Dispose();
        }
        _watchers.Clear();
    }

    private void TryWatch(string folder, bool recursive)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = recursive,
                // A parent only needs folder names: a write inside the root changes the root's date, which is not news.
                NotifyFilter = recursive
                    ? NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                      | NotifyFilters.Size | NotifyFilters.CreationTime
                    : NotifyFilters.DirectoryName,
                InternalBufferSize = 64 * 1024,
            };
            if (recursive)
            {
                watcher.Changed += (_, e) => Observe(e.ChangeType, e.Name ?? "");
                watcher.Created += (_, e) => Observe(e.ChangeType, e.Name ?? "");
                watcher.Deleted += (_, e) => Observe(e.ChangeType, e.Name ?? "");
                watcher.Renamed += (_, e) =>
                {
                    if (IsLibraryRename(e.OldName, e.Name))
                    {
                        Restart();
                    }
                };
            }
            else
            {
                // A parent of the root: only folders on the way to the root created, deleted or renamed count.
                FileSystemEventHandler onWay = (_, e) => ObserveAbove(folder, e.Name);
                watcher.Created += onWay;
                watcher.Deleted += onWay;
                watcher.Renamed += (_, e) =>
                {
                    ObserveAbove(folder, e.OldName);
                    ObserveAbove(folder, e.Name);
                };
            }
            watcher.Error += (_, _) => Restart();
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }
        catch (Exception error) when (error is ArgumentException || FileErrors.IsFileSystem(error)
                                      || error is PlatformNotSupportedException)
        {
            // The folder vanished between the check and the watch, or the OS refused a watch: Arm retries.
            watcher?.Dispose();
        }
    }

    /// <summary>An event in a parent of the root counts when it names the root or a folder on the way to it.</summary>
    private void ObserveAbove(string folder, string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return;
        }
        var path = Path.TrimEndingDirectorySeparator(Path.Combine(folder, name));
        if (IsSameOrAncestor(path, _root))
        {
            Restart();
        }
    }

    private static bool IsSameOrAncestor(string candidate, string root) =>
        string.Equals(candidate, root, PathComparison)
        || root.StartsWith(Path.TrimEndingDirectorySeparator(candidate) + Path.DirectorySeparatorChar, PathComparison);

    private static string? NearestExistingParent(string path)
    {
        for (var current = Path.GetDirectoryName(path); current is not null; current = Path.GetDirectoryName(current))
        {
            if (Directory.Exists(current))
            {
                return current;
            }
        }
        return null;
    }

    /// <summary>Windows paths ignore case; elsewhere a temp folder may too (macOS), so either way is accepted for the
    /// few fixed names compared here.</summary>
    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static bool Is(string part, string name) => string.Equals(part, name, StringComparison.OrdinalIgnoreCase);

    private static string[] Parts(string? relativeName) =>
        string.IsNullOrEmpty(relativeName)
            ? []
            : relativeName.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A thread-pool timer per delay.</summary>
    private sealed class TimerScheduler : ISettleScheduler
    {
        public static TimerScheduler Instance { get; } = new();

        public IDisposable Schedule(TimeSpan delay, Action action) =>
            new Timer(_ => action(), null, delay, Timeout.InfiniteTimeSpan);
    }
}

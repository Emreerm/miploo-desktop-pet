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
/// either name. Frames, settings, the log and temp files do not. Any file or folder created directly in
/// <c>pets</c> counts, since the event does not say which (Explorer's <c>desktop.ini</c> gives one extra reload with
/// an empty diff). The 8.3 short names Windows may report instead (<c>PETS~1.JSO</c>, <c>PET~1.JSO</c>) count like
/// the long ones.</para>
/// <para>Errors: a lost-events error (<see cref="InternalBufferOverflowException"/>) counts as a change. Any other
/// error (the watch stopped: a volume without change notifications, a folder gone) sets the watch up again after
/// <see cref="RetryDelay"/> without calling back, and is logged once per distinct message, so a watch that keeps
/// failing does not re-read the library every 0.3 s.</para>
/// <para>One callback per burst: <see cref="DefaultSettle"/> (the Mac's 0.3 s) after the last event that counts.
/// After each burst the watch is set up again, so a root or <c>pets</c> folder that appears, disappears or is
/// replaced is followed. While the root does not exist its nearest existing parent is watched (only for the
/// folders on the way to the root); while it exists its parent is watched too, so its deletion is seen (a moved
/// root, which is what the Recycle Bin does, gives its own watcher no event at all). That parent is usually
/// <c>%LOCALAPPDATA%</c>: the watch is not recursive and only for folder names, but it keeps a handle open there for
/// the app's lifetime. As a safety net for that parent's event (a root moved away or back is seen only there), the
/// root's existence is also checked every <see cref="ExistenceCheck"/>: a change since the last set-up counts as a
/// change.</para>
/// <para>The callback runs on a background (thread-pool) thread, never two at once: the caller marshals to the
/// UI thread, with a post, never a blocking invoke. No callback starts after <see cref="Dispose"/> returns;
/// Dispose waits for one in progress (so a callback that blocks on the thread calling Dispose deadlocks). An
/// exception from the callback is caught and logged (once per distinct message), so the watching goes on.</para>
/// </remarks>
public sealed class LibraryWatcher : IDisposable
{
    /// <summary>Swift <c>settleDelay</c> (LibraryWatcher.swift:16).</summary>
    public static readonly TimeSpan DefaultSettle = TimeSpan.FromSeconds(0.3);

    /// <summary>When no folder could be watched at all (a race with a deletion, a watch limit), set up again after
    /// this long.</summary>
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    /// <summary>How often the root's existence is checked, whatever the events say (see the remarks).</summary>
    internal static readonly TimeSpan ExistenceCheck = TimeSpan.FromSeconds(2);

    private const string IndexName = "pets.json";
    private const string PetsFolderName = "pets";
    private const string ManifestName = "pet.json";

    private readonly string _root;
    private readonly TimeSpan _settle;
    private readonly Action _changed;
    private readonly ISettleScheduler _scheduler;
    private readonly Action<string>? _warn;
    /// <summary>Messages already logged; guarded by <see cref="_lock"/>.</summary>
    private readonly HashSet<string> _logged = new(StringComparer.Ordinal);
    /// <summary>Guards the state below.</summary>
    private readonly Lock _lock = new();
    /// <summary>Held while a callback runs and by <see cref="Dispose"/>.</summary>
    private readonly Lock _gate = new();
    private readonly List<IDisposable> _watchers = [];
    /// <summary>Starts watching one folder (recursive: the root; otherwise a parent on the way to it); null when it
    /// cannot be watched. Tests replace it so no real file-system event reaches a test that scripts its events.</summary>
    private readonly Func<string, bool, IDisposable?> _watchFolder;
    private IDisposable? _pending;
    /// <summary>Whether <see cref="_pending"/> ends in a callback (a settle) rather than only a new watch (a retry).</summary>
    private bool _pendingCallsBack;
    private long _generation;
    private bool _disposed;
    /// <summary>Runs the root's existence check; null: none (tests that script every event).</summary>
    private readonly ISettleScheduler? _check;
    private IDisposable? _checkPending;
    /// <summary>Whether the root existed when the watch was last set up.</summary>
    private bool _rootExisted;

    /// <param name="root">The library folder (the data root); it may not exist yet.</param>
    /// <param name="settle">How long after the last event to call back.</param>
    /// <param name="changed">Called on a background thread once per settled burst.</param>
    /// <param name="warn">Gets a line for a watch error or a callback that threw (any thread, once per message).</param>
    public LibraryWatcher(string root, TimeSpan settle, Action changed, Action<string>? warn = null)
        : this(root, settle, changed, TimerScheduler.Instance, warn, existenceCheck: TimerScheduler.Instance)
    {
    }

    /// <param name="watchFolder">Tests: replaces the real folder watch (<see cref="_watchFolder"/>).</param>
    /// <param name="existenceCheck">Runs the root's existence check every <see cref="ExistenceCheck"/>; null: no
    /// check.</param>
    internal LibraryWatcher(string root, TimeSpan settle, Action changed, ISettleScheduler scheduler,
        Action<string>? warn = null, Func<string, bool, IDisposable?>? watchFolder = null,
        ISettleScheduler? existenceCheck = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentOutOfRangeException.ThrowIfLessThan(settle, TimeSpan.Zero);
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _settle = settle;
        _changed = changed;
        _scheduler = scheduler;
        _warn = warn;
        _watchFolder = watchFolder ?? TryWatch;
        _check = existenceCheck;
        lock (_lock)
        {
            Arm();
            ScheduleCheck();
        }
    }

    /// <summary>Whether an event with this change and name (relative to the root) concerns the library.</summary>
    internal static bool IsLibraryEvent(WatcherChangeTypes change, string? relativeName)
    {
        var parts = Parts(relativeName);
        var structural = change is WatcherChangeTypes.Created or WatcherChangeTypes.Deleted or WatcherChangeTypes.Renamed;
        return parts switch
        {
            [var name] when Is(name, IndexName) || IsShortName(name, "PETS~") => true,
            [var name] when Is(name, PetsFolderName) => structural,
            [var pets, _] when Is(pets, PetsFolderName) => structural,
            [var pets, _, var file] when Is(pets, PetsFolderName) => Is(file, ManifestName) || IsShortName(file, "PET~"),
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

    /// <summary>What a watcher's <see cref="FileSystemWatcher.Error"/> does (tests call it directly).</summary>
    internal void ObserveError(Exception? error)
    {
        if (error is InternalBufferOverflowException)
        {
            Restart();
            return;
        }
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }
            Log($"library watch failed ({error?.GetType().Name ?? "unknown error"}: {error?.Message}); watching again in {RetryDelay.TotalSeconds:0} s");
            if (!_pendingCallsBack)
            {
                Schedule(RetryDelay, callBack: false);
            }
        }
    }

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
                _checkPending?.Dispose();
                _checkPending = null;
                Disarm();
            }
        }
    }

    /// <summary>Call under <see cref="_lock"/>.</summary>
    private void ScheduleCheck()
    {
        if (_check is not null && !_disposed)
        {
            _checkPending = _check.Schedule(ExistenceCheck, CheckExistence);
        }
    }

    /// <summary>The safety net for a root moved away or back whose event never arrived: when the root's existence
    /// differs from the last set-up, it counts as a change (a settle, then the watch set up again and a callback).
    /// One directory lookup every <see cref="ExistenceCheck"/>.</summary>
    internal void CheckExistence()
    {
        var exists = Directory.Exists(_root);
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }
            if (exists != _rootExisted && !_pendingCallsBack)
            {
                Log($"library root {(exists ? "appeared" : "disappeared")} without a folder event; watching again");
                Schedule(_settle, callBack: true);
            }
            ScheduleCheck();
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
        _pendingCallsBack = callBack;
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
                _pending?.Dispose();
                _pending = null;
                _pendingCallsBack = false;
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
            catch (Exception error)
#pragma warning restore CA1031
            {
                lock (_lock)
                {
                    Log($"library reload failed ({error.GetType().Name}: {error.Message})");
                }
            }
        }
    }

    // MARK: watching

    /// <summary>Sets up the watchers for the folders as they are now. Call under <see cref="_lock"/>.</summary>
    private void Arm()
    {
        Disarm();
        _rootExisted = Directory.Exists(_root);
        if (_rootExisted)
        {
            Watch(_root, recursive: true);
            if (Path.GetDirectoryName(_root) is { } parent)
            {
                Watch(parent, recursive: false);
            }
        }
        else if (NearestExistingParent(_root) is { } ancestor)
        {
            Watch(ancestor, recursive: false);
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
            if (watcher is FileSystemWatcher real)
            {
                real.EnableRaisingEvents = false;
            }
            watcher.Dispose();
        }
        _watchers.Clear();
    }

    /// <summary>Call under <see cref="_lock"/>.</summary>
    private void Watch(string folder, bool recursive)
    {
        if (_watchFolder(folder, recursive) is { } watcher)
        {
            _watchers.Add(watcher);
        }
    }

    private FileSystemWatcher? TryWatch(string folder, bool recursive)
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
            watcher.Error += (_, e) => ObserveError(e.GetException());
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception error) when (error is ArgumentException || FileErrors.IsFileSystem(error)
                                      || error is PlatformNotSupportedException)
        {
            // The folder vanished between the check and the watch, or the OS refused a watch: Arm retries.
            watcher?.Dispose();
            return null;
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

    /// <summary>Call under <see cref="_lock"/>: logs a line the first time it is seen.</summary>
    private void Log(string line)
    {
        if (_warn is not null && _logged.Add(line))
        {
            _warn(line);
        }
    }

    /// <summary>An 8.3 short name ReadDirectoryChangesW may report for <c>pets.json</c> or <c>pet.json</c>.</summary>
    private static bool IsShortName(string part, string prefix) =>
        part.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && part.EndsWith(".JSO", StringComparison.OrdinalIgnoreCase);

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

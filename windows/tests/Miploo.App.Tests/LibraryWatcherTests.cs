using Miploo.App.Shell;

namespace Miploo.App.Tests;

/// <summary>Which file-system events concern the library, and the settle logic, without real events: the folder
/// watches are fakes, so only the events a test scripts arrive (a real watch on the shared temp folder could deliver
/// a late event for this test's own root and reschedule the settle while the test runs).</summary>
public sealed class LibraryWatcherRulesTests : IDisposable
{
    private readonly TempDirectory _root = new("miploo-watch-rules");
    private readonly ManualScheduler _scheduler = new();
    private readonly List<string> _warnings = [];
    private readonly List<(string Folder, bool Recursive)> _watched = [];
    private int _calls;

    public LibraryWatcherRulesTests()
    {
        Directory.CreateDirectory(_root.Path);
    }

    public void Dispose() => _root.Dispose();

    private LibraryWatcher Watch(string? root = null, bool canWatch = true) =>
        new(root ?? _root.Path, TimeSpan.FromSeconds(0.3), () => Interlocked.Increment(ref _calls), _scheduler, Warn,
            (folder, recursive) => FakeWatch(folder, recursive, canWatch));

    /// <summary>A folder watch that never raises an event; records what was watched.</summary>
    private IDisposable? FakeWatch(string folder, bool recursive, bool canWatch)
    {
        lock (_watched)
        {
            _watched.Add((folder, recursive));
        }
        return canWatch ? new ManualScheduler.Entry() : null;
    }

    private void Warn(string line)
    {
        lock (_warnings)
        {
            _warnings.Add(line);
        }
    }

    private static string P(params string[] parts) => Path.Combine(parts);

    public static TheoryData<WatcherChangeTypes, string, bool> Events => new()
    {
        { WatcherChangeTypes.Changed, "pets.json", true },
        { WatcherChangeTypes.Created, "pets.json", true },
        { WatcherChangeTypes.Renamed, "pets.json", true },
        { WatcherChangeTypes.Deleted, "pets.json", true },
        { WatcherChangeTypes.Changed, "PETS.JSON", true },
        { WatcherChangeTypes.Created, "pets", true },
        { WatcherChangeTypes.Deleted, "pets", true },
        { WatcherChangeTypes.Renamed, "pets", true },
        { WatcherChangeTypes.Changed, "pets", false },
        { WatcherChangeTypes.Created, P("pets", "a1"), true },
        { WatcherChangeTypes.Deleted, P("pets", "a1"), true },
        { WatcherChangeTypes.Renamed, P("pets", "a1"), true },
        { WatcherChangeTypes.Changed, P("pets", "a1"), false },
        { WatcherChangeTypes.Changed, P("pets", "a1", "pet.json"), true },
        { WatcherChangeTypes.Created, P("pets", "a1", "pet.json"), true },
        { WatcherChangeTypes.Renamed, P("pets", "a1", "pet.json"), true },
        { WatcherChangeTypes.Deleted, P("pets", "a1", "pet.json"), true },
        { WatcherChangeTypes.Created, "pets/a1/pet.json", true },
        { WatcherChangeTypes.Created, P("pets", "a1", "walk"), false },
        { WatcherChangeTypes.Created, P("pets", "a1", "walk", "frame-00.png"), false },
        { WatcherChangeTypes.Changed, P("pets", "a1", ".pet.json-1234.tmp"), false },
        { WatcherChangeTypes.Changed, P("pets", "a1", "walk", "pet.json"), false },
        { WatcherChangeTypes.Changed, "settings.json", false },
        { WatcherChangeTypes.Changed, ".pets.json-5.tmp", false },
        { WatcherChangeTypes.Changed, "miploo.log", false },
        { WatcherChangeTypes.Created, P("other", "pets.json"), false },
        { WatcherChangeTypes.Created, "", false },
        // 8.3 short names (review p4-2 M-2).
        { WatcherChangeTypes.Deleted, "PETS~1.JSO", true },
        { WatcherChangeTypes.Renamed, P("pets", "a1", "PET~1.JSO"), true },
        { WatcherChangeTypes.Changed, "SETTIN~1.JSO", false },
        { WatcherChangeTypes.Changed, P("pets", "a1", "FRAME-~1.PNG"), false },
    };

    [Theory]
    [MemberData(nameof(Events))]
    public void OnlyTheIndexPetFoldersAndManifestsCount(WatcherChangeTypes change, string name, bool expected)
    {
        Assert.Equal(expected, LibraryWatcher.IsLibraryEvent(change, name));
    }

    /// <summary>A rename counts when either its old or its new name concerns the library (a temp file renamed over
    /// <c>pets.json</c>, a pet folder renamed away).</summary>
    [Fact]
    public void ARenameCountsByEitherName()
    {
        Assert.True(LibraryWatcher.IsLibraryRename(".pets.json-5.tmp", "pets.json"));
        Assert.True(LibraryWatcher.IsLibraryRename(P("pets", "a1"), "trash-a1"));
        Assert.False(LibraryWatcher.IsLibraryRename("a.tmp", "b.tmp"));
    }

    [Fact]
    public void ABurstGivesOneCallbackAfterTheLastEvent()
    {
        using var watcher = Watch();

        for (var index = 0; index < 50; index++)
        {
            watcher.Observe(WatcherChangeTypes.Changed, "pets.json");
        }

        Assert.Equal(1, _scheduler.Live);
        Assert.Equal(TimeSpan.FromSeconds(0.3), _scheduler.LastDelay);
        Assert.Equal(0, _calls);
        _scheduler.RunAll();
        Assert.Equal(1, _calls);
    }

    [Fact]
    public void AnEventAfterTheCallbackStartsANewBurst()
    {
        using var watcher = Watch();
        watcher.Observe(WatcherChangeTypes.Changed, "pets.json");
        _scheduler.RunAll();

        watcher.Observe(WatcherChangeTypes.Created, P("pets", "x"));
        _scheduler.RunAll();

        Assert.Equal(2, _calls);
    }

    [Fact]
    public void UnrelatedEventsScheduleNothing()
    {
        using var watcher = Watch();
        watcher.Observe(WatcherChangeTypes.Changed, "settings.json");
        Assert.Equal(0, _scheduler.Live);
    }

    /// <summary>A lost-events error (buffer overflow) means anything may have changed.</summary>
    [Fact]
    public void ABufferOverflowTriggersACallback()
    {
        using var watcher = Watch();

        watcher.ObserveError(new InternalBufferOverflowException("too many changes at once"));

        Assert.Equal(TimeSpan.FromSeconds(0.3), _scheduler.LastDelay);
        _scheduler.RunAll();
        Assert.Equal(1, _calls);
    }

    /// <summary>Review p4-2 I-2: a watch that keeps failing (a volume without change notifications) is set up again
    /// every 2 s without calling back, so the library is not re-read every 0.3 s forever.</summary>
    [Fact]
    public void AnotherErrorWatchesAgainLaterWithoutACallback()
    {
        using var watcher = Watch();

        for (var round = 0; round < 5; round++)
        {
            watcher.ObserveError(LeakyErrors.Io());
            Assert.Equal(1, _scheduler.Live);
            Assert.Equal(TimeSpan.FromSeconds(2), _scheduler.LastDelay);
            _scheduler.RunAll();
        }

        Assert.Equal(0, _calls);
        // Part 6 task 1: the kind, never the message (it quotes the path).
        LeakyErrors.AssertKindOnly(Assert.Single(_warnings), nameof(IOException));
    }

    /// <summary>Distinct by kind: the message is never logged, so two messages of one kind are one line.</summary>
    [Fact]
    public void EachDistinctErrorIsLoggedOnce()
    {
        using var watcher = Watch();

        watcher.ObserveError(new IOException("first"));
        watcher.ObserveError(new UnauthorizedAccessException("denied"));
        watcher.ObserveError(new IOException("second"));
        watcher.ObserveError(null);

        Assert.Equal(3, _warnings.Count);
    }

    /// <summary>An error while a change is settling does not swallow that change.</summary>
    [Fact]
    public void AnErrorDuringASettleKeepsTheCallback()
    {
        using var watcher = Watch();
        watcher.Observe(WatcherChangeTypes.Changed, "pets.json");

        watcher.ObserveError(new IOException("gone"));
        _scheduler.RunAll();

        Assert.Equal(1, _calls);
    }

    /// <summary>An event after an error is not held back by the 2 s retry.</summary>
    [Fact]
    public void AnEventAfterAnErrorSettlesAsUsual()
    {
        using var watcher = Watch();
        watcher.ObserveError(new IOException("gone"));

        watcher.Observe(WatcherChangeTypes.Changed, "pets.json");

        Assert.Equal(TimeSpan.FromSeconds(0.3), _scheduler.LastDelay);
        Assert.Equal(1, _scheduler.Live);
        _scheduler.RunAll();
        Assert.Equal(1, _calls);
    }

    [Fact]
    public void NothingIsCalledAfterDispose()
    {
        var watcher = Watch();
        watcher.Observe(WatcherChangeTypes.Changed, "pets.json");

        watcher.Dispose();
        _scheduler.RunAll(includeCancelled: true);
        watcher.Observe(WatcherChangeTypes.Changed, "pets.json");
        watcher.ObserveError(new InternalBufferOverflowException());
        watcher.ObserveError(new IOException("x"));
        _scheduler.RunAll(includeCancelled: true);

        Assert.Equal(0, _calls);
        watcher.Dispose();
    }

    /// <summary>A settle that fires late (its timer already queued when a newer event came) does nothing: only the
    /// newest one calls back.</summary>
    [Fact]
    public void AStaleSettleDoesNothing()
    {
        using var watcher = Watch();
        watcher.Observe(WatcherChangeTypes.Changed, "pets.json");
        watcher.Observe(WatcherChangeTypes.Changed, "pets.json");

        _scheduler.RunAll(includeCancelled: true);

        Assert.Equal(1, _calls);
    }

    [Fact]
    public void ACallbackThatThrowsDoesNotStopTheWatcher()
    {
        var calls = 0;
        using var watcher = new LibraryWatcher(_root.Path, TimeSpan.FromSeconds(0.3), () =>
        {
            calls++;
            throw LeakyErrors.Bug();
        }, _scheduler, Warn, (folder, recursive) => FakeWatch(folder, recursive, canWatch: true));

        watcher.Observe(WatcherChangeTypes.Changed, "pets.json");
        _scheduler.RunAll();
        watcher.Observe(WatcherChangeTypes.Changed, "pets.json");
        _scheduler.RunAll();

        Assert.Equal(2, calls);
        // Review p4-2 M-7: logged (once per distinct kind), not swallowed without a trace; part 6 task 1: no message.
        LeakyErrors.AssertKindOnly(Assert.Single(_warnings), nameof(InvalidOperationException));
    }

    /// <summary>The root is watched with its subfolders and its parent for the root's own name; a settle arms again.</summary>
    [Fact]
    public void TheRootAndItsParentAreWatchedAndASettleWatchesThemAgain()
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_root.Path));
        using var watcher = Watch();
        Assert.Equal([(root, true), (Path.GetDirectoryName(root)!, false)], _watched);

        watcher.Observe(WatcherChangeTypes.Changed, "pets.json");
        _scheduler.RunAll();

        Assert.Equal(4, _watched.Count);
        Assert.Equal(1, _calls);
    }

    [Fact]
    public void AMissingRootWatchesItsNearestExistingParent()
    {
        var root = Path.Combine(_root.Path, "a", "b");
        using var watcher = Watch(root);

        Assert.Equal([(Path.TrimEndingDirectorySeparator(Path.GetFullPath(_root.Path)), false)], _watched);
        Assert.Equal(0, _scheduler.Live);
    }

    [Fact]
    public void NothingWatchableLooksAgainLaterWithoutACallback()
    {
        using var watcher = Watch(canWatch: false);

        Assert.Equal(1, _scheduler.Live);
        Assert.Equal(LibraryWatcher.RetryDelay, _scheduler.LastDelay);
        _scheduler.RunAll();
        Assert.Equal(0, _calls);
        Assert.Equal(4, _watched.Count);
    }

    // The root's existence check (the safety net for a moved root whose folder event never came)

    private LibraryWatcher WatchChecked(ManualScheduler check) =>
        new(_root.Path, TimeSpan.FromSeconds(0.3), () => Interlocked.Increment(ref _calls), _scheduler, Warn,
            (folder, recursive) => FakeWatch(folder, recursive, canWatch: true), check);

    [Fact]
    public void ARootMovedAwayWithoutAnEventIsSeenByTheCheck()
    {
        var check = new ManualScheduler();
        using var watcher = WatchChecked(check);
        Assert.Equal(1, check.Live);
        Assert.Equal(LibraryWatcher.ExistenceCheck, check.LastDelay);

        Directory.Move(_root.Path, _root.Path + "-away");
        try
        {
            check.RunAll();

            Assert.Equal(1, _scheduler.Live);
            Assert.Equal(TimeSpan.FromSeconds(0.3), _scheduler.LastDelay);
            _scheduler.RunAll();
            Assert.Equal(1, _calls);
            // Set up again for a missing root: its nearest existing parent is watched now.
            Assert.Equal((Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(_root.Path)))!, false), _watched[^1]);

            // Back again, still without an event.
            Directory.Move(_root.Path + "-away", _root.Path);
            check.RunAll();
            _scheduler.RunAll();
            Assert.Equal(2, _calls);
        }
        finally
        {
            if (Directory.Exists(_root.Path + "-away"))
            {
                Directory.Move(_root.Path + "-away", _root.Path);
            }
        }
    }

    [Fact]
    public void AnUnchangedRootGivesNoCallbackAndIsCheckedAgain()
    {
        var check = new ManualScheduler();
        using var watcher = WatchChecked(check);

        for (var round = 0; round < 3; round++)
        {
            check.RunAll();
            Assert.Equal(1, check.Live);
        }

        Assert.Equal(0, _scheduler.Live);
        Assert.Equal(0, _calls);
        Assert.Empty(_warnings);
    }

    [Fact]
    public void TheCheckAddsNothingToASettleAlreadyPending()
    {
        var check = new ManualScheduler();
        using var watcher = WatchChecked(check);
        watcher.Observe(WatcherChangeTypes.Changed, "pets.json");
        Directory.Delete(_root.Path, recursive: true);

        check.RunAll();

        // The settle already pending is kept as it is (not pushed back, nothing logged).
        Assert.Empty(_warnings);
        _scheduler.RunAll(includeCancelled: true);
        Assert.Equal(1, _calls);
    }

    [Fact]
    public void NoCheckRunsAfterDispose()
    {
        var check = new ManualScheduler();
        var watcher = WatchChecked(check);
        watcher.Dispose();
        Directory.Delete(_root.Path, recursive: true);

        check.RunAll(includeCancelled: true);

        Assert.Equal(0, _scheduler.Live);
        Assert.Empty(_warnings);
        _scheduler.RunAll(includeCancelled: true);
        Assert.Equal(0, check.Live);
        Assert.Equal(0, _calls);
    }

    [Fact]
    public void TheDefaultSettleIsTheMacs()
    {
        Assert.Equal(TimeSpan.FromSeconds(0.3), LibraryWatcher.DefaultSettle);
    }

    [Fact]
    public void ArgumentsAreChecked()
    {
        Assert.Throws<ArgumentException>(() => new LibraryWatcher("", TimeSpan.FromSeconds(0.3), () => { }));
        Assert.Throws<ArgumentNullException>(() => new LibraryWatcher(_root.Path, TimeSpan.FromSeconds(0.3), null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LibraryWatcher(_root.Path, TimeSpan.FromSeconds(-1), () => { }));
    }

    /// <summary>Runs scheduled actions by hand.</summary>
    internal sealed class ManualScheduler : ISettleScheduler
    {
        private readonly List<(Action Action, Entry Entry)> _scheduled = [];

        public TimeSpan LastDelay { get; private set; }

        public int Live
        {
            get
            {
                lock (_scheduled)
                {
                    return _scheduled.Count(item => !item.Entry.Cancelled);
                }
            }
        }

        public IDisposable Schedule(TimeSpan delay, Action action)
        {
            var entry = new Entry();
            lock (_scheduled)
            {
                LastDelay = delay;
                _scheduled.Add((action, entry));
            }
            return entry;
        }

        /// <param name="includeCancelled">Also runs cancelled ones, like a timer that had already fired.</param>
        public void RunAll(bool includeCancelled = false)
        {
            List<(Action Action, Entry Entry)> due;
            lock (_scheduled)
            {
                due = [.. _scheduled];
                _scheduled.Clear();
            }
            foreach (var (action, entry) in due)
            {
                if (includeCancelled || !entry.Cancelled)
                {
                    action();
                }
            }
        }

        internal sealed class Entry : IDisposable
        {
            public bool Cancelled { get; private set; }

            public void Dispose() => Cancelled = true;
        }
    }
}

/// <summary>The watcher on real temp folders. File-system events differ by OS (ReadDirectoryChangesW on Windows,
/// FSEvents on macOS, inotify on Linux), so these tests assert only "a callback within a generous time" and
/// "exactly one callback per settled burst", never event kinds or raw event counts.</summary>
public abstract class LibraryWatcherFolders : IDisposable
{
    private protected static readonly TimeSpan Settle = TimeSpan.FromSeconds(0.3);
    /// <summary>A failure bound only: the callback normally comes 0.3 s after the change.</summary>
    private protected static readonly TimeSpan Arrives = TimeSpan.FromSeconds(30);
    /// <summary>How long silence is waited for after a callback to say "no second one".</summary>
    private protected static readonly TimeSpan Quiet = TimeSpan.FromSeconds(2);
    /// <summary>Silence that ends the swallowing of set-up events.</summary>
    private protected static readonly TimeSpan SetupQuiet = TimeSpan.FromSeconds(1);

    private protected readonly TempDirectory _base = new("miploo-watch");
    private protected readonly SemaphoreSlim _signal = new(0);
    private protected readonly List<bool> _threads = [];
    private protected int _calls;

    protected LibraryWatcherFolders()
    {
        Directory.CreateDirectory(_base.Path);
    }

    public void Dispose()
    {
        _base.Dispose();
        _signal.Dispose();
    }

    protected string Root => Path.Combine(_base.Path, "library");

    protected string Pets => Path.Combine(Root, "pets");

    protected LibraryWatcher Watch(string? root = null) => new(root ?? Root, Settle, () =>
    {
        lock (_threads)
        {
            _threads.Add(Thread.CurrentThread.IsThreadPoolThread || Thread.CurrentThread.IsBackground);
        }
        Interlocked.Increment(ref _calls);
        _signal.Release();
    });

    protected void MakeLibrary(params string[] pets)
    {
        Directory.CreateDirectory(Pets);
        File.WriteAllText(Path.Combine(Root, "pets.json"), "{}");
        foreach (var pet in pets)
        {
            Directory.CreateDirectory(Path.Combine(Pets, pet, "walk"));
            File.WriteAllText(Path.Combine(Pets, pet, "pet.json"), "{}");
        }
    }

    protected void AssertCallback(string what)
    {
        Assert.True(_signal.Wait(Arrives, TestContext.Current.CancellationToken), $"no callback within {Arrives.TotalSeconds} s after {what}");
    }

    /// <summary>Waits for the callback of the change just made, then swallows any later one. With real file-system
    /// events, "exactly one per burst" depends on the events of a burst arriving within the settle delay, which a
    /// loaded machine does not promise; that rule is pinned with a scripted scheduler in
    /// <see cref="LibraryWatcherRulesTests"/>. Here only "it is seen" is asserted, with a failure bound.</summary>
    protected void AssertCallbackAndSettle(string what)
    {
        AssertCallback(what);
        DrainSetup();
    }

    /// <summary>Lets the events of the set-up settle and be swallowed, so a test starts from silence.</summary>
    protected void DrainSetup()
    {
        while (_signal.Wait(SetupQuiet, TestContext.Current.CancellationToken))
        {
        }
    }

    protected static void ReplaceAtomically(string path, string content)
    {
        var temp = Path.Combine(Path.GetDirectoryName(path)!, $".{Path.GetFileName(path)}-{Guid.NewGuid():N}.tmp");
        File.WriteAllText(temp, content);
        File.Move(temp, path, overwrite: true);
    }
}

public sealed class LibraryWatcherWriteTests : LibraryWatcherFolders
{
    [Fact]
    public void AnIndexWriteCallsBackOnceOnABackgroundThread()
    {
        MakeLibrary("a1");
        using var watcher = Watch();
        DrainSetup();

        ReplaceAtomically(Path.Combine(Root, "pets.json"), "{\"v\":1}");

        AssertCallbackAndSettle("a pets.json write");
        lock (_threads)
        {
            Assert.All(_threads, Assert.True);
        }
    }

    [Fact]
    public void ABurstOfFiftyWritesIsCoalesced()
    {
        MakeLibrary("a1", "b2");
        using var watcher = Watch();
        DrainSetup();

        for (var index = 0; index < 50; index++)
        {
            ReplaceAtomically(Path.Combine(Root, "pets.json"), $"{{\"v\":{index}}}");
            File.WriteAllText(Path.Combine(Pets, index % 2 == 0 ? "a1" : "b2", "pet.json"), $"{{\"v\":{index}}}");
        }

        AssertCallback("50 writes");
        DrainSetup();
        // Coalesced: far fewer callbacks than the 100 writes (a callback per write would need the writes 0.3 s
        // apart, 30 s for the burst). The exact "one per burst" is in the rules tests.
        Assert.True(Volatile.Read(ref _calls) < 10, $"{_calls} callbacks for one burst");
    }

    [Fact]
    public void AManifestSaveCallsBack()
    {
        MakeLibrary("a1");
        using var watcher = Watch();
        DrainSetup();

        ReplaceAtomically(Path.Combine(Pets, "a1", "pet.json"), "{\"v\":2}");

        AssertCallbackAndSettle("a pet.json save");
    }

    /// <summary>Frames, settings and the log written among the library's files: the watcher still calls back for the
    /// index after them. Which names count is the rules test <c>OnlyTheIndexPetFoldersAndManifestsCount</c> (frames,
    /// settings.json, the log, temp files, short names); a real watcher cannot show silence reliably, because a late
    /// notification from the set-up is indistinguishable from one for these files (CI flake, part 5).</summary>
    [Fact]
    public void OtherFilesAmongTheLibrarysLeaveTheIndexCallingBack()
    {
        MakeLibrary("a1");
        using var watcher = Watch();
        DrainSetup();

        File.WriteAllText(Path.Combine(Pets, "a1", "walk", "frame-00.png"), "x");
        File.WriteAllText(Path.Combine(Root, "settings.json"), "{}");
        File.WriteAllText(Path.Combine(Root, "miploo.log"), "line");
        ReplaceAtomically(Path.Combine(Root, "pets.json"), "{\"v\":3}");

        AssertCallbackAndSettle("a pets.json write after other files");
    }
}

public sealed class LibraryWatcherPetFolderTests : LibraryWatcherFolders
{
    [Fact]
    public void APetFolderAddedRemovedAndRenamedCallsBack()
    {
        MakeLibrary("a1");
        using var watcher = Watch();
        DrainSetup();

        Directory.CreateDirectory(Path.Combine(Pets, "n3"));
        File.WriteAllText(Path.Combine(Pets, "n3", "pet.json"), "{}");
        AssertCallbackAndSettle("a pet folder added");

        Directory.Move(Path.Combine(Pets, "n3"), Path.Combine(Pets, "m4"));
        AssertCallbackAndSettle("a pet folder renamed");

        Directory.Delete(Path.Combine(Pets, "m4"), recursive: true);
        AssertCallbackAndSettle("a pet folder deleted");
    }

    /// <summary>The Recycle Bin's Restore (and a folder dragged back in Explorer) moves a pet folder in from
    /// elsewhere on the volume.</summary>
    [Fact]
    public void APetFolderMovedBackInCallsBack()
    {
        MakeLibrary("a1");
        var outside = Path.Combine(_base.Path, "bin", "a1");
        Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
        Directory.Move(Path.Combine(Pets, "a1"), outside);
        using var watcher = Watch();
        DrainSetup();

        Directory.Move(outside, Path.Combine(Pets, "a1"));

        AssertCallbackAndSettle("a pet folder moved back in");
    }

    [Fact]
    public void NoCallbackArrivesAfterDispose()
    {
        MakeLibrary("a1");
        var watcher = Watch();
        DrainSetup();

        ReplaceAtomically(Path.Combine(Root, "pets.json"), "{\"v\":7}");
        watcher.Dispose();
        // Dispose waits for a callback in flight; whatever came before it is drained here.
        var calls = Volatile.Read(ref _calls);
        while (_signal.Wait(0, TestContext.Current.CancellationToken))
        {
        }
        ReplaceAtomically(Path.Combine(Root, "pets.json"), "{\"v\":8}");
        Directory.CreateDirectory(Path.Combine(Pets, "z9"));

        Assert.False(_signal.Wait(Quiet, TestContext.Current.CancellationToken), "a callback after Dispose");
        Assert.Equal(calls, Volatile.Read(ref _calls));
    }
}

public sealed class LibraryWatcherMissingRootTests : LibraryWatcherFolders
{
    [Fact]
    public void AMissingRootIsFollowedOnceCreated()
    {
        using var watcher = Watch();
        DrainSetup();

        MakeLibrary("a1");
        AssertCallback("the root created");
        DrainSetup();

        ReplaceAtomically(Path.Combine(Root, "pets.json"), "{\"v\":3}");
        AssertCallbackAndSettle("a write in the new root");
    }

    [Fact]
    public void ARootSeveralLevelsDownIsFollowedOnceCreated()
    {
        var deep = Path.Combine(_base.Path, "a", "b", "library");
        using var watcher = Watch(deep);
        DrainSetup();

        Directory.CreateDirectory(Path.Combine(deep, "pets"));
        File.WriteAllText(Path.Combine(deep, "pets.json"), "{}");
        AssertCallback("the deep root created");
        DrainSetup();

        ReplaceAtomically(Path.Combine(deep, "pets.json"), "{\"v\":4}");
        AssertCallbackAndSettle("a write in the deep root");
    }
}

public sealed class LibraryWatcherRecreatedRootTests : LibraryWatcherFolders
{
    /// <summary>An empty root has nothing inside to report its deletion: only the watch on its parent sees it go
    /// and come back.</summary>
    [Fact]
    public void AnEmptyRootDeletedAndCreatedAgainIsFollowed()
    {
        Directory.CreateDirectory(Root);
        using var watcher = Watch();
        DrainSetup();

        Directory.Delete(Root);
        AssertCallback("the empty root deleted");
        DrainSetup();
        Directory.CreateDirectory(Root);
        AssertCallback("the root created again");
        DrainSetup();

        File.WriteAllText(Path.Combine(Root, "pets.json"), "{}");
        AssertCallbackAndSettle("a write in the recreated root");
    }

    [Fact]
    public void AMissingPetsFolderIsFollowedOnceCreated()
    {
        Directory.CreateDirectory(Root);
        using var watcher = Watch();
        DrainSetup();

        Directory.CreateDirectory(Path.Combine(Pets, "a1"));
        File.WriteAllText(Path.Combine(Pets, "a1", "pet.json"), "{}");
        AssertCallback("pets/ created");
        DrainSetup();

        File.WriteAllText(Path.Combine(Pets, "a1", "pet.json"), "{\"v\":5}");
        AssertCallbackAndSettle("a save in the new pets/");
    }

    [Fact]
    public void ARootDeletedAndCreatedAgainIsFollowed()
    {
        MakeLibrary("a1");
        using var watcher = Watch();
        DrainSetup();

        Directory.Delete(Root, recursive: true);
        AssertCallback("the root deleted");
        DrainSetup();

        MakeLibrary("b2");
        AssertCallback("the root created again");
        DrainSetup();

        ReplaceAtomically(Path.Combine(Pets, "b2", "pet.json"), "{\"v\":6}");
        AssertCallbackAndSettle("a save in the recreated root");
    }

    /// <summary>Review p4-2 M-1: the Recycle Bin moves the root rather than deleting it. The root's own watcher
    /// follows the moved folder and says nothing; only the parent's watch sees it go. Moved back (a restore), the
    /// library is followed again.</summary>
    [Fact]
    public void ARootMovedAwayAndBackIsFollowed()
    {
        MakeLibrary("a1");
        var bin = Path.Combine(_base.Path, "bin");
        Directory.CreateDirectory(bin);
        using var watcher = Watch();
        DrainSetup();

        Directory.Move(Root, Path.Combine(bin, "library"));
        AssertCallback("the root moved away");
        DrainSetup();

        Directory.Move(Path.Combine(bin, "library"), Root);
        AssertCallback("the root moved back");
        DrainSetup();

        ReplaceAtomically(Path.Combine(Pets, "a1", "pet.json"), "{\"v\":7}");
        AssertCallbackAndSettle("a save in the restored root");
    }
}

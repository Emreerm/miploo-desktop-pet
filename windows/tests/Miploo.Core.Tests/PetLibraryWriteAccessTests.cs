namespace Miploo.Core.Tests;

/// <summary>Port-only tests for the two follow-ups of the Task 6 review.
/// <list type="bullet">
/// <item>M1: crash recovery under the library lock assumes every writer holds the lock, so a store from
/// <see cref="PetLibrary.Store"/> is read-only, a store from <see cref="PetLibrary.Writing{T}"/> or
/// <see cref="PetLibrary.AddPetIfEmpty"/> writes only during that call, and writing without the library is the
/// explicit <see cref="PetStore.WithCallerLocking(string, IChangeSignal?, Action{Exception}?)"/>.</item>
/// <item>M2: a change signal that throws after a change is on disk never turns that change into a failure; the
/// exception goes to the <c>SignalFailed</c> hook.</item>
/// </list></summary>
public sealed class PetLibraryWriteAccessTests : IDisposable
{
    private readonly TempDirectory _base = new("PetLibraryWriteAccessTests");

    public void Dispose() => _base.Dispose();

    private string Root => Path.Combine(_base.Path, "library");

    private PetLibrary MakeLibrary(IChangeSignal? signal = null, Action<Exception>? signalFailed = null) =>
        new(Root, new TestRecycleBin(Path.Combine(_base.Path, "bin")), signal ?? new CountingSignal(),
            FileLock.DefaultTimeout)
        {
            SignalFailed = signalFailed,
        };

    private static RgbaImage Frame(byte marker) => new(2, 2, fill: (marker, 0, 0, 255));

    private static List<RgbaImage> Frames(int count, byte first) =>
        Enumerable.Range(0, count).Select(i => Frame((byte)(first + i))).ToList();

    private static void SaveWalk(PetStore store) =>
        store.SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [], scale: 1, frameCountHint: null);

    /// <summary>Every write method of a store, by name.</summary>
    private static readonly (string Name, Action<PetStore> Write)[] Writes =
    [
        ("SaveAction", SaveWalk),
        ("SaveAction(encoded)", store => store.SaveAction(PetAction.Sit, PetStore.Encode(Frame(2), Frames(2, first: 10)),
                                                           excluded: [], scale: 1, frameCountHint: null)),
        ("SetScale", store => store.SetScale(0.5, PetAction.Walk)),
        ("SetExcludedFrames", store => store.SetExcludedFrames([0], PetAction.Walk)),
        ("RemoveAction", store => store.RemoveAction(PetAction.Walk)),
    ];

    private static List<string> Entries(string folder) =>
        Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(folder, path)).Order(StringComparer.Ordinal).ToList();

    // M1: who may write

    [Fact]
    public void AStoreFromTheLibraryIsReadOnly()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        library.Writing(pet.Id, SaveWalk);
        var store = library.Store(pet.Id);
        var before = Entries(store.Root);
        var manifest = store.LoadManifest();

        Assert.True(store.IsReadOnly);
        foreach (var (name, write) in Writes)
        {
            var error = Assert.Throws<InvalidOperationException>(() => write(store));
            Assert.True(error.Message.Contains("read-only", StringComparison.Ordinal), $"{name}: {error.Message}");
        }

        Assert.Equal(before, Entries(store.Root));
        Assert.Equal(manifest, store.LoadManifest());
        Assert.Equal(3, store.LoadFrames(PetAction.Walk).Count); // reading still works
    }

    /// <summary>The read-only check comes first: even a write that would fail its own checks (too few frames) or
    /// touch nothing (an action never saved) is refused as a write.</summary>
    [Fact]
    public void AReadOnlyStoreRefusesBeforeAnyOtherCheck()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        var store = library.Store(pet.Id);
        Assert.Throws<InvalidOperationException>(() =>
            store.SaveAction(PetAction.Walk, Frame(1), Frames(1, first: 1), excluded: [], scale: 1, frameCountHint: null));
        Assert.Throws<InvalidOperationException>(() => store.SetScale(2, PetAction.Run));
        Assert.Throws<InvalidOperationException>(() => store.RemoveAction(PetAction.Run));
        Assert.False(Directory.Exists(store.Root), "nothing was created");
    }

    [Fact]
    public void TheStoreInsideWritingWritesUntilTheCallReturns()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        var kept = library.Writing(pet.Id, store =>
        {
            Assert.False(store.IsReadOnly);
            foreach (var (_, write) in Writes)
            {
                write(store);
            }
            return store;
        });

        Assert.True(kept.IsReadOnly);
        foreach (var (name, write) in Writes)
        {
            var error = Assert.Throws<InvalidOperationException>(() => write(kept));
            Assert.True(error.Message.Contains("after that call returned", StringComparison.Ordinal), $"{name}: {error.Message}");
        }
        Assert.Equal(["sit"], library.Store(pet.Id).LoadManifest().Actions.Keys);
    }

    [Fact]
    public void TheStoreInsideAddPetIfEmptyWritesOnlyWhileFilling()
    {
        var library = MakeLibrary();
        PetStore? kept = null;
        var record = library.AddPetIfEmpty("Kedi", store =>
        {
            Assert.False(store.IsReadOnly);
            SaveWalk(store);
            kept = store;
        });

        Assert.NotNull(record);
        Assert.NotNull(kept);
        Assert.True(kept.IsReadOnly);
        Assert.Throws<InvalidOperationException>(() => kept.SetScale(0.5, PetAction.Walk));
        Assert.Equal(3, library.Store(record.Id).LoadFrames(PetAction.Walk).Count);
    }

    [Fact]
    public void ACallerLockingStoreWrites()
    {
        var folder = Path.Combine(_base.Path, "own");
        var store = PetStore.WithCallerLocking(folder);
        Assert.False(store.IsReadOnly);
        foreach (var (_, write) in Writes)
        {
            write(store);
        }
        Assert.Equal(["sit"], store.LoadManifest().Actions.Keys);
    }

    // M2: a throwing signal never fails a committed change

    private sealed class ThrowingSignal : IChangeSignal
    {
        public int Posts { get; private set; }

        public void Post()
        {
            Posts += 1;
            throw new InvalidOperationException($"signal broke ({Posts})");
        }
    }

    /// <summary>Every library change that writes the index, run with a signal that throws: the call returns, the
    /// change is on disk, the signal was posted once and the hook got its exception.</summary>
    [Theory]
    [InlineData("AddPet")]
    [InlineData("Rename")]
    [InlineData("SetHidden")]
    [InlineData("Remove")]
    [InlineData("DefaultPet")]
    [InlineData("AddPetIfEmpty")]
    [InlineData("Pets (repair)")]
    public void AThrowingSignalNeverFailsACommittedChange(string operation)
    {
        var setup = MakeLibrary();
        var existing = operation is "DefaultPet" or "AddPetIfEmpty" or "Pets (repair)" ? null : setup.AddPet("Kedi");
        if (operation == "Pets (repair)")
        {
            var orphan = PetStore.WithCallerLocking(Path.Combine(Root, "pets", "pet-0rphan00"));
            SaveWalk(orphan);
        }
        var signal = new ThrowingSignal();
        var failures = new List<Exception>();
        var library = MakeLibrary(signal, failures.Add);

        Func<bool> committed;
        switch (operation)
        {
            case "AddPet":
                var added = library.AddPet("Boncuk");
                committed = () => library.Pets().Select(pet => pet.Id).SequenceEqual([existing!.Id, added.Id]);
                break;
            case "Rename":
                library.Rename(existing!.Id, "Tarçın");
                committed = () => library.Pets().Single().Name == "Tarçın";
                break;
            case "SetHidden":
                library.SetHidden(true, existing!.Id);
                committed = () => library.Pets().Single().Hidden;
                break;
            case "Remove":
                library.Remove(existing!.Id);
                committed = () => library.Pets().Count == 0 && !Directory.Exists(Path.Combine(Root, "pets", existing.Id));
                break;
            case "DefaultPet":
                var created = library.DefaultPet(createIfNone: true);
                committed = () => created is not null && library.Pets().Single() == created;
                break;
            case "AddPetIfEmpty":
                var filled = library.AddPetIfEmpty("Boncuk", SaveWalk);
                committed = () => filled is not null && library.Pets().Single() == filled
                                  && library.Store(filled.Id).LoadFrames(PetAction.Walk).Count == 3;
                break;
            default:
                var adopted = library.Pets();
                committed = () => adopted.Single().Id == "pet-0rphan00" && library.Pets().SequenceEqual(adopted);
                break;
        }

        Assert.True(committed(), operation);
        Assert.Equal(1, signal.Posts);
        var failure = Assert.Single(failures);
        Assert.Equal("signal broke (1)", failure.Message);
    }

    /// <summary>A change that fails after a repair was written keeps its own exception: the signal posted for the
    /// repair cannot replace it.</summary>
    [Fact]
    public void AThrowingSignalDoesNotReplaceTheChangesOwnError()
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "pets.json"), "not json");
        var signal = new ThrowingSignal();
        var failures = new List<Exception>();
        var library = MakeLibrary(signal, failures.Add);

        var error = Assert.Throws<PetLibraryException>(() => library.Rename("pet-missing0", "Kedi"));

        Assert.Equal(PetLibraryErrorKind.UnknownPet, error.Error.Kind);
        Assert.Equal(1, signal.Posts); // the corrupt index was set aside and rewritten
        Assert.Single(failures);
    }

    [Fact]
    public void PostChangedNeverThrows()
    {
        var signal = new ThrowingSignal();
        var failures = new List<Exception>();
        var library = MakeLibrary(signal, failures.Add);
        var pet = library.AddPet("Kedi");
        Assert.Single(failures);

        library.Writing(pet.Id, store =>
        {
            SaveWalk(store);
            store.PostChanged();
        });
        library.Store(pet.Id).PostChanged();
        Assert.Equal(3, failures.Count); // library stores report to the library's hook

        var ownFailures = new List<Exception>();
        var own = PetStore.WithCallerLocking(Path.Combine(_base.Path, "own"), signal, ownFailures.Add);
        own.PostChanged();
        Assert.Single(ownFailures);
        PetStore.WithCallerLocking(Path.Combine(_base.Path, "own"), signal).PostChanged(); // no hook: ignored
        Assert.Equal(5, signal.Posts);
    }

    [Fact]
    public void AThrowingHookIsIgnoredToo()
    {
        var library = MakeLibrary(new ThrowingSignal(), _ => throw new InvalidOperationException("hook broke"));
        var pet = library.AddPet("Kedi");
        library.Store(pet.Id).PostChanged();
        Assert.Equal("Kedi", library.Pets().Single().Name);
    }

    /// <summary>Without a hook the exception is dropped and the change still stands.</summary>
    [Fact]
    public void WithoutAHookTheChangeStillStands()
    {
        var library = MakeLibrary(new ThrowingSignal());
        var pet = library.AddPet("Kedi");
        Assert.Equal([pet], library.Pets());
    }

    // Final review M3: an async body is refused as soon as it returns

    /// <summary>A context of the caller's own (as a UI thread has), to check that the library puts it back.</summary>
    private sealed class CallerContext : SynchronizationContext;

    private static void WithCallerContext(Action test)
    {
        var before = SynchronizationContext.Current;
        var caller = new CallerContext();
        SynchronizationContext.SetSynchronizationContext(caller);
        try
        {
            test();
            Assert.Same(caller, SynchronizationContext.Current);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    [Fact]
    public void AnAsyncWritingBodyThrowsWhenItReturns()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        WithCallerContext(() =>
        {
            // Binds as Writing<Task>: the lock would be released at the await. The task is never awaited here, since
            // the call throws before returning it.
            var error = Assert.Throws<InvalidOperationException>(() =>
            {
                _ = library.Writing(pet.Id, async store => await Task.Yield());
            });
            Assert.Contains("must be synchronous", error.Message, StringComparison.Ordinal);

            Assert.Throws<InvalidOperationException>(() =>
            {
                _ = library.Writing(pet.Id, async store =>
                {
                    await Task.Yield();
                    return 1;
                });
            });
            Assert.Throws<InvalidOperationException>(() =>
            {
                _ = library.Writing(pet.Id, store => new ValueTask<int>(1));
            });
            Assert.Throws<InvalidOperationException>(() =>
            {
                _ = library.Writing(pet.Id, store => ValueTask.CompletedTask);
            });
        });
        Assert.Equal([pet], library.Pets());
    }

    [Fact]
    public void AnAsyncVoidWritingBodyThrowsWhenItReturns()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        WithCallerContext(() =>
        {
            Action<PetStore> body = async store => await Task.Yield();
            var error = Assert.Throws<InvalidOperationException>(() => library.Writing(pet.Id, body));
            Assert.Contains("must be synchronous", error.Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void AnAsyncFillingThrowsAndAddsNothing()
    {
        var library = MakeLibrary();
        WithCallerContext(() =>
        {
            // Action<PetStore>: the lambda becomes async void.
            Assert.Throws<InvalidOperationException>(() => library.AddPetIfEmpty("Kedi", async store => await Task.Yield()));
        });
        Assert.Empty(library.Pets());
        Assert.All(Directory.EnumerateFileSystemEntries(Root), path =>
            Assert.False(Path.GetFileName(path).StartsWith(".adding-", StringComparison.Ordinal), path));
    }

    [Fact]
    public void ASynchronousBodyStillWorksAndTheCallersContextComesBack()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        WithCallerContext(() =>
        {
            Assert.Equal(3, library.Writing(pet.Id, store =>
            {
                SaveWalk(store);
                return store.LoadFrames(PetAction.Walk).Count;
            }));
            Assert.Throws<IOException>(() => library.Writing(pet.Id, _ => throw new IOException("body failed")));
        });
        Assert.Equal(3, library.Store(pet.Id).LoadFrames(PetAction.Walk).Count);
    }

    // Final review M2: GridImporter refuses a read-only store loudly

    private static GridRow Row(PetAction action, int frames, byte marker)
    {
        var sheet = new ProcessedSheet(Frames(frames, marker), detectedCount: frames, usedEqualSplit: false);
        return new GridRow(action, Frame((byte)(marker + 100)), SheetResult.Success(sheet));
    }

    [Fact]
    public void GridImporterRefusesAReadOnlyStoreInsteadOfReportingFailedRows()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        library.Writing(pet.Id, SaveWalk);
        var kept = library.Writing(pet.Id, store => store);
        var before = Entries(library.Store(pet.Id).Root);
        GridRow[] rows = [Row(PetAction.Walk, 4, marker: 10), Row(PetAction.Sit, 3, marker: 40)];
        Dictionary<PetAction, IReadOnlyCollection<int>> none = [];

        foreach (var store in new[] { library.Store(pet.Id), kept })
        {
            var errors = new List<Exception>();
            var error = Assert.Throws<InvalidOperationException>(
                () => GridImporter.Save(rows, none, store, onSaveError: (_, failure) => errors.Add(failure)));
            Assert.Contains("read-only", error.Message, StringComparison.Ordinal);
            Assert.Empty(errors);
            Assert.Throws<InvalidOperationException>(() => GridImporter.SaveRow(rows[1], [], store));
        }
        Assert.Equal(before, Entries(library.Store(pet.Id).Root));
        Assert.Equal(["walk"], library.Store(pet.Id).LoadManifest().Actions.Keys);
    }

    [Fact]
    public void GridImporterPreparesFromAReadOnlyStoreAndSavesInsideWriting()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        GridRow[] rows = [Row(PetAction.Walk, 4, marker: 10), Row(PetAction.Sit, 3, marker: 40)];
        Dictionary<PetAction, IReadOnlyCollection<int>> none = [];

        var prepared = GridImporter.Prepare(rows, none, library.Store(pet.Id));
        var outcome = library.Writing(pet.Id, store => GridImporter.Save(rows, none, store, prepared));

        Assert.Equal([PetAction.Walk, PetAction.Sit], outcome.Saved);
        Assert.Empty(outcome.Skipped);
    }
}

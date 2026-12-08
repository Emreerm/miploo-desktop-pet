namespace Miploo.Core.Tests;

/// <summary>Fix round 1: a save interrupted at every step (a simulated crash skips all clean-up, as a dead process
/// would), sets that recovery must resolve, and the minor findings M3-M8 that can be tested on any platform.</summary>
public sealed class PetStoreCrashTests : IDisposable
{
    private readonly TempDirectory _root = new("PetStoreCrashTests");

    public void Dispose() => _root.Dispose();

    private string RootPath => _root.Path;

    private static RgbaImage Frame(byte marker)
    {
        var img = new RgbaImage(4, 4, fill: (0, 0, 0, 0));
        img.SetPixel(0, 0, (marker, 10, 20, 255));
        return img;
    }

    private static List<RgbaImage> Frames(int count, byte first) =>
        Enumerable.Range(0, count).Select(i => Frame((byte)(first + i))).ToList();

    private PetStore Store(IPetStoreFaults? faults = null) => PetStore.WithCallerLocking(RootPath, changeSignal: null, faults);

    private List<string> RootEntries() =>
        Directory.EnumerateFileSystemEntries(RootPath).Select(path => Path.GetFileName(path)!)
            .Order(StringComparer.Ordinal).ToList();

    private string[] Hidden() => RootEntries().Where(name => name.StartsWith('.')).ToArray();

    /// <summary>The pet on disk agrees with its manifest: every listed action has exactly its frameCount frame
    /// files, and every action folder is listed.</summary>
    private void AssertConsistent(PetStore store)
    {
        var manifest = store.LoadManifest();
        foreach (var action in PetAction.AllCases)
        {
            var folder = Path.Combine(RootPath, action.RawValue);
            if (!manifest.Actions.TryGetValue(action.RawValue, out var entry))
            {
                Assert.False(Directory.Exists(folder), $"{action} folder without a manifest entry");
                continue;
            }
            Assert.Equal(entry.FrameCount, Directory.GetFiles(folder, "frame-*.png").Length);
            Assert.Equal(entry.FrameCount, store.LoadAllFrames(action).Count);
        }
    }

    // I1: a crash at each step of re-saving an existing action

    /// <summary>Step names (the enum is internal): crash just before that step.</summary>
    public static TheoryData<string, bool> CrashPoints => new()
    {
        { nameof(PetStoreStep.WriteManifest), false }, // staging complete
        { nameof(PetStoreStep.MoveAside), false },     // new manifest temp written
        { nameof(PetStoreStep.MoveIn), false },        // old folder moved aside
        { nameof(PetStoreStep.ReplaceManifest), true }, // new folder moved in
        { nameof(PetStoreStep.RetireOld), true },      // pet.json replaced, old folder not yet retired
    };

    [Theory]
    [MemberData(nameof(CrashPoints))]
    public void ACrashWhileReplacingAnActionLeavesOneWholeVersion(string step, bool newVersionWins)
    {
        Store().SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [1], scale: 1, frameCountHint: null);

        Assert.Throws<SimulatedCrash>(() =>
            Store(new CrashAt(Enum.Parse<PetStoreStep>(step))).SaveAction(PetAction.Walk, Frame(2), Frames(5, first: 50), excluded: [0, 4],
                                                scale: 1, frameCountHint: 6));

        var store = Store(); // the next run of the app
        AssertConsistent(store);
        var entry = store.LoadManifest().Actions["walk"];
        if (newVersionWins)
        {
            Assert.Equal(new ActionManifest(5, [0, 4], 1, 9, 6), entry);
            Assert.Equal(Frames(5, first: 50), store.LoadAllFrames(PetAction.Walk));
        }
        else
        {
            Assert.Equal(new ActionManifest(3, [1], 1, 9, null), entry);
            Assert.Equal(Frames(3, first: 100), store.LoadAllFrames(PetAction.Walk));
        }
        Assert.Empty(Hidden());
    }

    [Theory]
    [MemberData(nameof(CrashPoints))]
    public void ACrashWhileAddingANewActionLeavesItWholeOrAbsent(string step, bool unused)
    {
        _ = unused;
        Store().SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [], scale: 1, frameCountHint: null);

        try
        {
            Store(new CrashAt(Enum.Parse<PetStoreStep>(step))).SaveAction(PetAction.Sit, Frame(2), Frames(4, first: 50), excluded: [],
                                                scale: 0.8, frameCountHint: null);
        }
        catch (SimulatedCrash)
        {
            // Some steps (moving an existing folder aside) do not happen for a new action.
        }

        var store = Store();
        AssertConsistent(store);
        Assert.Equal(Frames(3, first: 100), store.LoadAllFrames(PetAction.Walk));
        Assert.Empty(Hidden());
    }

    [Fact]
    public void ASaveFinishesAnInterruptedSaveBeforeItWrites()
    {
        Store().SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [], scale: 1, frameCountHint: null);
        Assert.Throws<SimulatedCrash>(() =>
            Store(new CrashAt(PetStoreStep.ReplaceManifest)).SaveAction(
                PetAction.Walk, Frame(2), Frames(4, first: 50), excluded: [], scale: 1, frameCountHint: null));

        var store = Store();
        store.SaveAction(PetAction.Sit, Frame(1), Frames(2, first: 10), excluded: [], scale: 1, frameCountHint: null);

        AssertConsistent(store);
        Assert.Equal(4, store.LoadManifest().Actions["walk"].FrameCount);
        Assert.Equal(["pet.json", "sit", "walk"], RootEntries());
    }

    [Fact]
    public void AWriteRefusesToRunOverASaveThatCannotBeResolved()
    {
        Store().SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [], scale: 1, frameCountHint: null);
        Assert.Throws<SimulatedCrash>(() =>
            Store(new CrashAt(PetStoreStep.ReplaceManifest)).SaveAction(
                PetAction.Walk, Frame(2), Frames(4, first: 50), excluded: [], scale: 1, frameCountHint: null));
        // Something sits where pet.json must go, so rolling forward fails (a held file on Windows, in effect).
        var manifest = Path.Combine(RootPath, "pet.json");
        File.Move(manifest, manifest + ".aside");
        Directory.CreateDirectory(manifest);

        var store = Store();
        Assert.Throws<IOException>(() => store.SetScale(0.5, PetAction.Walk));
        Assert.Throws<IOException>(() => store.RemoveAction(PetAction.Walk));
        Assert.Throws<IOException>(() =>
            store.SaveAction(PetAction.Sit, Frame(1), Frames(2, first: 10), excluded: [], scale: 1, frameCountHint: null));
        _ = store.LoadManifest(); // reads still work

        Directory.Delete(manifest);
        File.Move(manifest + ".aside", manifest);
        AssertConsistent(store);
        Assert.Equal(4, store.LoadManifest().Actions["walk"].FrameCount);
    }

    // I2: an -old- folder that could not be retired

    [Fact]
    public void AnOldFolderThatCouldNotBeRetiredIsNotRestoredAfterRemoveAction()
    {
        Store().SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [], scale: 1, frameCountHint: null);
        Store(new FailAt(PetStoreStep.RetireOld)).SaveAction(
            PetAction.Walk, Frame(2), Frames(4, first: 50), excluded: [], scale: 1, frameCountHint: null);
        Assert.Single(Hidden(), name => name.StartsWith(".walk-old-", StringComparison.Ordinal));

        var store = Store();
        store.RemoveAction(PetAction.Walk);

        AssertConsistent(store);
        Assert.False(store.LoadManifest().Actions.ContainsKey("walk"));
        Assert.Equal(["pet.json"], RootEntries());
    }

    [Fact]
    public void RemoveActionRetiresStrayOldFoldersOfAMissingAction()
    {
        var store = Store();
        store.SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [], scale: 1, frameCountHint: null);
        Directory.Delete(Path.Combine(RootPath, "walk"), recursive: true);
        var stray = Path.Combine(RootPath, $".walk-old-{Guid.NewGuid():D}");
        Directory.CreateDirectory(stray);

        store.RemoveAction(PetAction.Walk);

        Assert.Equal(["pet.json"], RootEntries());
        Assert.False(store.LoadManifest().Actions.ContainsKey("walk"));
    }

    [Fact]
    public void AStrayOldFolderNeverTurnsACrashIntoATie()
    {
        Store().SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [], scale: 1, frameCountHint: null);
        // A stray -old- folder from a retire that failed earlier.
        Store(new FailAt(PetStoreStep.RetireOld)).SaveAction(
            PetAction.Walk, Frame(2), Frames(4, first: 50), excluded: [], scale: 1, frameCountHint: null);
        // Then a crash between moving the current walk aside and moving the new one in.
        Assert.Throws<SimulatedCrash>(() =>
            Store(new CrashAt(PetStoreStep.MoveIn)).SaveAction(
                PetAction.Walk, Frame(3), Frames(5, first: 10), excluded: [], scale: 1, frameCountHint: null));

        var store = Store();
        AssertConsistent(store);
        Assert.Equal(Frames(4, first: 50), store.LoadAllFrames(PetAction.Walk));
        Assert.Empty(Hidden());
    }

    [Fact]
    public void RetiringRenamesBeforeDeleting()
    {
        var store = Store();
        store.SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [], scale: 1, frameCountHint: null);
        var old = Path.Combine(RootPath, $".walk-old-{Guid.NewGuid():D}");
        Directory.CreateDirectory(old);

        Assert.True(PetFolder.TryRetire(RootPath, PetAction.Walk, old, retry: false));

        Assert.False(Directory.Exists(old));
        Assert.Empty(Hidden());
    }

    // M5: non-finite scales

    [Fact]
    public void NonFiniteOrNonPositiveScalesAreStoredAsOne()
    {
        var store = Store();
        store.SaveAction(PetAction.Sit, Frame(1), Frames(2, first: 10), excluded: [], scale: double.NaN, frameCountHint: null);
        Assert.Equal(1.0, store.LoadManifest().Actions["sit"].Scale);
        store.SetScale(double.PositiveInfinity, PetAction.Sit);
        Assert.Equal(1.0, store.LoadManifest().Actions["sit"].Scale);
        store.SetScale(-2, PetAction.Sit);
        Assert.Equal(1.0, store.LoadManifest().Actions["sit"].Scale);
        store.SetScale(0.6, PetAction.Sit);
        Assert.Equal(0.6, store.LoadManifest().Actions["sit"].Scale);
        AssertConsistent(store);
    }

    [Fact]
    public void PlaybackValuesFallBackLikeTheMacApp()
    {
        Assert.Equal(1, new ActionManifest(6, [], -1, 0, null).PlaybackScale);
        Assert.Equal(1, new ActionManifest(6, [], double.NaN, 0, null).PlaybackScale);
        Assert.Equal(1.3, new ActionManifest(6, [], 1.3, 0, null).PlaybackScale);
        Assert.Equal(PetAction.Sleep.DefaultFps, new ActionManifest(6, [], 1, 0, null).PlaybackFps(PetAction.Sleep));
        Assert.Equal(PetAction.Run.DefaultFps,
                     new ActionManifest(6, [], 1, double.PositiveInfinity, null).PlaybackFps(PetAction.Run));
        Assert.Equal(7, new ActionManifest(6, [], 1, 7, null).PlaybackFps(PetAction.Run));
    }

    // M6: the time bump never gives up silently

    [Fact]
    public void ATimeBumpThatDoesNotStickFailsTheWrite()
    {
        Directory.CreateDirectory(RootPath);
        var file = Path.Combine(RootPath, "probe");
        File.WriteAllText(file, "x");
        var replaced = File.GetLastWriteTimeUtc(file) + TimeSpan.FromHours(1);

        Assert.Throws<IOException>(() => PetFolder.MakeLaterThan(file, replaced, (_, _) => { }));
        PetFolder.MakeLaterThan(file, replaced, File.SetLastWriteTimeUtc);
        Assert.True(File.GetLastWriteTimeUtc(file) > replaced);
    }

    // M8: a reader in the same process during the swap

    [Fact]
    public void AReaderDuringASwapWaitsInsteadOfMissingFrames()
    {
        Store().SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [], scale: 1, frameCountHint: null);
        using var paused = new PauseAt(PetStoreStep.MoveIn);
        var writer = new Thread(() => Store(paused).SaveAction(
            PetAction.Walk, Frame(2), Frames(3, first: 50), excluded: [], scale: 1, frameCountHint: null));
        writer.Start();
        Assert.True(paused.Reached.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(Path.Combine(RootPath, "walk")), "the walk is aside while the writer pauses");

        IReadOnlyList<RgbaImage>? read = null;
        Exception? failure = null;
        var reader = new Thread(() =>
        {
            try
            {
                read = Store().LoadAllFrames(PetAction.Walk);
            }
            catch (Exception error)
            {
                failure = error;
            }
        });
        reader.Start();
        Thread.Sleep(100);
        paused.Release.Set();
        writer.Join();
        reader.Join();

        Assert.Null(failure);
        Assert.Equal(Frames(3, first: 50), read);
    }

    private sealed class SimulatedCrash() : Exception("simulated crash");

    private sealed class CrashAt(PetStoreStep step) : IPetStoreFaults
    {
        public void Before(PetStoreStep current)
        {
            if (current == step)
            {
                throw new SimulatedCrash();
            }
        }

        public bool IsCrash(Exception error) => error is SimulatedCrash;
    }

    private sealed class FailAt(PetStoreStep step) : IPetStoreFaults
    {
        public void Before(PetStoreStep current)
        {
            if (current == step)
            {
                throw new IOException($"injected failure before {current}");
            }
        }

        public bool IsCrash(Exception error) => false;
    }

    private sealed class PauseAt(PetStoreStep step) : IPetStoreFaults, IDisposable
    {
        public ManualResetEventSlim Reached { get; } = new();

        public ManualResetEventSlim Release { get; } = new();

        public void Before(PetStoreStep current)
        {
            if (current == step)
            {
                Reached.Set();
                Release.Wait(TimeSpan.FromSeconds(10));
            }
        }

        public bool IsCrash(Exception error) => false;

        public void Dispose()
        {
            Release.Set();
            Reached.Dispose();
            Release.Dispose();
        }
    }
}

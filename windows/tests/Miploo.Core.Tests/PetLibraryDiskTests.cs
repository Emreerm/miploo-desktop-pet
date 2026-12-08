using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Miploo.Core.Tests;

/// <summary>Port-only tests of the library: the <c>pets.json</c> format shared with the Mac app, ids that must be safe
/// Windows folder names, the lock (re-entrancy, timeout, signal after unlock), the N1 follow-up from the Task 5
/// review, and clean-up of what a crashed library write leaves behind.</summary>
public sealed class PetLibraryDiskTests : IDisposable
{
    private readonly TempDirectory _base = new("PetLibraryDiskTests");
    private readonly CountingSignal _signal = new();

    public void Dispose() => _base.Dispose();

    private string Root => Path.Combine(_base.Path, "library");

    private string IndexPath => Path.Combine(Root, "pets.json");

    private string LockPath => Path.Combine(Root, "pets.lock");

    private PetLibrary MakeLibrary(TimeSpan? lockTimeout = null, IChangeSignal? signal = null) =>
        new(Root, new TestRecycleBin(Path.Combine(_base.Path, "bin")), signal ?? _signal,
            lockTimeout ?? FileLock.DefaultTimeout);

    private void WriteIndex(string text)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllBytes(IndexPath, Encoding.UTF8.GetBytes(text));
    }

    private List<string> CorruptCopies() =>
        Directory.EnumerateFiles(Root).Select(path => Path.GetFileName(path)!)
            .Where(name => name.StartsWith("pets.json.corrupt-", StringComparison.Ordinal)).ToList();

    private List<string> RootEntries() =>
        Directory.EnumerateFileSystemEntries(Root).Select(path => Path.GetFileName(path)!)
            .Order(StringComparer.Ordinal).ToList();

    private static RgbaImage Frame(byte marker) => new(2, 2, fill: (marker, 0, 0, 255));

    private static List<RgbaImage> Frames(int count, byte first) =>
        Enumerable.Range(0, count).Select(i => Frame((byte)(first + i))).ToList();

    private static PetLibraryError LibraryError(Action action) => Assert.Throws<PetLibraryException>(action).Error;

    // pets.json as the Mac app writes it

    /// <summary>The exact bytes Swift's <c>JSONEncoder</c> writes (<c>[.prettyPrinted, .sortedKeys]</c>): a space before
    /// every colon, <c>/</c> escaped as <c>\/</c>, non-ASCII names as literal UTF-8. A clean read writes nothing.</summary>
    [Fact]
    public void ReadsTheIndexExactlyAsTheMacAppWritesIt()
    {
        const string mac = "{\n  \"pets\" : [\n    {\n      \"hidden\" : false,\n      \"id\" : \"pet-1a2b3c4d\",\n"
                           + "      \"name\" : \"Tarçın\"\n    },\n    {\n      \"hidden\" : true,\n"
                           + "      \"id\" : \"pet-5e6f7a8b\",\n      \"name\" : \"Çomar \\/ Boncuk\"\n    }\n  ],\n"
                           + "  \"version\" : 1\n}";
        WriteIndex(mac);
        Directory.CreateDirectory(Path.Combine(Root, "pets", "pet-1a2b3c4d"));

        var library = MakeLibrary();
        Assert.Equal([new PetRecord("pet-1a2b3c4d", "Tarçın", Hidden: false),
                      new PetRecord("pet-5e6f7a8b", "Çomar / Boncuk", Hidden: true)], library.Pets());
        Assert.Equal(mac, File.ReadAllText(IndexPath));
        Assert.False(File.Exists(LockPath));
        Assert.Equal(0, _signal.Posts);
    }

    [Fact]
    public void ReadsTheMacAppsEmptyIndex()
    {
        WriteIndex("{\n  \"pets\" : [\n\n  ],\n  \"version\" : 1\n}");
        Assert.Empty(MakeLibrary().Pets());
        Assert.False(File.Exists(LockPath));
    }

    /// <summary>Unknown keys (in the file and in a record) are ignored on read and dropped by the next write, as in
    /// Swift. A UTF-8 BOM is accepted, like <c>pet.json</c>.</summary>
    [Fact]
    public void UnknownKeysAreIgnoredAndABomIsAccepted()
    {
        WriteIndex("\uFEFF{\"extra\":{\"a\":[1]},\"version\":1,\"pets\":[{\"id\":\"kedi\",\"color\":\"red\","
                   + "\"name\":\"Kedi\",\"hidden\":false}]}");
        var library = MakeLibrary();
        Assert.Equal([new PetRecord("kedi", "Kedi", Hidden: false)], library.Pets());

        library.SetHidden(true, "kedi");
        var text = File.ReadAllText(IndexPath);
        Assert.DoesNotContain("extra", text, StringComparison.Ordinal);
        Assert.DoesNotContain("color", text, StringComparison.Ordinal);
    }

    /// <summary>Writes indented with <c>\n</c>, keys sorted, UTF-8 without a BOM and every non-ASCII character
    /// (emoji included) literal, so the Mac app reads the file back unchanged.</summary>
    [Fact]
    public void WritesIndentedSortedUtf8WithoutABomAndLiteralNonAscii()
    {
        var library = MakeLibrary();
        var first = library.AddPet("Tarçın");
        var second = library.AddPet("Kedi \U0001F63A \"q\" \\ a/b");

        var bytes = File.ReadAllBytes(IndexPath);
        Assert.Equal((byte)'{', bytes[0]);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.DoesNotContain('\r', text);
        Assert.Contains("\n  \"pets\": [\n    {\n      \"hidden\": false,", text, StringComparison.Ordinal);
        Assert.Contains("\"name\": \"Tarçın\"", text, StringComparison.Ordinal);
        Assert.Contains("\"name\": \"Kedi \U0001F63A \\\"q\\\" \\\\ a/b\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u", text, StringComparison.Ordinal);

        using var document = JsonDocument.Parse(bytes);
        Assert.Equal(["pets", "version"], document.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["hidden", "id", "name"],
                     document.RootElement.GetProperty("pets")[0].EnumerateObject().Select(p => p.Name));
        Assert.Equal([first, second], MakeLibrary().Pets());
    }

    /// <summary>Control characters a stored name may still hold (written before the rules) are escaped, never
    /// written raw; they read back unchanged.</summary>
    [Fact]
    public void ControlCharactersInOldNamesAreEscaped()
    {
        WriteIndex("{\"version\":1,\"pets\":[{\"id\":\"kedi\",\"name\":\"Ke\\ndi\\u0001\\t\",\"hidden\":false}]}");
        var library = MakeLibrary();
        library.SetHidden(true, "kedi");

        var text = File.ReadAllText(IndexPath);
        Assert.Contains("\"Ke\\ndi\\u0001\\t\"", text, StringComparison.Ordinal);
        Assert.Equal("Ke\ndi\u0001\t", MakeLibrary().Pets()[0].Name);
    }

    [Fact]
    public void TheVersionIsCheckedBeforeAnythingElse()
    {
        const string newer = """{"version":3,"pets":"not a list"}""";
        WriteIndex(newer);
        Assert.Equal(PetLibraryError.UnsupportedVersion(3), LibraryError(() => MakeLibrary().Pets()));
        Assert.Equal(newer, File.ReadAllText(IndexPath));
        Assert.Empty(CorruptCopies());
    }

    [Theory]
    [InlineData("""{"pets":[]}""")]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":1,"pets":[{"id":"kedi","name":"Kedi"}]}""")]
    [InlineData("""{"version":1,"pets":[{"id":"kedi","name":7,"hidden":false}]}""")]
    [InlineData("""{"version":"1","pets":[]}""")]
    [InlineData("""[]""")]
    [InlineData("")]
    public void IndexesThatDoNotDecodeAreSetAside(string text)
    {
        WriteIndex(text);
        Assert.Empty(MakeLibrary().Pets());
        var corrupt = CorruptCopies();
        Assert.Single(corrupt);
        Assert.Equal(text, File.ReadAllText(Path.Combine(Root, corrupt[0])));
        Assert.Equal("{\n  \"pets\": [],\n  \"version\": 1\n}", File.ReadAllText(IndexPath));
    }

    // Ids become folder names

    /// <summary>Only <c>[a-z0-9-]+</c> ids that are not Windows device names are kept; the rest are dropped before any
    /// path is built from them (a copy of the original index is kept).</summary>
    [Fact]
    public void IdsThatAreNotSafeFolderNamesAreDropped()
    {
        string[] unsafeIds =
        [
            "", "..", ".", "a/b", "a\\b", "x.", "x ", "Pet-1", "con", "nul", "aux", "prn", "com1", "com9", "lpt1",
            "lpt9", "com0", "lpt0", "c:", "petı", "é",
        ];
        var entries = unsafeIds.Select((id, i) => $"{{\"id\":{JsonSerializer.Serialize(id)},\"name\":\"N{i}\",\"hidden\":false}}");
        WriteIndex($"{{\"version\":1,\"pets\":[{string.Join(",", entries)},{{\"id\":\"pet-1\",\"name\":\"Ok\",\"hidden\":false}},"
                   + "{\"id\":\"com10\",\"name\":\"Ok2\",\"hidden\":false},{\"id\":\"console\",\"name\":\"Ok3\",\"hidden\":false}]}");

        Assert.Equal(["pet-1", "com10", "console"], MakeLibrary().Pets().Select(pet => pet.Id));
        Assert.Single(CorruptCopies());
        Assert.False(Path.Exists(Path.Combine(Root, "pets")));
    }

    [Fact]
    public void AStoreIsNeverBuiltFromAnUnsafeId()
    {
        var library = MakeLibrary();
        Assert.Throws<ArgumentException>(() => library.Store("../escape"));
        Assert.Throws<ArgumentException>(() => library.Store("con"));
        Assert.Throws<ArgumentException>(() => library.Store(""));
        Assert.Equal(Path.Combine(Root, "pets", "pet-1a2b3c4d"), library.Store("pet-1a2b3c4d").Root);
    }

    /// <summary>A pet name is never a path: names Windows forbids in file names, and device names, are ordinary pet
    /// names that round-trip, and the pet's folder is still named by its id.</summary>
    [Fact]
    public void WindowsFileNameCharactersAndDeviceNamesAreOrdinaryPetNames()
    {
        var library = MakeLibrary();
        var odd = library.AddPet("a/b:c*?\"<>|");
        var device = library.AddPet("CON");
        library.Writing(device.Id, store =>
            store.SaveAction(PetAction.Sit, Frame(1), Frames(2, first: 10), excluded: [], scale: 1, frameCountHint: null));

        Assert.Equal([odd, device], MakeLibrary().Pets());
        Assert.Equal("a/b:c*?\"<>|", odd.Name);
        Assert.Equal("CON", device.Name);
        Assert.Equal([device.Id], Directory.GetDirectories(Path.Combine(Root, "pets")).Select(path => Path.GetFileName(path)!));
        Assert.Equal(device, MakeLibrary().PetNamed("con"));
    }

    /// <summary>The library half of the unported <c>PetTargetTests.testAmbiguousNameFailsAndAnExactNameWins</c>.</summary>
    [Fact]
    public void PetNamedRefusesAnAmbiguousNameAndAnExactNameWins()
    {
        var library = MakeLibrary();
        var dotted = library.AddPet("isik");
        var dotless = library.AddPet("ısık");

        Assert.Equal(PetLibraryError.AmbiguousName(["isik", "ısık"]), LibraryError(() => library.PetNamed("ISIK")));
        Assert.Equal(dotted, library.PetNamed("isik"));
        Assert.Equal(dotless, library.PetNamed(" ısık "));
    }

    [Fact]
    public void NewIdsArePetAndEightLowercaseHexDigits()
    {
        var library = MakeLibrary();
        for (var i = 0; i < PetLibrary.MaximumPets; i++)
        {
            Assert.Matches("^pet-[0-9a-f]{8}$", library.AddPet(null).Id);
        }
    }

    // The lock

    /// <summary>Re-entrancy: a locked call made while this thread already holds the library lock fails at once
    /// (instead of waiting for itself until the timeout), and the outer change is not written.</summary>
    [Fact]
    public void ALockedCallInsideWritingFailsAtOnceAndChangesNothing()
    {
        var library = MakeLibrary(lockTimeout: TimeSpan.FromSeconds(10));
        var pet = library.AddPet("Kedi");
        var before = File.ReadAllBytes(IndexPath);
        var clock = Stopwatch.StartNew();

        Assert.Throws<InvalidOperationException>(() => library.Writing(pet.Id, _ => library.AddPet("Köpek")));
        Assert.Throws<InvalidOperationException>(() => library.Writing(pet.Id, _ => MakeLibrary().Rename(pet.Id, "X")));
        var empty = new PetLibrary(Path.Combine(_base.Path, "empty"), new RefusingRecycleBin(), _signal,
                                   TimeSpan.FromSeconds(10));
        Assert.Throws<InvalidOperationException>(() => empty.AddPetIfEmpty("Boncuk", _ => empty.AddPet("Rex")));
        Assert.Empty(empty.Pets());
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"waited {clock.Elapsed}");

        Assert.Equal(before, File.ReadAllBytes(IndexPath));
        library.AddPet("Köpek"); // the lock was released each time
        Assert.Equal(["Kedi", "Köpek"], library.Pets().Select(record => record.Name));
    }

    /// <summary>Reading inside a locked call needs no lock while the index is clean.</summary>
    [Fact]
    public void ACleanReadInsideWritingWorks()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        Assert.Equal([pet], library.Writing(pet.Id, _ => library.Pets()));
    }

    [Fact]
    public void AnotherHolderMakesALockedCallTimeOutWithoutWriting()
    {
        var library = MakeLibrary(lockTimeout: TimeSpan.FromMilliseconds(200));
        library.AddPet("Kedi");
        var before = File.ReadAllBytes(IndexPath);
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = new Thread(() => FileLock.WithExclusiveLock(LockPath, () =>
        {
            held.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        }));
        holder.Start();
        Assert.True(held.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        try
        {
            var error = Assert.Throws<FileLockException>(() => library.AddPet("Köpek"));
            Assert.Equal(FileLockError.TimedOut, error.Kind);
            Assert.Equal(L10n.Key.PetLibraryLocked, PetSelection.LibraryProblemKey(error));
        }
        finally
        {
            release.Set();
            holder.Join();
        }
        Assert.Equal(before, File.ReadAllBytes(IndexPath));
    }

    /// <summary>The change signal is posted after the lock is released, so a listener can take it at once.</summary>
    [Fact]
    public void TheSignalIsPostedAfterTheLockIsReleased()
    {
        var takenInSignal = 0;
        var signal = new ActionSignal(() =>
        {
            FileLock.WithExclusiveLock(LockPath, TimeSpan.Zero, () => { });
            takenInSignal++;
        });
        var library = MakeLibrary(signal: signal);
        library.AddPet("Kedi");
        Assert.Equal(1, takenInSignal);
    }

    /// <summary>Swift notifies when the index was written even if the body threw afterwards: a cleaned index is
    /// written before an unknown pet is reported.</summary>
    [Fact]
    public void AWrittenRepairIsSignalledEvenWhenTheChangeFails()
    {
        WriteIndex("""{"version":1,"pets":[{"id":"kedi","name":"Kedi","hidden":false},{"id":"..","name":"X","hidden":false}]}""");
        var library = MakeLibrary();
        Assert.Equal(PetLibraryError.UnknownPet("nope"), LibraryError(() => library.SetHidden(true, "nope")));
        Assert.Equal(1, _signal.Posts);
    }

    // N1 (Task 5 re-review): a writer under the lock resolves every unclaimed save, whatever its date

    [Fact]
    public void AWriterUnderTheLockResolvesASaveDatedInTheFuture()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        var folder = library.Store(pet.Id).Root;
        library.Writing(pet.Id, store =>
            store.SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [], scale: 1, frameCountHint: null));
        Assert.Throws<SimulatedCrash>(() =>
            PetStore.WithCallerLocking(folder, null, new CrashAt(PetStoreStep.ReplaceManifest))
                .SaveAction(PetAction.Walk, Frame(2), Frames(4, first: 50), excluded: [], scale: 1, frameCountHint: null));
        // The clock went back after the crash: the dead save's manifest temp now looks newer than any operation.
        var temp = Assert.Single(Directory.GetFiles(folder, ".pet.json-walk-*.tmp"));
        var future = DateTime.UtcNow + TimeSpan.FromHours(1);
        File.SetCreationTimeUtc(temp, future);
        File.SetLastWriteTimeUtc(temp, future);

        // A reader keeps the time test and leaves it alone.
        _ = library.Store(pet.Id).LoadManifest();
        Assert.True(File.Exists(temp));

        // A writer under the library lock finishes it first, then writes.
        library.Writing(pet.Id, store =>
            store.SaveAction(PetAction.Sit, Frame(1), Frames(2, first: 10), excluded: [], scale: 1, frameCountHint: null));
        Assert.False(File.Exists(temp));

        // Once the clock passes the old date, nothing is left to roll forward over the sit save.
        Assert.True(PetRecovery.Recover(folder, DateTime.UtcNow + TimeSpan.FromHours(2)));
        var manifest = library.Store(pet.Id).LoadManifest();
        Assert.Equal(4, manifest.Actions["walk"].FrameCount);
        Assert.True(manifest.Actions.ContainsKey("sit"));
        Assert.Equal(["pet.json", "sit", "walk"],
                     Directory.EnumerateFileSystemEntries(folder).Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal));
    }

    /// <summary>A store handed out by <c>Writing</c> stops counting as a lock holder once <c>Writing</c> returns
    /// (M1 of the Task 6 review): it can no longer write at all, so it neither writes without the lock nor resolves a
    /// dead save as a lock holder would.</summary>
    [Fact]
    public void AStoreKeptPastWritingIsNoLongerALockHolder()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        var kept = library.Writing(pet.Id, store =>
        {
            store.SaveAction(PetAction.Walk, Frame(1), Frames(3, first: 100), excluded: [], scale: 1, frameCountHint: null);
            return store;
        });
        var folder = kept.Root;
        Assert.Throws<SimulatedCrash>(() =>
            PetStore.WithCallerLocking(folder, null, new CrashAt(PetStoreStep.ReplaceManifest))
                .SaveAction(PetAction.Walk, Frame(2), Frames(4, first: 50), excluded: [], scale: 1, frameCountHint: null));
        var temp = Assert.Single(Directory.GetFiles(folder, ".pet.json-walk-*.tmp"));
        File.SetCreationTimeUtc(temp, DateTime.UtcNow + TimeSpan.FromHours(1));
        File.SetLastWriteTimeUtc(temp, DateTime.UtcNow + TimeSpan.FromHours(1));

        Assert.True(kept.IsReadOnly);
        var error = Assert.Throws<InvalidOperationException>(() => kept.SetScale(0.5, PetAction.Walk));
        Assert.Contains("PetLibrary.Writing", error.Message, StringComparison.Ordinal);

        Assert.True(File.Exists(temp), "the kept store neither wrote nor resolved the dead save");
        Assert.Equal(1.0, library.Store(pet.Id).LoadManifest().Actions["walk"].Scale);
    }

    // What a crashed library write leaves behind

    /// <summary>Port addition: under the lock every <c>.pets.json-&lt;guid&gt;</c> temp and <c>.adding-&lt;guid&gt;</c>
    /// staging folder belongs to a write that died, so the next locked change removes them. Other names stay.</summary>
    [Fact]
    public void LeftoversOfADeadLibraryWriteAreRemovedByTheNextChange()
    {
        var library = MakeLibrary();
        library.AddPet("Kedi");
        var temp = Path.Combine(Root, $".pets.json-{Guid.NewGuid():D}");
        File.WriteAllText(temp, "{");
        var staging = Path.Combine(Root, $".adding-{Guid.NewGuid():D}");
        Directory.CreateDirectory(Path.Combine(staging, "walk"));
        File.WriteAllText(Path.Combine(staging, "pet.json"), "{}");
        var mine = Path.Combine(Root, ".adding-notes");
        Directory.CreateDirectory(mine);

        _ = library.Pets(); // a clean read changes nothing
        Assert.True(File.Exists(temp));

        library.AddPet("Köpek");
        Assert.False(File.Exists(temp));
        Assert.False(Directory.Exists(staging));
        Assert.True(Directory.Exists(mine));
        Assert.Equal([".adding-notes", "pets.json", "pets.lock"], RootEntries());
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

    private sealed class ActionSignal(Action post) : IChangeSignal
    {
        public void Post() => post();
    }
}

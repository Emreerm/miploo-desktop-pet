using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Miploo.Core.Tests;

/// <summary>Swift <c>PetLibraryTests</c>. The legacy <c>&lt;root&gt;/pet</c> migration and the tombstone are not
/// ported (Windows has no pre-library data); tests that only exercise them are listed in the task report, and the
/// ones that used migration as a means (a failing later step, "adopt once" under concurrency) use adoption of an
/// unindexed folder instead. POSIX permission flips become injected failures (<see cref="FailLibraryAt"/>).</summary>
public sealed partial class PetLibraryTests : IDisposable
{
    private readonly TempDirectory _base = new("PetLibraryTests");
    private readonly CountingSignal _signal = new();

    public PetLibraryTests()
    {
        Directory.CreateDirectory(TrashDir);
    }

    public void Dispose() => _base.Dispose();

    private string Root => Path.Combine(_base.Path, "library");

    private string TrashDir => Path.Combine(_base.Path, "trash");

    private string PetsDir => Path.Combine(Root, "pets");

    private string LegacyDir => Path.Combine(Root, "pet");

    private string IndexPath => Path.Combine(Root, "pets.json");

    private int Notifications => _signal.Posts;

    /// <summary>A library on the test root whose recycle bin moves folders into <see cref="TrashDir"/> and whose
    /// change signal only counts, so no test touches the real Recycle Bin or posts anything outside the test.</summary>
    private PetLibrary MakeLibrary(IRecycleBin? bin = null, IPetLibraryFaults? faults = null) =>
        new(Root, bin ?? new TestRecycleBin(TrashDir), _signal, FileLock.DefaultTimeout, faults);

    private string PetFolder(string id) => Path.Combine(PetsDir, id);

    private List<string> CorruptCopies() =>
        Directory.EnumerateFiles(Root).Select(path => Path.GetFileName(path)!)
            .Where(name => name.StartsWith("pets.json.corrupt-", StringComparison.Ordinal)).ToList();

    private static PetManifest ImportSampleWalk(string folder)
    {
        var source = TestImages.Fixture("sample-walk");
        var sheet = SpriteSheetProcessor.Process(source);
        var store = PetStore.WithCallerLocking(folder);
        store.SaveAction(PetAction.Walk, source, sheet.Frames, excluded: [], scale: 1.0, frameCountHint: null);
        return store.LoadManifest();
    }

    private static void WriteMinimalManifest(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "pet.json"), """{"version":1,"actions":{}}""");
    }

    private void WriteIndex(string json)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllBytes(IndexPath, Encoding.UTF8.GetBytes(json));
    }

    private JsonElement IndexObject()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(IndexPath));
        Assert.Equal(JsonValueKind.Object, document.RootElement.ValueKind);
        return document.RootElement.Clone();
    }

    private static void AssertLibraryError(PetLibraryError expected, Action action)
    {
        var error = Assert.Throws<PetLibraryException>(action);
        Assert.Equal(expected, error.Error);
    }

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex SafeId();

    // Fresh library

    [Fact]
    public void FreshLibraryReadsEmptyAndCreatesNothing()
    {
        var library = MakeLibrary();
        Assert.Empty(library.Pets());
        Assert.Null(library.DefaultPet(createIfNone: false));
        Assert.False(Path.Exists(Root));
        Assert.Equal(0, Notifications);
    }

    [Fact]
    public void DefaultPetCreatesPetOneWhenAsked()
    {
        var library = MakeLibrary();
        var pet = library.DefaultPet(createIfNone: true);
        Assert.NotNull(pet);
        Assert.Equal("Pet 1", pet.Name);
        Assert.False(pet.Hidden);
        Assert.Equal([pet], library.Pets());
        Assert.Equal(pet, library.DefaultPet(createIfNone: true));
        Assert.Single(library.Pets());
        Assert.Equal(1, Notifications);
    }

    [Fact]
    public void IndexFileFormat()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        var index = IndexObject();
        Assert.Equal(1, index.GetProperty("version").GetInt32());
        var pets = index.GetProperty("pets").EnumerateArray().ToList();
        Assert.Single(pets);
        Assert.Equal(pet.Id, pets[0].GetProperty("id").GetString());
        Assert.Equal("Kedi", pets[0].GetProperty("name").GetString());
        Assert.False(pets[0].GetProperty("hidden").GetBoolean());
    }

    // Migration and repair

    /// <summary>Kept although the port has no migration: a folder at the legacy path is never touched or listed.
    /// Port addition: even one with a manifest stays where it is (there is no legacy data on Windows).</summary>
    [Fact]
    public void LegacyFolderWithoutManifestIsLeftAlone()
    {
        Directory.CreateDirectory(LegacyDir);
        File.WriteAllText(Path.Combine(LegacyDir, "note.txt"), "x");

        var library = MakeLibrary();
        Assert.Empty(library.Pets());
        Assert.True(File.Exists(Path.Combine(LegacyDir, "note.txt")));
        Assert.False(File.Exists(IndexPath));

        WriteMinimalManifest(LegacyDir);
        Assert.Empty(library.Pets());
        Assert.True(File.Exists(Path.Combine(LegacyDir, "pet.json")));
        Assert.False(File.Exists(IndexPath));
    }

    [Fact]
    public void UnindexedFolderWithManifestIsAdopted()
    {
        var library = MakeLibrary();
        library.AddPet("Pet 1");
        WriteMinimalManifest(PetFolder("abc"));

        var pets = library.Pets();
        Assert.Equal(["Pet 1", "Pet 2"], pets.Select(pet => pet.Name));
        Assert.Equal("abc", pets[1].Id);
        Assert.False(pets[1].Hidden);
    }

    [Fact]
    public void AdoptionIgnoresFoldersWithoutManifestOrWithInvalidNames()
    {
        Directory.CreateDirectory(PetFolder("empty"));
        WriteMinimalManifest(PetFolder("Bad Name"));

        var library = MakeLibrary();
        Assert.Empty(library.Pets());
        Assert.True(File.Exists(Path.Combine(PetFolder("Bad Name"), "pet.json")));
        Assert.True(Directory.Exists(PetFolder("empty")));
    }

    [Fact]
    public void AdoptionGoesBeyondTheLimit()
    {
        var library = MakeLibrary();
        for (var i = 0; i < PetLibrary.MaximumPets; i++)
        {
            library.AddPet(null);
        }
        WriteMinimalManifest(PetFolder("found"));

        var pets = library.Pets();
        Assert.Equal(6, pets.Count);
        Assert.Equal("found", pets[^1].Id);
        Assert.Equal("Pet 6", pets[^1].Name);
    }

    /// <summary>Also carries the second half of the unported <c>testLegacyPetIsMigratedOnce</c>: once adopted, a
    /// read by this or another library writes nothing and signals nothing more.</summary>
    [Fact]
    public void HalfFinishedMigrationIsRepaired()
    {
        var before = ImportSampleWalk(PetFolder("pet-1234abcd"));

        var library = MakeLibrary();
        var pets = library.Pets();
        Assert.Single(pets);
        Assert.Equal("pet-1234abcd", pets[0].Id);
        Assert.Equal("Pet 1", pets[0].Name);
        Assert.Equal(before, library.Store(pets[0].Id).LoadManifest());
        Assert.Equal(before.Actions["walk"].FrameCount, library.Store(pets[0].Id).LoadFrames(PetAction.Walk).Count);
        Assert.Equal(1, Notifications);

        var indexBytes = File.ReadAllBytes(IndexPath);
        Assert.Equal(pets, library.Pets());
        Assert.Equal(pets, MakeLibrary().Pets());
        Assert.Equal(indexBytes, File.ReadAllBytes(IndexPath));
        Assert.Equal(1, Notifications);
    }

    [Fact]
    public void CorruptIndexIsSetAsideAndRebuilt()
    {
        WriteMinimalManifest(PetFolder("abc"));
        WriteIndex("not json");

        var pets = MakeLibrary().Pets();
        Assert.Equal(["abc"], pets.Select(pet => pet.Id));
        Assert.Equal("Pet 1", pets[0].Name);

        var corrupt = CorruptCopies();
        Assert.Single(corrupt);
        Assert.Equal("not json", File.ReadAllText(Path.Combine(Root, corrupt[0])));
        _ = IndexObject();
    }

    [Fact]
    public void BadEntriesAreDroppedAndTheRestKeepTheirNames()
    {
        const string original = """{"version":1,"pets":[{"id":"kedi","name":"Kedi","hidden":true},"""
                                + """{"id":"../escape","name":"Kaçak","hidden":false},"""
                                + """{"id":"kedi","name":"İkiz","hidden":false},"""
                                + """{"id":"kopek","name":"Köpek","hidden":false}]}""";
        WriteIndex(original);

        var library = MakeLibrary();
        Assert.Equal([new PetRecord("kedi", "Kedi", Hidden: true), new PetRecord("kopek", "Köpek", Hidden: false)],
                     library.Pets());
        var corrupt = CorruptCopies();
        Assert.Single(corrupt);
        Assert.Equal(original, File.ReadAllText(Path.Combine(Root, corrupt[0])));
        Assert.Equal(1, Notifications);

        Assert.Equal(2, library.Pets().Count);
        Assert.Single(CorruptCopies());
    }

    /// <summary>Swift makes the legacy migration's rename fail (pets/ at 0o555) after the cleaned index was written.
    /// The port has no migration: the later step that fails is the index write that adopts an unindexed folder.</summary>
    [Fact]
    public void CleanedIndexSurvivesALaterFailingRepairStep()
    {
        const string original = """{"version":1,"pets":[{"id":"kedi","name":"Kedi","hidden":true},"""
                                + """{"id":"../escape","name":"Kaçak","hidden":false}]}""";
        WriteIndex(original);
        ImportSampleWalk(PetFolder("pet-1234abcd"));
        var fault = new FailLibraryAt(PetLibraryStep.ReplaceIndex, occurrence: 2);

        Assert.ThrowsAny<IOException>(() => MakeLibrary(faults: fault).Pets());
        Assert.True(File.Exists(IndexPath));
        var corrupt = CorruptCopies();
        Assert.Single(corrupt);
        Assert.Equal(original, File.ReadAllText(Path.Combine(Root, corrupt[0])));

        fault.Armed = false;
        var pets = MakeLibrary(faults: fault).Pets();
        Assert.Equal(new PetRecord("kedi", "Kedi", Hidden: true), pets[0]);
        Assert.Equal(["Kedi", "Pet 1"], pets.Select(pet => pet.Name));
        Assert.Single(CorruptCopies());
    }

    /// <summary>Swift removes all permissions from pets.json; here reading it fails with an injected access error.</summary>
    [Fact]
    public void UnreadableIndexThrowsAndChangesNothing()
    {
        var fault = new FailLibraryAt(PetLibraryStep.ReadIndex, occurrence: 0,
                                      error: () => new UnauthorizedAccessException("injected")) { Armed = false };
        var library = MakeLibrary(faults: fault);
        library.AddPet("Kedi");
        var bytes = File.ReadAllBytes(IndexPath);
        fault.Armed = true;

        Assert.Throws<UnauthorizedAccessException>(() => library.Pets());
        Assert.Throws<UnauthorizedAccessException>(() => library.AddPet("Köpek"));

        fault.Armed = false;
        Assert.Equal(bytes, File.ReadAllBytes(IndexPath));
        Assert.Empty(CorruptCopies());
        Assert.Equal(["Kedi"], library.Pets().Select(pet => pet.Name));
    }

    /// <summary>Without the legacy part: an unindexed folder stands in for the legacy pet, and stays unlisted.</summary>
    [Fact]
    public void NewerIndexVersionIsNeitherRepairedNorWritten()
    {
        const string newer = """{"version":2,"pets":[{"id":"kedi","name":"Kedi","hidden":false}],"extra":true}""";
        WriteIndex(newer);
        WriteMinimalManifest(PetFolder("found"));

        var library = MakeLibrary();
        AssertLibraryError(PetLibraryError.UnsupportedVersion(2), () => library.Pets());
        AssertLibraryError(PetLibraryError.UnsupportedVersion(2), () => library.AddPet(null));
        Assert.Equal(newer, File.ReadAllText(IndexPath));
        Assert.True(File.Exists(Path.Combine(PetFolder("found"), "pet.json")));
        Assert.Empty(CorruptCopies());
        Assert.Equal(0, Notifications);
    }

    /// <summary>Swift first writes a tombstone so the read has nothing to repair; the port has no tombstone.</summary>
    [Fact]
    public void IndexedPetWithoutFolderIsAnEmptyPet()
    {
        WriteIndex("""{"version":1,"pets":[{"id":"ghost","name":"Hayalet","hidden":true}]}""");

        var library = MakeLibrary();
        Assert.Equal([new PetRecord("ghost", "Hayalet", Hidden: true)], library.Pets());
        Assert.Equal(new PetManifest(), library.Store("ghost").LoadManifest());
        Assert.False(File.Exists(Path.Combine(Root, "pets.lock")));
        Assert.Equal(0, Notifications);
    }

    // Mutations

    [Fact]
    public void AddPetGeneratesDistinctSafeIds()
    {
        var library = MakeLibrary();
        var first = library.AddPet(null);
        var second = library.AddPet("  Kedi ");
        Assert.Equal("Pet 1", first.Name);
        Assert.Equal("Kedi", second.Name);
        Assert.NotEqual(first.Id, second.Id);
        foreach (var pet in new[] { first, second })
        {
            Assert.Matches(SafeId(), pet.Id);
        }
        Assert.Equal([first, second], library.Pets());
        Assert.Equal(2, Notifications);
    }

    /// <summary>Also carries the <c>maximumPets</c> assert of the unported <c>testDefaultRootIsParentOfLegacyPetFolder</c>.</summary>
    [Fact]
    public void AddPetStopsAtTheLimit()
    {
        Assert.Equal(5, PetLibrary.MaximumPets);
        var library = MakeLibrary();
        for (var i = 0; i < PetLibrary.MaximumPets; i++)
        {
            library.AddPet(null);
        }
        AssertLibraryError(PetLibraryError.LimitReached(5), () => library.AddPet(null));
        Assert.Equal(5, library.Pets().Count);
    }

    [Fact]
    public void AddPetRejectsInvalidNames()
    {
        var library = MakeLibrary();
        library.AddPet("Kedi");
        AssertLibraryError(PetLibraryError.InvalidName(PetNameProblem.Duplicate), () => library.AddPet("kEDi"));
        AssertLibraryError(PetLibraryError.InvalidName(PetNameProblem.Empty), () => library.AddPet("  "));
        AssertLibraryError(PetLibraryError.InvalidName(PetNameProblem.TooLong(30)), () => library.AddPet(new string('x', 31)));
        Assert.Equal(["Kedi"], library.Pets().Select(pet => pet.Name));
        Assert.Equal(1, Notifications);
    }

    [Fact]
    public void PetNamedMatchesIgnoringCase()
    {
        var library = MakeLibrary();
        var kedi = library.AddPet("Kedi");
        Assert.Equal(kedi, library.PetNamed("kEDI"));
        Assert.Null(library.PetNamed("Köpek"));
    }

    [Fact]
    public void RenameKeepsIdAndFolder()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        WriteMinimalManifest(PetFolder(pet.Id));

        library.Rename(pet.Id, " Pamuk ");
        Assert.Equal([new PetRecord(pet.Id, "Pamuk", Hidden: false)], library.Pets());
        Assert.True(File.Exists(Path.Combine(PetFolder(pet.Id), "pet.json")));
    }

    [Fact]
    public void RenameRejectsAnotherPetsNameButAllowsItsOwn()
    {
        var library = MakeLibrary();
        var kedi = library.AddPet("Kedi");
        library.AddPet("Köpek");

        AssertLibraryError(PetLibraryError.InvalidName(PetNameProblem.Duplicate), () => library.Rename(kedi.Id, "KÖPEK"));
        library.Rename(kedi.Id, "KEDI");
        Assert.Equal(["KEDI", "Köpek"], library.Pets().Select(pet => pet.Name));
        AssertLibraryError(PetLibraryError.UnknownPet("nope"), () => library.Rename("nope", "X"));
    }

    [Fact]
    public void SetHiddenPersists()
    {
        var library = MakeLibrary();
        var pet = library.AddPet(null);
        library.SetHidden(true, pet.Id);
        Assert.True(MakeLibrary().Pets()[0].Hidden);
        library.SetHidden(false, pet.Id);
        Assert.False(MakeLibrary().Pets()[0].Hidden);
        AssertLibraryError(PetLibraryError.UnknownPet("nope"), () => library.SetHidden(true, "nope"));
    }

    [Fact]
    public void RemoveMovesFolderToTrashAndDropsRecord()
    {
        var library = MakeLibrary();
        var kedi = library.AddPet("Kedi");
        var kopek = library.AddPet("Köpek");
        WriteMinimalManifest(PetFolder(kedi.Id));
        WriteMinimalManifest(PetFolder(kopek.Id));

        library.Remove(kedi.Id);
        Assert.False(Path.Exists(PetFolder(kedi.Id)));
        Assert.Equal([kopek], library.Pets());
        Assert.True(File.Exists(Path.Combine(PetFolder(kopek.Id), "pet.json")));
        var trashed = Directory.GetFileSystemEntries(TrashDir).Select(path => Path.GetFileName(path)!).ToList();
        Assert.Single(trashed);
        Assert.StartsWith(kedi.Id, trashed[0], StringComparison.Ordinal);
    }

    [Fact]
    public void RemoveWithoutFolderJustDropsRecord()
    {
        var library = MakeLibrary(new RefusingRecycleBin(mustNotBeCalled: true));
        var pet = library.AddPet(null);
        library.Remove(pet.Id);
        Assert.Empty(library.Pets());
        AssertLibraryError(PetLibraryError.UnknownPet(pet.Id), () => library.Remove(pet.Id));
    }

    [Fact]
    public void FailedTrashChangesNothing()
    {
        var library = MakeLibrary(new RefusingRecycleBin());
        var pet = library.AddPet("Kedi");
        WriteMinimalManifest(PetFolder(pet.Id));
        var notificationsBefore = Notifications;

        AssertLibraryError(PetLibraryError.TrashFailed, () => library.Remove(pet.Id));
        Assert.True(File.Exists(Path.Combine(PetFolder(pet.Id), "pet.json")));
        Assert.Equal([pet], library.Pets());
        Assert.Equal(notificationsBefore, Notifications);
    }

    // Writing into a pet

    [Fact]
    public void WritingRunsOnTheListedPetsStore()
    {
        var library = MakeLibrary();
        var pet = library.AddPet("Kedi");
        var written = library.Writing(pet.Id, store =>
        {
            store.SaveAction(PetAction.Sit, new RgbaImage(2, 2, fill: (0, 0, 0, 255)),
                             [new RgbaImage(2, 2, fill: (1, 0, 0, 255)), new RgbaImage(2, 2, fill: (2, 0, 0, 255))],
                             excluded: [], scale: 1, frameCountHint: null);
            return true;
        });
        Assert.True(written);
        Assert.Equal(["sit"], library.Store(pet.Id).LoadManifest().Actions.Keys);
        Assert.Equal([pet], library.Pets());
    }

    [Fact]
    public void WritingIntoARemovedPetWritesNothing()
    {
        var library = MakeLibrary();
        var kedi = library.AddPet("Kedi");
        var kopek = library.AddPet("Köpek");
        library.Remove(kedi.Id);

        AssertLibraryError(PetLibraryError.UnknownPet(kedi.Id),
                           () => library.Writing(kedi.Id, _ => Assert.Fail("must not run")));
        Assert.False(Path.Exists(PetFolder(kedi.Id)));
        Assert.Equal([kopek], library.Pets());
    }

    // Concurrency

    /// <summary>Swift starts from a legacy pet that must be migrated once; the port starts from an unindexed pet
    /// folder that must be adopted once. Two libraries on two threads each add, fill, check and remove 20 pets.</summary>
    [Fact]
    public void ConcurrentInstancesLoseNothingAndMigrateOnce()
    {
        ImportSampleWalk(PetFolder("pet-0a0b0c0d"));
        PetLibrary[] libraries = [MakeLibrary(), MakeLibrary()];
        var failures = new System.Collections.Concurrent.ConcurrentQueue<string>();

        var threads = libraries.Select(library => new Thread(() =>
        {
            try
            {
                _ = library.Pets();
                for (var i = 0; i < 20; i++)
                {
                    var pet = library.AddPet(null);
                    File.WriteAllText(MakeFolder(pet.Id), """{"version":1,"actions":{}}""");
                    if (!library.Pets().Any(listed => listed.Id == pet.Id))
                    {
                        failures.Enqueue($"lost {pet.Id}");
                    }
                    library.Remove(pet.Id);
                }
            }
            catch (Exception error)
            {
                failures.Enqueue(error.ToString());
            }
        })).ToList();
        threads.ForEach(thread => thread.Start());
        Assert.All(threads, thread => Assert.True(thread.Join(TimeSpan.FromSeconds(60))));
        Assert.Empty(failures);

        _ = IndexObject();
        var pets = MakeLibrary().Pets();
        Assert.Single(pets);
        Assert.Equal("Pet 1", pets[0].Name);
        Assert.Equal("pet-0a0b0c0d", pets[0].Id);
        Assert.Equal(pets.Select(pet => pet.Id),
                     Directory.GetFileSystemEntries(PetsDir).Select(path => Path.GetFileName(path)!));
        Assert.Equal(40, Directory.GetFileSystemEntries(TrashDir).Length);
    }

    /// <summary>Creates the pet's folder and returns its manifest path.</summary>
    private string MakeFolder(string id)
    {
        var folder = PetFolder(id);
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "pet.json");
    }
}

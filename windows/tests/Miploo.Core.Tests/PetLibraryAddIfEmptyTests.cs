namespace Miploo.Core.Tests;

/// <summary>Swift <c>PetLibraryAddIfEmptyTests</c>: the bundled sample pet is added only to a library with no pet,
/// in one locked index update. <c>testLegacyPetCountsAsAPet</c> is not ported (no legacy migration).</summary>
public sealed class PetLibraryAddIfEmptyTests : IDisposable
{
    private sealed class Failure() : Exception("filling failed");

    private readonly TempDirectory _base = new("PetLibraryAddIfEmptyTests");
    private readonly CountingSignal _notifications = new();

    public PetLibraryAddIfEmptyTests()
    {
        Directory.CreateDirectory(_base.Path);
    }

    public void Dispose() => _base.Dispose();

    private string Root => Path.Combine(_base.Path, "library");

    private string IndexPath => Path.Combine(Root, "pets.json");

    private string PetsDir => Path.Combine(Root, "pets");

    private PetLibrary MakeLibrary() =>
        new(Root, new RefusingRecycleBin(), _notifications, FileLock.DefaultTimeout);

    private static void WriteManifest(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "pet.json"), """{"version":1,"actions":{}}""");
    }

    /// <summary>Everything directly in the library root except the lock.</summary>
    private HashSet<string> RootItems() =>
        Directory.EnumerateFileSystemEntries(Root).Select(path => Path.GetFileName(path)!)
            .Where(name => name != "pets.lock").ToHashSet();

    private static void SaveTwoFrameWalk(PetStore store) =>
        store.SaveAction(PetAction.Walk, new RgbaImage(4, 2, fill: (0, 0, 0, 255)),
                         [new RgbaImage(2, 2, fill: (0, 0, 0, 255)), new RgbaImage(2, 2, fill: (9, 9, 9, 255))],
                         excluded: [], scale: 1, frameCountHint: 2);

    // Tests

    /// <summary>Swift also asserts the tombstone at the legacy path; the port writes none.</summary>
    [Fact]
    public void EmptyLibraryGetsThePet()
    {
        var library = MakeLibrary();
        var record = library.AddPetIfEmpty("Boncuk");
        Assert.NotNull(record);
        Assert.Equal("Boncuk", record.Name);
        Assert.False(record.Hidden);
        Assert.Equal([record], library.Pets());
        Assert.Equal(1, _notifications.Posts);
        Assert.False(Path.Exists(Path.Combine(Root, "pet")));
    }

    [Fact]
    public void LibraryWithAPetGetsNothingAndNothingIsWritten()
    {
        var library = MakeLibrary();
        library.AddPet("Kedi");
        var before = File.ReadAllBytes(IndexPath);
        var writes = _notifications.Posts;
        var filled = false;
        Assert.Null(library.AddPetIfEmpty("Boncuk", _ => filled = true));
        Assert.False(filled, "nothing is prepared for a library that has a pet");
        Assert.Equal(before, File.ReadAllBytes(IndexPath));
        Assert.Equal(writes, _notifications.Posts);
        Assert.Equal(["Kedi"], library.Pets().Select(pet => pet.Name));
    }

    [Fact]
    public void UnindexedPetFolderCountsAsAPet()
    {
        WriteManifest(Path.Combine(PetsDir, "pet-adopted"));
        var library = MakeLibrary();
        Assert.Null(library.AddPetIfEmpty("Boncuk"));
        Assert.Equal(["pet-adopted"], library.Pets().Select(pet => pet.Id));
    }

    /// <summary>Swift's root also holds the tombstone <c>pet</c>; the port's holds only the index and the pets.</summary>
    [Fact]
    public void FillingIsInPlaceBeforeThePetIsListed()
    {
        var library = MakeLibrary();
        var record = library.AddPetIfEmpty("Boncuk", SaveTwoFrameWalk);
        Assert.NotNull(record);
        Assert.Equal(2, library.Store(record.Id).LoadFrames(PetAction.Walk).Count);
        Assert.Equal(["pets", "pets.json"], RootItems().Order(StringComparer.Ordinal)); // no staging folder is left behind
    }

    [Fact]
    public void FailedFillingAddsNothingAndLeavesNothing()
    {
        var library = MakeLibrary();
        Assert.Throws<Failure>(() => library.AddPetIfEmpty("Boncuk", store =>
        {
            SaveTwoFrameWalk(store);
            throw new Failure();
        }));
        Assert.Empty(library.Pets());
        Assert.Equal(0, _notifications.Posts);
        var leftovers = Directory.Exists(PetsDir) ? Directory.GetFileSystemEntries(PetsDir) : [];
        Assert.Empty(leftovers);
        Assert.All(RootItems(), name => Assert.False(name.StartsWith('.'), $"staging left behind: {name}"));
    }

    [Fact]
    public void InvalidNameThrows()
    {
        var error = Assert.Throws<PetLibraryException>(() => MakeLibrary().AddPetIfEmpty("  "));
        Assert.Equal(PetLibraryError.InvalidName(PetNameProblem.Empty), error.Error);
    }

    // AddPetsIfEmpty (Windows development addition for --demo-pets; no Swift counterpart)

    [Fact]
    public void SeveralPetsAreAddedTogetherIntoAnEmptyLibraryEachFilled()
    {
        var library = MakeLibrary();

        var added = library.AddPetsIfEmpty(["Boncuk", "Pamuk", "Zeytin"], SaveTwoFrameWalk);

        Assert.Equal(["Boncuk", "Pamuk", "Zeytin"], added.Select(record => record.Name));
        Assert.Equal(added, library.Pets());
        Assert.Equal(3, added.Select(record => record.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(added, record => Assert.True(Directory.Exists(Path.Combine(PetsDir, record.Id))));
    }

    [Fact]
    public void SeveralPetsAreNotAddedToALibraryWithAPet()
    {
        var library = MakeLibrary();
        library.AddPet("Ada");
        var filled = false;

        Assert.Empty(library.AddPetsIfEmpty(["Boncuk", "Pamuk"], _ => filled = true));

        Assert.False(filled);
        Assert.Equal(["Ada"], library.Pets().Select(record => record.Name));
    }

    [Fact]
    public void AFailedFillingAddsNoneOfThemAndLeavesNoFolder()
    {
        var library = MakeLibrary();
        var calls = 0;

        Assert.Throws<Failure>(() => library.AddPetsIfEmpty(["Boncuk", "Pamuk", "Zeytin"], store =>
        {
            if (++calls == 2)
            {
                throw new Failure();
            }
            SaveTwoFrameWalk(store);
        }));

        Assert.Empty(library.Pets());
        Assert.Empty(Directory.Exists(PetsDir) ? Directory.GetDirectories(PetsDir) : []);
        Assert.DoesNotContain(RootItems(), name => name.StartsWith(".adding", StringComparison.Ordinal));
    }

    [Fact]
    public void RepeatedNamesAreRefused()
    {
        var library = MakeLibrary();
        var error = Assert.Throws<PetLibraryException>(() => library.AddPetsIfEmpty(["Pamuk", "pamuk"], SaveTwoFrameWalk));
        Assert.Empty(library.Pets());
        Assert.NotNull(error);
    }
}

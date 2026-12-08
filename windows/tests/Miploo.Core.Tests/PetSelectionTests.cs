namespace Miploo.Core.Tests;

public sealed class PetSelectionTests
{
    private readonly PetRecord _rex = new("pet-a", "Rex", Hidden: false);
    private readonly PetRecord _mia = new("pet-b", "Mia", Hidden: true);
    private readonly PetRecord _tom = new("pet-c", "Tom", Hidden: false);

    [Fact]
    public void PreferredPetIsKeptWhileListed()
    {
        Assert.Equal("pet-b", PetSelection.Resolve("pet-b", [_rex, _mia, _tom]));
    }

    [Fact]
    public void HiddenPetStaysSelectable()
    {
        Assert.Equal(_mia.Id, PetSelection.Resolve(_mia.Id, [_rex, _mia]));
    }

    [Fact]
    public void MissingOrNoPreferenceFallsBackToTheDefaultPet()
    {
        Assert.Equal("pet-a", PetSelection.Resolve("gone", [_rex, _mia]));
        Assert.Equal("pet-b", PetSelection.Resolve(null, [_mia, _tom]));
    }

    [Fact]
    public void NoPetsSelectsNothing()
    {
        Assert.Null(PetSelection.Resolve("pet-a", []));
    }

    [Fact]
    public void RemovedWhenThePreferredPetIsNoLongerListed()
    {
        Assert.True(PetSelection.WasRemoved("pet-b", [_rex, _tom]));
        Assert.False(PetSelection.WasRemoved("pet-b", [_rex, _mia]));
        Assert.False(PetSelection.WasRemoved(null, [_rex]));
    }

    [Fact]
    public void AfterDeletingThePetThatFollowsIsSelected()
    {
        Assert.Equal("pet-b", PetSelection.AfterRemoving("pet-a", [_rex, _mia, _tom]));
        Assert.Equal("pet-c", PetSelection.AfterRemoving("pet-b", [_rex, _mia, _tom]));
    }

    [Fact]
    public void AfterDeletingTheLastInLineTheDefaultPetIsSelected()
    {
        Assert.Equal("pet-a", PetSelection.AfterRemoving("pet-c", [_rex, _mia, _tom]));
    }

    [Fact]
    public void AfterDeletingTheOnlyPetNothingIsSelected()
    {
        Assert.Null(PetSelection.AfterRemoving("pet-a", [_rex]));
    }

    [Fact]
    public void AfterDeletingAnUnlistedPetTheDefaultIsSelected()
    {
        Assert.Equal("pet-a", PetSelection.AfterRemoving("gone", [_rex, _mia]));
    }

    [Fact]
    public void NewPetCanBeAddedBelowTheLimit()
    {
        Assert.True(PetSelection.CanAdd(0));
        Assert.True(PetSelection.CanAdd(PetLibrary.MaximumPets - 1));
        Assert.False(PetSelection.CanAdd(PetLibrary.MaximumPets));
        Assert.False(PetSelection.CanAdd(PetLibrary.MaximumPets + 2));
    }

    /// <summary>Swift passes the errors themselves; here they arrive as the exceptions that carry them.</summary>
    [Fact]
    public void LibraryProblemsAreToldApart()
    {
        Assert.Equal(L10n.Key.PetLibraryNewer,
                     PetSelection.LibraryProblemKey(new PetLibraryException(PetLibraryError.UnsupportedVersion(9))));
        Assert.Equal(L10n.Key.PetLibraryLocked,
                     PetSelection.LibraryProblemKey(new FileLockException(FileLockError.LockFailed, "pets.lock")));
        Assert.Equal(L10n.Key.PetLibraryUnreadable, PetSelection.LibraryProblemKey(new InvalidDataException("other")));
    }

    [Fact]
    public void EachNameProblemHasItsOwnMessage()
    {
        var keys = new[] { PetNameProblem.Empty, PetNameProblem.TooLong(PetName.MaxLength), PetNameProblem.Duplicate }
            .Select(problem => problem.MessageKey);
        Assert.Equal(3, keys.ToHashSet().Count);
        Assert.Equal("Use at most 30 characters.", PetNameProblem.TooLong(30).Message("en-US"));
        Assert.Equal("En fazla 30 karakter kullanın.", PetNameProblem.TooLong(30).Message("tr-TR"));
    }

    // The first pet (fix round 1, M6)

    [Fact]
    public void TheWindowCreatesAPetOnlyWhenOpeningEmptyOrAfterDeletingTheLastPetItself()
    {
        Assert.True(PetSelection.CreatesFirstPet(PetSelection.Occasion.WindowOpened, petsLeft: 0));
        Assert.True(PetSelection.CreatesFirstPet(PetSelection.Occasion.LastPetDeletedInWindow, petsLeft: 0));
        Assert.False(PetSelection.CreatesFirstPet(PetSelection.Occasion.OutsideChange, petsLeft: 0));
        Assert.False(PetSelection.CreatesFirstPet(PetSelection.Occasion.WindowOpened, petsLeft: 1));
    }

    [Fact]
    public void APetIsShownOnlyWhenNeitherItNorAllPetsAreHidden()
    {
        var shown = new PetRecord("a", "Kedi", Hidden: false);
        var hidden = new PetRecord("b", "Tom", Hidden: true);
        Assert.True(shown.IsShown(allHidden: false));
        Assert.False(shown.IsShown(allHidden: true));
        Assert.False(hidden.IsShown(allHidden: false));
        Assert.False(hidden.IsShown(allHidden: true));
    }

    [Fact]
    public void InvalidCharactersHaveTheirOwnMessage()
    {
        Assert.Equal(L10n.Key.PetNameInvalidCharacters, PetNameProblem.InvalidCharacters.MessageKey);
        Assert.Equal("This name has characters that can’t be used.", PetNameProblem.InvalidCharacters.Message("en"));
        Assert.Equal("Bu adda kullanılamayan karakterler var.", PetNameProblem.InvalidCharacters.Message("tr"));
    }

    // Port-only

    /// <summary>A lock that timed out or could not be opened is "in use" too; any other failure is "unreadable".</summary>
    [Fact]
    public void EveryLockFailureIsLockedAndOtherLibraryErrorsAreUnreadable()
    {
        Assert.Equal(L10n.Key.PetLibraryLocked,
                     PetSelection.LibraryProblemKey(new FileLockException(FileLockError.TimedOut, "pets.lock")));
        Assert.Equal(L10n.Key.PetLibraryLocked,
                     PetSelection.LibraryProblemKey(new FileLockException(FileLockError.OpenFailed, "pets.lock")));
        Assert.Equal(L10n.Key.PetLibraryUnreadable,
                     PetSelection.LibraryProblemKey(new PetLibraryException(PetLibraryError.TrashFailed)));
        Assert.Equal(L10n.Key.PetLibraryUnreadable, PetSelection.LibraryProblemKey(new IOException("disk")));
    }
}

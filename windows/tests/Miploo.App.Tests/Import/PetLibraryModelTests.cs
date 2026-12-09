using System.Text.Json.Nodes;
using Miploo.App.Shell;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 1: <see cref="PetLibraryModel"/>, the Mac's <c>PetLibraryModel</c> (PetLibraryModel.swift) with
/// every library call moved to <see cref="IImportWork"/>. The Mac has no tests for this model; its rules are the core's
/// (PetSelection, RenameSession, PetName, PetLibrary) and are tested there. These follow the Swift source, plus the
/// Review Focus cases that need no window: the library changing under the window and stale results. A real library
/// in a temp folder, a real settings file, the work run by hand.</summary>
public sealed class PetLibraryModelTests : IDisposable
{
    private readonly TestLibrary _library = new("miploo-pet-library-model");
    private readonly TempDirectory _settingsRoot = new("miploo-pet-library-model-settings");
    private readonly ScriptedWork _work = new();
    private readonly SettingsStore _settings;
    private int _changes;

    public PetLibraryModelTests()
    {
        Directory.CreateDirectory(_settingsRoot.Path);
        _settings = new SettingsStore(Path.Combine(_settingsRoot.Path, "settings.json"), new LaunchOptions(), warn: null);
    }

    private PetLibrary Library => _library.Library;

    public void Dispose()
    {
        _settings.Dispose();
        _settingsRoot.Dispose();
        _library.Dispose();
    }

    // MARK: - Opening (PetLibraryModel.swift:59-73, 218-224)

    [Fact]
    public void OpeningAnEmptyLibraryCreatesPetOneAndSelectsIt()
    {
        var model = Opened();

        var pet = Assert.Single(model.Pets);
        Assert.Equal("Pet 1", pet.Name);
        Assert.Equal(pet.Id, model.SelectedId);
        Assert.Equal(pet, model.SelectedPet);
        Assert.Equal(pet.Id, _settings.SelectedPetId);
        Assert.Equal([pet], Library.Pets());
        Assert.True(model.IsLibraryReadable);
        Assert.True(model.CanAdd);
    }

    [Fact]
    public void OpeningTouchesTheLibraryOnlyInTheBackgroundHalf()
    {
        var model = NewModel();
        model.Open(preferredName: null);

        Assert.True(model.IsWorking);
        Assert.Empty(model.Pets);
        Assert.Empty(Library.Pets());
        _work.RunBackground();
        Assert.Single(Library.Pets());
        Assert.Empty(model.Pets);
        _work.RunUi();
        Assert.Single(model.Pets);
        Assert.False(model.IsWorking);
    }

    [Fact]
    public void OpeningSelectsThePreferredNameThenTheLastSelectedThenTheDefault()
    {
        var first = Library.AddPet("Pamuk").Id;
        var second = Library.AddPet("Zeytin").Id;
        var third = Library.AddPet("Fındık").Id;

        _settings.SelectedPetId = second;
        Assert.Equal(third, Opened(preferredName: "fındık").SelectedId);
        _settings.SelectedPetId = second;
        Assert.Equal(second, Opened(preferredName: "Nobody").SelectedId);
        _settings.SelectedPetId = "gone";
        Assert.Equal(first, Opened().SelectedId);
        Assert.Equal(first, _settings.SelectedPetId);
    }

    [Fact]
    public void AHiddenPetCanBeSelected()
    {
        Library.AddPet("Pamuk");
        var hidden = Library.AddPet("Zeytin").Id;
        Library.SetHidden(true, hidden);
        _settings.SelectedPetId = hidden;

        Assert.Equal(hidden, Opened().SelectedId);
    }

    // MARK: - Selection (PetLibraryModel.swift:103-106, 226-233)

    [Fact]
    public void SelectingPersistsAndIgnoresAnUnknownOrTheSamePet()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        var changes = _changes;

        model.Select("nobody");
        model.Select(model.SelectedId!);
        Assert.Equal(changes, _changes);

        model.Select(second);
        Assert.Equal(second, model.SelectedId);
        Assert.Equal(second, _settings.SelectedPetId);
        Assert.Equal(changes + 1, _changes);
        Assert.Equal(0, _work.Pending);
    }

    // MARK: - New Pet (PetLibraryModel.swift:168-180)

    [Fact]
    public void NewPetIsAddedSelectedAndOpenedForRenaming()
    {
        var model = Opened();
        model.Add();
        Assert.Equal(1, _work.Pending);
        _work.RunAll();

        Assert.Equal(["Pet 1", "Pet 2"], model.Pets.Select(pet => pet.Name));
        var added = model.Pets[1].Id;
        Assert.Equal(added, model.SelectedId);
        Assert.Equal(added, _settings.SelectedPetId);
        Assert.Equal(new RenameSession(added, "Pet 2"), model.Rename);
        Assert.Equal(added, model.RenamingId);
        Assert.Null(model.Notice);
    }

    [Fact]
    public void NewPetIsRefusedAtFivePets()
    {
        for (var index = 0; index < PetLibrary.MaximumPets; index++)
        {
            Library.AddPet(name: null);
        }
        var model = Opened();

        Assert.False(model.CanAdd);
        model.Add();
        Assert.Equal(0, _work.Pending);
        Assert.Equal(PetLibrary.MaximumPets, Library.Pets().Count);
    }

    [Fact]
    public void ANewerLibraryRefusesNewPetsAndKeepsWhatIsShown()
    {
        Library.AddPet("Pamuk");
        var model = Opened();
        var shown = model.Pets;
        model.BeginRename(shown[0].Id);
        SetIndexVersion(99);
        model.Reload();
        _work.RunAll();

        Assert.Equal(L10n.Key.PetLibraryNewer, model.LibraryProblem);
        Assert.False(model.IsLibraryReadable);
        Assert.False(model.CanAdd);
        Assert.Same(shown, model.Pets);
        Assert.Null(model.Rename);

        SetIndexVersion(1);
        model.Reload();
        _work.RunAll();
        Assert.Null(model.LibraryProblem);
        Assert.True(model.CanAdd);
    }

    // MARK: - Rename (PetLibraryModel.swift:110-166)

    [Fact]
    public void ARenameCommitsOnThePetItWasOpenedForThenTheRequestGoesOn()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        var proceeded = 0;
        model.BeginRename(second);
        model.UpdateDraft("Boncuk");
        model.EndRename(RenameSession.Request.SelectOtherPet, () => proceeded++);

        Assert.Equal(0, proceeded);
        Assert.Equal("Zeytin", Library.Pets()[1].Name);
        _work.RunAll();

        Assert.Equal(1, proceeded);
        Assert.Equal("Boncuk", Library.Pets()[1].Name);
        Assert.Equal("Boncuk", model.Pets[1].Name);
        Assert.Null(model.Rename);
        Assert.Null(model.RenameProblem);
    }

    [Fact]
    public void AnUnchangedNameJustEndsAndTheRequestGoesOnAtOnce()
    {
        var model = Opened();
        var proceeded = 0;
        model.BeginRename(model.SelectedId!);
        model.EndRename(RenameSession.Request.AddPet, () => proceeded++);

        Assert.Equal(1, proceeded);
        Assert.Null(model.Rename);
        Assert.Equal(0, _work.Pending);
    }

    [Fact]
    public void WithNoNameOpenTheRequestGoesOnAtOnce()
    {
        var model = Opened();
        var proceeded = 0;
        model.EndRename(RenameSession.Request.DeletePet, () => proceeded++);
        Assert.Equal(1, proceeded);
    }

    [Fact]
    public void AnInvalidNameStaysOpenWithItsReason()
    {
        var model = Opened();
        var proceeded = 0;
        model.BeginRename(model.SelectedId!);
        model.UpdateDraft("   ");
        model.EndRename(RenameSession.Request.Submit, () => proceeded++);

        Assert.Equal(0, proceeded);
        Assert.Equal(PetNameProblem.Empty, model.RenameProblem);
        Assert.NotNull(model.Rename);
        Assert.Equal(0, _work.Pending);

        model.UpdateDraft("Pamuk");
        Assert.Null(model.RenameProblem);
    }

    [Fact]
    public void CancelEndsWithoutWriting()
    {
        var model = Opened();
        var proceeded = 0;
        model.BeginRename(model.SelectedId!);
        model.UpdateDraft("Pamuk");
        model.EndRename(RenameSession.Request.Cancel, () => proceeded++);

        Assert.Equal(1, proceeded);
        Assert.Null(model.Rename);
        Assert.Equal("Pet 1", Library.Pets()[0].Name);
    }

    [Fact]
    public void ANameTakenMeanwhileStaysOpenWithTheDuplicateReason()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        var proceeded = 0;
        model.BeginRename(second);
        model.UpdateDraft("Boncuk");
        Library.Rename(Library.Pets()[0].Id, "Boncuk");
        model.EndRename(RenameSession.Request.Submit, () => proceeded++);
        _work.RunAll();

        Assert.Equal(0, proceeded);
        Assert.Equal(PetNameProblem.Duplicate, model.RenameProblem);
        Assert.Equal("Boncuk", model.Rename!.Draft);
        Assert.Equal("Zeytin", Library.Pets()[1].Name);
    }

    [Fact]
    public void TheDraftCannotChangeWhileItsNameIsSaved()
    {
        var model = Opened();
        var id = model.SelectedId!;
        model.BeginRename(id);
        model.UpdateDraft("Pamuk");
        model.EndRename(RenameSession.Request.Submit, () => { });
        Assert.True(model.IsWorking);

        model.UpdateDraft("Zeytin");
        Assert.Equal("Pamuk", model.Rename!.Draft);
        _work.RunAll();
        Assert.Equal("Pamuk", model.Pets.Single(pet => pet.Id == id).Name);
    }

    [Fact]
    public void ALibraryProblemDuringARenameClosesItAndTheRequestGoesOn()
    {
        var model = Opened();
        var proceeded = 0;
        model.BeginRename(model.SelectedId!);
        model.UpdateDraft("Pamuk");
        SetIndexVersion(99);
        model.EndRename(RenameSession.Request.CloseWindow, () => proceeded++);
        _work.RunAll();

        Assert.Equal(1, proceeded);
        Assert.Null(model.Rename);
        Assert.Equal(L10n.Key.PetLibraryNewer, model.LibraryProblem);
        Assert.Null(model.Notice);
    }

    [Fact]
    public void ADraftFromTheLaunchArgumentIsCheckedNotSaved()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        model.BeginRename(second, draft: "pamuk");

        Assert.Equal("pamuk", model.Rename!.Draft);
        Assert.Equal(PetNameProblem.Duplicate, model.RenameProblem);
        Assert.Equal("Zeytin", Library.Pets()[1].Name);
        Assert.Equal(0, _work.Pending);
    }

    [Fact]
    public void RenamingAnUnknownPetOpensNothingAndASameDraftChangesNothing()
    {
        var model = Opened();
        model.BeginRename("nobody");
        Assert.Null(model.Rename);

        model.BeginRename(model.SelectedId!);
        var changes = _changes;
        model.UpdateDraft("Pet 1");
        Assert.Equal(changes, _changes);
    }

    [Fact]
    public void ANameOpenOnAPetRemovedElsewhereIsClosed()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        model.BeginRename(second);
        Library.Remove(second);
        model.Reload();
        _work.RunAll();

        Assert.Null(model.Rename);
    }

    // MARK: - Delete (PetLibraryModel.swift:182-204)

    [Fact]
    public void DeleteSendsThePetThroughTheRecycleBinAndSelectsTheNextOne()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var third = Library.AddPet("Fındık").Id;
        Library.Writing(second, store => TestFrames.Save(store, PetAction.Walk, WalkFrames()));
        var model = Opened();
        model.Select(second);
        model.Delete(second);

        Assert.True(Directory.Exists(_library.FolderOf(second)));
        _work.RunAll();

        Assert.False(Directory.Exists(_library.FolderOf(second)));
        Assert.Equal(["Pamuk", "Fındık"], model.Pets.Select(pet => pet.Name));
        Assert.Equal(third, model.SelectedId);
        Assert.Equal(third, _settings.SelectedPetId);
        Assert.Null(model.Notice);
    }

    [Fact]
    public void DeletingTheLastPetLeavesANewPetOne()
    {
        var model = Opened();
        var only = model.SelectedId!;
        model.Delete(only);
        _work.RunAll();

        var pet = Assert.Single(model.Pets);
        Assert.Equal("Pet 1", pet.Name);
        Assert.NotEqual(only, pet.Id);
        Assert.Equal(pet.Id, model.SelectedId);
    }

    [Fact]
    public void ARefusedRecycleBinKeepsThePetAndSaysSo()
    {
        using var root = new TempDirectory("miploo-pet-library-model-refused");
        var library = new PetLibrary(root.Path, new RefusingRecycleBin(), new NoSignal(), TimeSpan.FromSeconds(5));
        var pamuk = library.AddPet("Pamuk").Id;
        library.Writing(pamuk, store => TestFrames.Save(store, PetAction.Walk, WalkFrames()));
        var log = new List<string>();
        var model = new PetLibraryModel(library, _settings, _work, log.Add);
        model.Open(preferredName: null);
        _work.RunAll();
        var started = _work.Started;
        model.Delete(pamuk);
        _work.RunAll();

        // Review p5 I-1: the pet's id and the failure's kind, never the folder's path.
        Assert.Equal($"import: the Recycle Bin refused {pamuk} (PetLibraryException TrashFailed, from IOException 0x80070020)",
            Assert.Single(log));

        // Nothing changed, so nothing is read again.
        Assert.Equal(1, _work.Started - started);
        Assert.Equal(LocalizedText.Key(L10n.Key.PetDeleteFailed, new LocalizedText.Argument.Text("Pamuk")), model.Notice);
        Assert.Equal([pamuk], model.Pets.Select(pet => pet.Id));
        Assert.Equal(pamuk, model.SelectedId);
        Assert.Equal([pamuk], library.Pets().Select(pet => pet.Id));
        Assert.True(Directory.Exists(Path.Combine(root.Path, "pets", pamuk)));
        Assert.True(model.IsLibraryReadable);
    }

    [Fact]
    public void DeletingAPetRemovedMeanwhileJustReloads()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        Library.Remove(second);
        model.Delete(second);
        _work.RunAll();

        Assert.Equal(["Pamuk"], model.Pets.Select(pet => pet.Name));
        Assert.Null(model.Notice);
    }

    [Fact]
    public void DeletingAnUnknownPetDoesNothing()
    {
        var model = Opened();
        model.Delete("nobody");
        Assert.Equal(0, _work.Pending);
    }

    [Fact]
    public void DeleteClosesAnOpenName()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        model.BeginRename(second);
        model.Delete(Library.Pets()[0].Id);
        _work.RunAll();

        Assert.Null(model.Rename);
    }

    [Fact]
    public void WhileAChangeRunsAnotherOneIsIgnored()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        model.Delete(second);
        model.Add();
        model.Delete(Library.Pets()[0].Id);
        var proceeded = 0;
        model.BeginRename(Library.Pets()[0].Id);
        model.UpdateDraft("Boncuk");
        model.EndRename(RenameSession.Request.Submit, () => proceeded++);

        Assert.Equal(1, _work.Pending);
        Assert.Equal(0, proceeded);
        _work.RunAll();
        Assert.Equal(["Pamuk"], Library.Pets().Select(pet => pet.Name));
    }

    // Review p5 M-4: a confirmed Delete or New Pet that arrives while an outside change is being read runs after it.

    [Fact]
    public void ADeleteAskedDuringAReloadRunsAfterIt()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        model.Reload();
        Assert.True(model.IsWorking);

        model.Delete(second);
        Assert.Equal(1, _work.Pending);
        _work.RunAll();

        Assert.Equal(["Pamuk"], Library.Pets().Select(pet => pet.Name));
        Assert.Equal(["Pamuk"], model.Pets.Select(pet => pet.Name));
        Assert.Null(model.Notice);
        Assert.False(model.IsWorking);
    }

    [Fact]
    public void ANewPetAskedDuringAReloadRunsAfterIt()
    {
        Library.AddPet("Pamuk");
        var model = Opened();
        model.Reload();

        model.Add();
        _work.RunAll();

        Assert.Equal(["Pamuk", "Pet 1"], Library.Pets().Select(pet => pet.Name));
        Assert.Equal(model.Pets.Single(pet => pet.Name == "Pet 1").Id, model.SelectedId);
        Assert.NotNull(model.Rename);
    }

    [Fact]
    public void ADeleteAskedDuringAReloadThatRemovesThePetDoesNothingMore()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        Library.Remove(second);
        model.Reload();

        model.Delete(second);
        _work.RunAll();

        Assert.Equal(["Pamuk"], Library.Pets().Select(pet => pet.Name));
        Assert.Equal(["Pamuk"], model.Pets.Select(pet => pet.Name));
        Assert.Null(model.Notice);
    }

    [Fact]
    public void RequestsQueuedDuringAReloadRunInTheOrderAsked()
    {
        var first = Library.AddPet("Pamuk").Id;
        Library.AddPet("Zeytin");
        var model = Opened();
        model.Reload();

        model.Delete(first);
        model.Add();
        _work.RunAll();

        Assert.Equal(["Zeytin", "Pet 1"], Library.Pets().Select(pet => pet.Name));
    }

    [Fact]
    public void AClosedWindowRunsNothingQueued()
    {
        Library.AddPet("Pamuk");
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        model.Reload();
        model.Delete(second);

        model.Stop();
        _work.RunAll();

        Assert.Equal(2, Library.Pets().Count);
    }

    // MARK: - Outside changes (PetLibraryModel.swift:86-98, 253-280)

    [Fact]
    public void AnOutsideRemovalOfTheSelectedPetIsReportedAndFallsBackToTheDefault()
    {
        var first = Library.AddPet("Pamuk").Id;
        var second = Library.AddPet("Zeytin").Id;
        var model = Opened();
        model.Select(second);
        var removed = new List<PetRecord>();
        model.SelectedPetRemoved = removed.Add;
        Library.Remove(second);
        model.Reload();
        _work.RunAll();

        Assert.Equal([new PetRecord(second, "Zeytin", Hidden: false)], removed);
        Assert.Equal(first, model.SelectedId);
    }

    [Fact]
    public void AnOutsideChangeThatEmptiesTheLibraryCreatesNoPet()
    {
        var model = Opened();
        var removed = new List<PetRecord>();
        model.SelectedPetRemoved = removed.Add;
        Library.Remove(model.SelectedId!);
        model.Reload();
        _work.RunAll();

        Assert.Empty(model.Pets);
        Assert.Null(model.SelectedId);
        Assert.Single(removed);
        Assert.Empty(Library.Pets());
        Assert.True(model.CanAdd);
    }

    [Fact]
    public void OutsideRenamesHidingAndNewPetsAreFollowed()
    {
        var first = Library.AddPet("Pamuk").Id;
        var model = Opened();
        Library.Rename(first, "Boncuk");
        Library.SetHidden(true, first);
        var added = Library.AddPet("Zeytin").Id;
        model.Reload();
        _work.RunAll();

        Assert.Equal([new PetRecord(first, "Boncuk", true), new PetRecord(added, "Zeytin", false)], model.Pets);
        Assert.Equal(first, model.SelectedId);
    }

    [Fact]
    public void ReloadsAreCoalesced()
    {
        var model = Opened();
        var started = _work.Started;
        model.Reload();
        model.Reload();
        model.Reload();
        Assert.Equal(1, _work.Pending);

        _work.RunBackground();
        model.Reload();
        model.Reload();
        _work.RunUi();
        Assert.True(model.IsWorking);
        _work.RunAll();
        // Two reads, each followed by its thumbnail job.
        Assert.Equal(4, _work.Started - started);
    }

    [Fact]
    public void AReloadAskedForDuringAChangeRunsAfterIt()
    {
        Library.AddPet("Pamuk");
        var model = Opened();
        model.Add();
        model.Reload();
        Assert.Equal(1, _work.Pending);
        var outside = Library.AddPet("Zeytin").Id;
        _work.RunOne();
        Assert.True(model.IsWorking);
        _work.RunAll();

        Assert.Contains(model.Pets, pet => pet.Id == outside);
    }

    [Fact]
    public void AfterStopNothingIsAppliedOrStarted()
    {
        var model = Opened();
        model.Reload();
        model.Stop();
        var changes = _changes;
        _work.RunAll();
        model.Reload();
        model.Add();

        Assert.Equal(changes, _changes);
        Assert.Equal(0, _work.Pending);
    }

    // MARK: - Thumbnails (PetLibraryModel.swift:282-303)

    [Fact]
    public void ThumbnailsAreTheFirstWalkFrameCroppedToItsOpaquePart()
    {
        var first = Library.AddPet("Pamuk").Id;
        var second = Library.AddPet("Zeytin").Id;
        Library.Writing(first, store => TestFrames.Save(store, PetAction.Walk, WalkFrames()));
        var model = Opened();

        var thumbnail = model.Thumbnails[first];
        Assert.Equal(6, thumbnail.Width);
        Assert.Equal(9, thumbnail.Height);
        Assert.False(model.Thumbnails.ContainsKey(second));
    }

    [Fact]
    public void ThumbnailsAreDecodedInTheirOwnBackgroundJob()
    {
        var first = Library.AddPet("Pamuk").Id;
        Library.Writing(first, store => TestFrames.Save(store, PetAction.Walk, WalkFrames()));
        var model = NewModel();
        model.Open(preferredName: null);
        _work.RunOne();

        Assert.Empty(model.Thumbnails);
        Assert.Equal(1, _work.Pending);
        _work.RunOne();
        Assert.True(model.Thumbnails.ContainsKey(first));
    }

    [Fact]
    public void AChangedPetGetsANewThumbnailAndARemovedOneLosesIt()
    {
        var first = Library.AddPet("Pamuk").Id;
        var second = Library.AddPet("Zeytin").Id;
        Library.Writing(first, store => TestFrames.Save(store, PetAction.Walk, WalkFrames()));
        Library.Writing(second, store => TestFrames.Save(store, PetAction.Walk, WalkFrames()));
        var model = Opened();
        Assert.Equal(6, model.Thumbnails[first].Width);

        Library.Writing(first, store => TestFrames.Save(store, PetAction.Walk, WalkFrames(width: 4)));
        Library.Remove(second);
        model.Reload();
        _work.RunAll();

        Assert.Equal(4, model.Thumbnails[first].Width);
        Assert.False(model.Thumbnails.ContainsKey(second));
    }

    [Fact]
    public void AnUnchangedPetIsNotDecodedAgain()
    {
        var first = Library.AddPet("Pamuk").Id;
        Library.Writing(first, store => TestFrames.Save(store, PetAction.Walk, WalkFrames()));
        var model = Opened();
        var thumbnail = model.Thumbnails[first];
        model.Reload();
        _work.RunAll();

        Assert.Same(thumbnail, model.Thumbnails[first]);
    }

    [Fact]
    public void AStaleThumbnailIsDropped()
    {
        var first = Library.AddPet("Pamuk").Id;
        Library.Writing(first, store => TestFrames.Save(store, PetAction.Walk, WalkFrames()));
        var model = NewModel();
        model.Open(preferredName: null);
        _work.RunOne();
        // The first thumbnail job decodes the old frame; the pet changes and a reload starts a second one.
        _work.RunBackground(0);
        Library.Writing(first, store => TestFrames.Save(store, PetAction.Walk, WalkFrames(width: 4)));
        model.Reload();
        _work.RunOne(1);
        _work.RunOne(1);
        Assert.Equal(4, model.Thumbnails[first].Width);

        _work.RunUi(0);
        Assert.Equal(4, model.Thumbnails[first].Width);
    }

    // MARK: - Writing (PetLibraryModel.swift:50-55)

    [Fact]
    public void GuardedWriteWritesThroughTheLibraryAndRefusesARemovedPet()
    {
        var model = Opened();
        var id = model.SelectedId!;
        model.GuardedWrite(id)(store => TestFrames.Save(store, PetAction.Walk, WalkFrames()));
        Assert.True(model.Store(id).LoadManifest().Actions.ContainsKey("walk"));

        Library.Remove(id);
        var error = Assert.Throws<PetLibraryException>(() =>
            model.GuardedWrite(id)(store => TestFrames.Save(store, PetAction.Walk, WalkFrames())));
        Assert.Equal(PetLibraryErrorKind.UnknownPet, error.Error.Kind);
    }

    // MARK: - Helpers

    private PetLibraryModel NewModel()
    {
        var model = new PetLibraryModel(Library, _settings, _work);
        model.Changed += () => _changes++;
        return model;
    }

    private PetLibraryModel Opened(string? preferredName = null)
    {
        var model = NewModel();
        model.Open(preferredName);
        _work.RunAll();
        return model;
    }

    /// <summary>Two 12 x 12 walk frames whose opaque part is <paramref name="width"/> x 9.</summary>
    private static List<RgbaImage> WalkFrames(int width = 6) =>
        [TestFrames.Canvas(12, 12, new PixelRect(1, 2, width, 9)), TestFrames.Canvas(12, 12, new PixelRect(2, 2, width, 9))];

    private void SetIndexVersion(int version)
    {
        var path = Path.Combine(Library.Root, "pets.json");
        var json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        json["version"] = version;
        File.WriteAllText(path, json.ToJsonString());
    }

    private sealed class RefusingRecycleBin : IRecycleBin
    {
        public void MoveToRecycleBin(string folderPath) =>
            throw new IOException($"The Recycle Bin refused {folderPath}.", unchecked((int)0x80070020));
    }

    private sealed class NoSignal : IChangeSignal
    {
        public void Post()
        {
        }
    }
}

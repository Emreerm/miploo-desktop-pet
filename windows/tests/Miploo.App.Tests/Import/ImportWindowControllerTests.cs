using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Tasks 3 and 5, without a window (Swift <c>ImportWindowController</c> and
/// <c>ImportWindowContent</c>): one window only; the window reads the library as it opens and shows the selected pet's
/// import, rebuilt when the selection changes; closing drops the models; chosen, dropped and launch files reach the
/// import; and nothing unsaved is dropped without asking (Cancel keeps everything). A real library, real settings and
/// the real reader; the work is run by hand.</summary>
public sealed class ImportWindowControllerTests : IDisposable
{
    private readonly ImportHarness _harness = new();
    private readonly List<FakeImportView> _views = [];

    public void Dispose() => _harness.Dispose();

    private ImportWindowController Make() => _harness.Controller(actions =>
    {
        var view = new FakeImportView(actions);
        _views.Add(view);
        return view;
    });

    /// <summary>Opened and the library read.</summary>
    private (ImportWindowController Controller, FakeImportView View) Opened()
    {
        var controller = Make();
        controller.Open();
        _harness.Work.RunAll();
        return (controller, _views[^1]);
    }

    /// <summary>A sheet loaded and not saved: work that would be lost.</summary>
    private static void LoadUnsaved(ImportWindowController controller, ScriptedWork work)
    {
        controller.FileChosen(ImportFiles.Walk);
        work.RunAll();
        Assert.True(controller.Model!.UnsavedChanges.NeedsConfirmation);
    }

    // MARK: - One window

    [Fact]
    public void OpeningShowsOneWindowAndAgainBringsItForward()
    {
        var controller = Make();
        Assert.False(controller.IsOpen);

        controller.Open();
        controller.Open();

        var view = Assert.Single(_views);
        Assert.Equal(["open", "forward"], view.Calls);
        Assert.True(controller.IsOpen);
    }

    [Fact]
    public void TheWindowReadsTheLibraryAndShowsTheSelectedPetsImport()
    {
        var controller = Make();
        controller.Open();

        var view = Assert.Single(_views);
        var (pets, model) = Assert.Single(view.Shown);
        Assert.Null(model);
        Assert.True(pets.IsWorking);

        _harness.Work.RunAll();

        Assert.Equal("Pet 1", pets.SelectedPet?.Name);
        Assert.NotNull(view.Model);
        Assert.Same(controller.Model, view.Model);
        Assert.Same(pets, view.Shown[^1].Pets);
    }

    [Fact]
    public void SelectingAnotherPetBuildsItsImport()
    {
        _harness.Library.AddPet("Pamuk");
        var zeytin = _harness.Library.AddPet("Zeytin").Id;
        var (controller, view) = Opened();
        var first = view.Model;

        controller.Select(zeytin);

        Assert.Equal(zeytin, controller.Pets!.SelectedId);
        Assert.NotNull(view.Model);
        Assert.NotSame(first, view.Model);
        Assert.Empty(view.Questions);
    }

    [Fact]
    public void ClosingDropsTheModelsAndTheNextOpeningStartsAfresh()
    {
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);
        var pets = controller.Pets;

        view.Close();

        Assert.False(controller.IsOpen);
        Assert.Null(controller.Pets);
        Assert.Null(controller.Model);
        pets!.Reload();
        Assert.Equal(0, _harness.Work.Pending);

        controller.Open();
        _harness.Work.RunAll();
        Assert.Equal(2, _views.Count);
        Assert.NotSame(pets, controller.Pets);
        Assert.Null(controller.Model!.SourceImage);
        Assert.Equal(["open"], _views[1].Calls);
    }

    [Fact]
    public void ASettingChangeRedrawsTheOpenWindowOnly()
    {
        var controller = Make();
        controller.SettingsChanged();
        controller.Open();

        controller.SettingsChanged();

        Assert.Equal(["open", "refresh"], Assert.Single(_views).Calls);
    }

    // MARK: - Files

    [Fact]
    public void AChosenFileIsLoaded()
    {
        var (controller, _) = Opened();

        controller.FileChosen(ImportFiles.Walk);
        _harness.Work.RunAll();

        Assert.Equal(1, _harness.Images.Reads);
        Assert.NotNull(controller.Model!.SourceImage);
        Assert.Equal("sample-walk.png", controller.Model.SourceName?.String("en"));
    }

    [Fact]
    public void ADroppedFileIsLoaded()
    {
        var (controller, _) = Opened();

        controller.DropFile(ImportFiles.Walk);
        _harness.Work.RunAll();

        Assert.NotNull(controller.Model!.SourceImage);
    }

    [Fact]
    public void AFileGivenAtOpeningWaitsForTheLibrary()
    {
        var controller = Make();

        controller.Open(ImportFiles.Walk);
        Assert.Equal(0, _harness.Images.Reads);
        _harness.Work.RunAll();

        Assert.Equal(1, _harness.Images.Reads);
        Assert.NotNull(controller.Model!.SourceImage);
    }

    [Fact]
    public void AFileGivenToAnOpenWindowIsLoaded()
    {
        var (controller, view) = Opened();

        controller.Open(ImportFiles.Walk);
        _harness.Work.RunAll();

        Assert.Equal(["open", "forward"], view.Calls);
        Assert.NotNull(controller.Model!.SourceImage);
    }

    [Fact]
    public void ChooseFileOpensTheDialogAtOnceWhenNothingIsUnsaved()
    {
        var (controller, view) = Opened();

        controller.ChooseFile();

        Assert.Equal(1, view.Picks);
        Assert.Empty(view.Questions);
    }

    [Fact]
    public void FilesWithNoWindowAreIgnored()
    {
        var controller = Make();

        controller.DropFile(ImportFiles.Walk);
        controller.FileChosen(ImportFiles.Walk);

        Assert.Equal(0, _harness.Work.Started);
    }

    // MARK: - Asking before work is dropped (Task 5)

    [Fact]
    public void ChooseFileWithUnsavedWorkAsksAndCancelKeepsIt()
    {
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);

        controller.ChooseFile();

        var (question, _) = Assert.Single(view.Questions);
        Assert.Equal(new ImportQuestion.Discard(UnsavedChanges.LossKind.Image, "Pet 1"), question);
        Assert.True(controller.IsConfirming);
        Assert.Equal(0, view.Picks);
        view.Answer(false);
        Assert.Equal(0, view.Picks);
        Assert.False(controller.IsConfirming);
        Assert.NotNull(controller.Model!.SourceImage);
    }

    [Fact]
    public void ChooseFileWithUnsavedWorkGoesOnAfterDiscard()
    {
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);

        controller.ChooseFile();
        view.Answer(true);

        Assert.Equal(1, view.Picks);
    }

    [Fact]
    public void ADropOverUnsavedWorkAsksFirst()
    {
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);
        var grid = ImportFiles.Grid;

        controller.DropFile(grid);
        Assert.Equal(0, _harness.Work.Pending);
        view.Answer(true);
        _harness.Work.RunAll();

        Assert.NotNull(controller.Model!.Grid);
    }

    [Fact]
    public void ASecondRequestWhileAQuestionIsUpIsIgnored()
    {
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);

        controller.DropFile(ImportFiles.Grid);
        controller.ChooseFile();
        controller.DropFile(ImportFiles.Grid);

        Assert.Single(view.Questions);
        view.Answer(false);
        Assert.Equal(0, view.Picks);
        Assert.Equal(0, _harness.Work.Pending);
    }

    [Fact]
    public void SelectingAnotherPetWithUnsavedWorkAsksFirst()
    {
        _harness.Library.AddPet("Pamuk");
        var zeytin = _harness.Library.AddPet("Zeytin").Id;
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);
        var model = controller.Model;

        controller.Select(zeytin);
        Assert.Equal(new ImportQuestion.Discard(UnsavedChanges.LossKind.Image, "Pamuk"), view.Questions[0].Question);
        view.Answer(false);
        Assert.Same(model, controller.Model);
        Assert.NotEqual(zeytin, controller.Pets!.SelectedId);

        controller.Select(zeytin);
        view.Answer(true);
        Assert.Equal(zeytin, controller.Pets.SelectedId);
        Assert.NotSame(model, controller.Model);
    }

    [Fact]
    public void NewPetWithUnsavedWorkAsksFirst()
    {
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);

        controller.Add();
        Assert.Equal(0, _harness.Work.Pending);
        view.Answer(true);
        _harness.Work.RunAll();

        Assert.Equal(2, _harness.Library.Pets().Count);
        Assert.Equal("Pet 2", controller.Pets!.SelectedPet?.Name);
    }

    [Fact]
    public void AnotherActionAsksOnlyWhenItWouldReplaceAStoredSheetWithChanges()
    {
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);

        // A loaded file stays on screen across tabs.
        controller.SelectAction(PetAction.Run);
        Assert.Empty(view.Questions);
        Assert.Equal(PetAction.Run, controller.Model!.SelectedAction);
    }

    [Fact]
    public void DeleteAsksWithThePetsNameAndCancelKeepsThePet()
    {
        var pamuk = _harness.Library.AddPet("Pamuk").Id;
        _harness.Library.AddPet("Zeytin");
        var (controller, view) = Opened();

        controller.Delete(pamuk);

        Assert.Equal(new ImportQuestion.Delete("Pamuk"), view.Questions[0].Question);
        view.Answer(false);
        Assert.Equal(0, _harness.Work.Pending);
        Assert.Equal(2, _harness.Library.Pets().Count);
    }

    [Fact]
    public void DeleteMovesThePetAwayAfterTheAnswer()
    {
        var pamuk = _harness.Library.AddPet("Pamuk").Id;
        _harness.Library.AddPet("Zeytin");
        var (controller, view) = Opened();

        controller.Delete(pamuk);
        view.Answer(true);
        _harness.Work.RunAll();

        Assert.Equal(["Zeytin"], _harness.Library.Pets().Select(pet => pet.Name));
        Assert.Equal("Zeytin", controller.Pets!.SelectedPet?.Name);
    }

    [Fact]
    public void ADeleteAnsweredAfterThePetWentElsewhereDeletesNothingElse()
    {
        var pamuk = _harness.Library.AddPet("Pamuk").Id;
        _harness.Library.AddPet("Zeytin");
        var (controller, view) = Opened();

        controller.Delete(pamuk);
        _harness.Library.Remove(pamuk);
        controller.LibraryChanged();
        _harness.Work.RunAll();
        view.Answer(true);
        _harness.Work.RunAll();

        Assert.Equal(["Zeytin"], _harness.Library.Pets().Select(pet => pet.Name));
    }

    [Fact]
    public void ADeleteWaitingForARenameDoesNotAskOverAnotherQuestion()
    {
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);
        var id = controller.Pets!.SelectedId!;
        controller.BeginRename();
        controller.UpdateDraft("Mia");

        controller.Delete(id);
        Assert.Equal(1, _harness.Work.Pending);
        controller.ChooseFile();
        _harness.Work.RunAll();

        var (question, _) = Assert.Single(view.Questions);
        Assert.IsType<ImportQuestion.Discard>(question);
        Assert.Equal("Mia", Assert.Single(_harness.Library.Pets()).Name);
    }

    [Fact]
    public void ClosingWithNothingUnsavedClosesAtOnce()
    {
        var (controller, view) = Opened();

        Assert.True(controller.CloseRequested());
        Assert.Empty(view.Questions);
    }

    [Fact]
    public void ClosingWithUnsavedWorkAsksAndClosesOnDiscard()
    {
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);

        Assert.False(controller.CloseRequested());
        view.Answer(false);
        Assert.True(controller.IsOpen);
        Assert.DoesNotContain("close", view.Calls);

        Assert.False(controller.CloseRequested());
        view.Answer(true);
        Assert.Contains("close", view.Calls);
        Assert.False(controller.IsOpen);
    }

    [Fact]
    public void ClosingWithAnInvalidNameOpenStaysOpen()
    {
        var (controller, view) = Opened();
        controller.BeginRename();
        controller.UpdateDraft("");

        Assert.False(controller.CloseRequested());

        Assert.Empty(view.Questions);
        Assert.NotNull(controller.Pets!.RenameProblem);
    }

    [Fact]
    public void QuittingWithNoWindowOrNothingUnsavedQuitsNow()
    {
        var controller = Make();
        Assert.Equal(QuitReply.Now, controller.RequestQuit(_ => Assert.Fail("no reply expected")));

        controller.Open();
        _harness.Work.RunAll();
        Assert.Equal(QuitReply.Now, controller.RequestQuit(_ => Assert.Fail("no reply expected")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void QuittingWithUnsavedWorkAsksAndRepliesLater(bool proceed)
    {
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);
        var replies = new List<bool>();

        Assert.Equal(QuitReply.Later, controller.RequestQuit(replies.Add));
        Assert.Empty(replies);
        Assert.Contains("forward", view.Calls);
        view.Answer(proceed);

        Assert.Equal([proceed], replies);
    }

    [Fact]
    public void QuittingWhileAQuestionIsUpIsCancelled()
    {
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);
        controller.ChooseFile();

        Assert.Equal(QuitReply.Cancel, controller.RequestQuit(_ => Assert.Fail("no reply expected")));
        Assert.Single(view.Questions);
    }

    // MARK: - The library changing under the window (Task 5)

    [Theory]
    [InlineData(false, L10n.Key.PetRemovedElsewhere)]
    [InlineData(true, L10n.Key.PetRemovedChangesDropped)]
    public void ASelectedPetRemovedElsewhereLeavesANotice(bool unsaved, L10n.Key expected)
    {
        var pamuk = _harness.Library.AddPet("Pamuk").Id;
        _harness.Library.AddPet("Zeytin");
        var (controller, _) = Opened();
        if (unsaved)
        {
            LoadUnsaved(controller, _harness.Work);
        }

        _harness.Library.Remove(pamuk);
        controller.LibraryChanged();
        _harness.Work.RunAll();

        Assert.Equal("Zeytin", controller.Pets!.SelectedPet?.Name);
        Assert.Equal(LocalizedText.Key(expected, new LocalizedText.Argument.Text("Pamuk")), controller.Pets.Notice);
        Assert.Null(controller.Model!.SourceImage);
    }

    [Fact]
    public void ADiscardAnsweredAfterThePetWasRemovedDoesNotActOnTheNextPet()
    {
        var pamuk = _harness.Library.AddPet("Pamuk").Id;
        _harness.Library.AddPet("Zeytin");
        var (controller, view) = Opened();
        LoadUnsaved(controller, _harness.Work);

        controller.ChooseFile();
        _harness.Library.Remove(pamuk);
        controller.LibraryChanged();
        _harness.Work.RunAll();
        view.Answer(true);

        Assert.Equal(0, view.Picks);
    }

    [Fact]
    public void LibraryChangesWithNoWindowAreIgnored()
    {
        var controller = Make();

        controller.LibraryChanged();

        Assert.Equal(0, _harness.Work.Started);
    }

    [Fact]
    public void TheHiddenPetsNameIsKnownWhileItIsNotOnTheDesktop()
    {
        var (controller, _) = Opened();
        Assert.Null(controller.HiddenPetName);

        _harness.Settings.IsHidden = true;

        Assert.Equal("Pet 1", controller.HiddenPetName);
    }
}

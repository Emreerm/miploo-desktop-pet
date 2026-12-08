using Miploo.App.Platform;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 1: <see cref="ImportModel"/>, the Mac's <c>ImportModel</c> (ImportModel.swift) with its slow
/// halves (decoding, the pipeline, PNG encoding, store reads) moved to <see cref="IImportWork"/>. The Mac has no tests
/// for this model (Tests/ holds only the core's suites); its rules come from the core types already ported with their
/// own tests (UnsavedChanges, FrameCountNotice, ScaleEstimator, ImportedSheet, GridImporter). These cases follow the
/// Swift source line by line, plus the Review Focus cases that need no window: bad files, stale results and save
/// failures. A real library in a temp folder; the work is run by hand.</summary>
public sealed class ImportModelTests : IDisposable
{
    private readonly TestLibrary _library = new("miploo-import-model");
    private readonly ImportFiles _files = new();
    private readonly ScriptedWork _work = new();
    private readonly CountingImageFile _images = new();
    private readonly string _id;
    private int _changes;

    public ImportModelTests()
    {
        _id = _library.Library.AddPet(name: null).Id;
    }

    public void Dispose()
    {
        _files.Dispose();
        _library.Dispose();
    }

    // MARK: - Opening (ImportModel.swift:70-75, 271-299)

    [Fact]
    public void AnEmptyPetShowsTheDropZoneOnceItsStoreIsRead()
    {
        var model = NewModel();
        _work.RunAll();

        Assert.False(model.IsProcessing);
        Assert.True(model.ShowsDropZone);
        Assert.Empty(model.Frames);
        Assert.Null(model.SourceImage);
        Assert.Null(model.SourceName);
        Assert.False(model.CanSave);
        Assert.Empty(model.ImportedActions);
        Assert.False(model.UnsavedChanges.NeedsConfirmation);
        Assert.Equal(PetAction.Walk, model.SelectedAction);
        Assert.Equal(1.0, model.Scale);
    }

    [Fact]
    public void OpeningReadsTheStoreOnlyInTheBackgroundHalf()
    {
        SaveStored(PetAction.Walk, Frames(4), excluded: [1]);
        var model = NewModel();

        Assert.Equal(1, _work.Pending);
        Assert.True(model.IsProcessing);
        Assert.Empty(model.Frames);
        // Loading what is stored is not unsaved work.
        Assert.False(model.UnsavedChanges.NeedsConfirmation);

        _work.RunBackground();
        Assert.Empty(model.Frames);
        _work.RunUi();
        Assert.Equal(4, model.Frames.Count);
    }

    [Fact]
    public void AStoredActionIsShownWithItsMarksScaleAndHint()
    {
        SaveStored(PetAction.Walk, Frames(4));
        SaveStored(PetAction.Sit, Frames(5), excluded: [0, 9], scale: 0.75, hint: 5);
        var model = NewModel();
        _work.RunAll();
        model.SelectedAction = PetAction.Sit;
        _work.RunAll();

        Assert.Equal(5, model.Frames.Count);
        Assert.Equal(new HashSet<int> { 0 }, model.Excluded.ToHashSet());
        Assert.Equal(0.75, model.Scale);
        Assert.Equal(5, model.FrameCountHint);
        Assert.Equal(LocalizedText.Key(L10n.Key.ImportStoredSheet), model.SourceName);
        Assert.NotNull(model.SourceImage);
        Assert.Equal(new HashSet<PetAction> { PetAction.Walk, PetAction.Sit }, model.ImportedActions.ToHashSet());
        Assert.True(model.WalkIsImported);
        Assert.NotNull(model.WalkReference);
        Assert.NotNull(model.WalkMetrics);
        Assert.False(model.UnsavedChanges.NeedsConfirmation);
        Assert.False(model.ShowsDropZone);
    }

    [Fact]
    public void AStoredSheetWithAHintIsDetectedAgainInItsOwnJob()
    {
        SaveStored(PetAction.Walk, Frames(3), hint: 3, source: Sheet());
        var model = NewModel();
        _work.RunOne();

        // Until the detection runs, the count is what is stored (ImportModel.swift:288).
        Assert.Equal(3, model.DetectedCount);
        Assert.Equal(1, _work.Pending);
        _work.RunOne();
        Assert.Equal(8, model.DetectedCount);
    }

    [Fact]
    public void AStaleDetectionIsDropped()
    {
        // The stored source detects as 5 frames; the file loaded meanwhile as 8.
        SaveStored(PetAction.Walk, Frames(3), hint: 3, source: ImportFiles.Rows(1, frames: 5));
        var model = NewModel();
        _work.RunOne();
        model.Load(ImportFiles.Walk);
        _work.RunOne(1);
        Assert.Equal(8, model.Frames.Count);
        model.StepperCount = 4;
        _work.RunOne(1);
        Assert.Equal(4, model.Frames.Count);
        Assert.Equal(8, model.DetectedCount);

        // The old detection finishes last.
        _work.RunOne(0);
        Assert.Equal(4, model.Frames.Count);
        Assert.Equal(8, model.DetectedCount);
        Assert.Equal(4, model.StepperCount);
    }

    [Fact]
    public void AStoredScaleIsClampedToTheSliderRange()
    {
        SaveStored(PetAction.Walk, Frames(4));
        SaveStored(PetAction.Run, Frames(4), scale: 3.5);
        var model = NewModel();
        _work.RunAll();
        model.SelectedAction = PetAction.Run;
        _work.RunAll();

        Assert.Equal(ImportModel.ScaleMaximum, model.Scale);
    }

    [Fact]
    public void AnUnreadableStoredActionShowsTheDropZone()
    {
        SaveStored(PetAction.Walk, Frames(4));
        File.WriteAllText(Path.Combine(_library.FolderOf(_id), "walk", "source.png"), "not a png");
        var model = NewModel();
        _work.RunAll();

        Assert.Empty(model.Frames);
        Assert.True(model.ShowsDropZone);
        Assert.Null(model.ErrorMessage);
    }

    // MARK: - Loading a file (ImportModel.swift:140-146, 192-246)

    [Fact]
    public void LoadingAFileReadsItInTheBackgroundOnly()
    {
        var model = Opened();
        model.Load(ImportFiles.Walk);

        Assert.True(model.IsProcessing);
        Assert.Equal(0, _images.Reads);
        Assert.Equal(LocalizedText.Verbatim("sample-walk.png"), model.SourceName);
        Assert.True(model.UnsavedChanges.HasFreshImage);
        Assert.False(model.CanSave);

        _work.RunBackground();
        Assert.Equal(1, _images.Reads);
        Assert.Empty(model.Frames);
        _work.RunUi();
        Assert.False(model.IsProcessing);
    }

    [Fact]
    public void AOneRowSheetIsLoadedAsOneAction()
    {
        var model = Opened();
        var before = _changes;
        model.Load(ImportFiles.Walk);
        _work.RunAll();

        Assert.Null(model.Grid);
        Assert.Equal(8, model.Frames.Count);
        Assert.Equal(8, model.DetectedCount);
        Assert.Empty(model.Excluded);
        Assert.Equal(1.0, model.Scale);
        Assert.NotNull(model.SourceImage);
        Assert.NotNull(model.FrameMetrics);
        Assert.True(model.CanSave);
        Assert.False(model.HasMismatch);
        Assert.False(model.ShowsDropZone);
        Assert.Equal(LocalizedText.Verbatim("sample-walk.png"), model.SourceName);
        Assert.Equal(UnsavedChanges.LossKind.Image, model.UnsavedChanges.Loss);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7], model.KeptIndices);
        Assert.Equal(before + 2, _changes);
    }

    [Fact]
    public void AnEightRowSheetIsLoadedAsAGrid()
    {
        var model = Opened();
        model.Load(ImportFiles.Grid);
        _work.RunAll();

        Assert.NotNull(model.Grid);
        Assert.Equal(8, model.Grid.Rows.Count);
        Assert.Empty(model.Frames);
        Assert.Equal(0, model.DetectedCount);
        Assert.Null(model.FrameCountHint);
        Assert.Equal(1.0, model.Scale);
        Assert.NotNull(model.SourceImage);
        Assert.True(model.CanSave);
        Assert.True(model.UnsavedChanges.HasFreshImage);
    }

    [Fact]
    public void AFileWithAnotherFrameCountShowsTheNotice()
    {
        var model = Opened();
        model.SelectedAction = PetAction.Sit;
        _work.RunAll();
        model.Load(ImportFiles.Walk);
        _work.RunAll();

        Assert.True(model.HasMismatch);
    }

    public static TheoryData<string> BadFiles => ["text", "empty", "missing", "photo", "seven", "nine", "huge", "throws"];

    [Theory]
    [MemberData(nameof(BadFiles))]
    public void ABadFileGivesItsReasonAndLeavesTheWindowUsable(string kind)
    {
        var model = Opened();
        var (path, expected) = BadFile(kind);
        model.Load(path);
        _work.RunAll();
        _images.Throws = null;

        Assert.Equal(expected, model.ErrorMessage);
        Assert.False(model.IsProcessing);
        Assert.Empty(model.Frames);
        Assert.Null(model.Grid);
        Assert.Null(model.SourceImage);
        Assert.Null(model.SourceName);
        Assert.True(model.ShowsDropZone);
        Assert.False(model.CanSave);
        Assert.False(model.UnsavedChanges.NeedsConfirmation);

        // Still usable: the next file loads and its error line is gone.
        model.Load(ImportFiles.Walk);
        Assert.Null(model.ErrorMessage);
        _work.RunAll();
        Assert.Equal(8, model.Frames.Count);
    }

    [Fact]
    public void AnOlderReadOfTheStoreDoesNotUndoANewerSave()
    {
        var model = NewModel();
        // The opening read sees no walk; its UI half comes after the save below.
        _work.RunBackground();
        model.Load(ImportFiles.Walk);
        _work.RunOne(1);
        model.Save();
        _work.RunOne(1);
        Assert.True(model.WalkIsImported);

        _work.RunUi(0);
        Assert.True(model.WalkIsImported);
    }

    [Fact]
    public void AGridSaveThatSavesNoRowLeavesTheSheetUnsaved()
    {
        // A file where the pet folder should be: every row fails to write.
        var blocker = _files.WriteBytes("blocker", [1]);
        var model = Opened(write: body => body(PetStore.WithCallerLocking(Path.Combine(blocker, "pet"))));
        model.Load(ImportFiles.Grid);
        _work.RunAll();
        model.Save();
        _work.RunAll();

        Assert.Empty(model.LastGridSave!.Saved);
        Assert.NotEmpty(model.LastGridSave.Skipped);
        Assert.All(model.LastGridSave.Skipped, skip => Assert.Equal(GridSkipReasonKind.SaveFailed, skip.Reason.Kind));
        Assert.True(model.UnsavedChanges.NeedsConfirmation);
    }

    [Fact]
    public void ASheetTenThousandPixelsWideLoads()
    {
        var wide = new RgbaImage(10_000, 60, fill: ImportFiles.Magenta);
        for (var frame = 0; frame < 8; frame++)
        {
            for (var y = 10; y < 50; y++)
            {
                for (var x = 200 + frame * 1_200; x < 240 + frame * 1_200; x++)
                {
                    wide.SetPixel(x, y, ImportFiles.Fur);
                }
            }
        }
        var model = Opened();
        model.Load(_files.Write("wide.png", wide));
        _work.RunAll();

        Assert.Null(model.ErrorMessage);
        Assert.Equal(8, model.Frames.Count);
        Assert.Equal(10_000, model.SourceImage!.Width);
        Assert.True(model.CanSave);
    }

    [Fact]
    public void AFailedFileDropsTheSheetThatWasShown()
    {
        var model = Opened();
        model.Load(ImportFiles.Walk);
        _work.RunAll();
        model.Load(_files.WriteBytes("bad.png", [1, 2, 3]));
        _work.RunAll();

        Assert.Empty(model.Frames);
        Assert.Equal(LocalizedText.Key(L10n.Key.ImportErrorUnreadable), model.ErrorMessage);
        // Mac: hasPendingFile = false, so another tab shows what is stored again.
        model.SelectedAction = PetAction.Run;
        Assert.Equal(1, _work.Pending);
    }

    [Fact]
    public void ANewerFileWinsWhateverOrderTheResultsComeIn()
    {
        var model = Opened();
        model.Load(ImportFiles.Grid);
        model.Load(ImportFiles.Walk);
        Assert.Equal(LocalizedText.Verbatim("sample-walk.png"), model.SourceName);

        _work.RunOne(1);
        Assert.Null(model.Grid);
        Assert.Equal(8, model.Frames.Count);
        var changes = _changes;

        _work.RunOne(0);
        Assert.Null(model.Grid);
        Assert.Equal(8, model.Frames.Count);
        Assert.Equal(changes, _changes);
    }

    [Fact]
    public void AnOlderFileFinishingFirstIsDroppedAndTheNewerOneStillApplies()
    {
        var model = Opened();
        model.Load(ImportFiles.Grid);
        model.Load(ImportFiles.Walk);

        _work.RunOne(0);
        Assert.True(model.IsProcessing);
        Assert.Null(model.Grid);
        _work.RunOne(0);
        Assert.False(model.IsProcessing);
        Assert.Equal(8, model.Frames.Count);
    }

    [Fact]
    public void AnOlderFailureDoesNotClearANewerSheet()
    {
        var model = Opened();
        model.Load(_files.WriteBytes("bad.png", []));
        model.Load(ImportFiles.Walk);
        _work.RunOne(1);
        _work.RunOne(0);

        Assert.Null(model.ErrorMessage);
        Assert.Equal(8, model.Frames.Count);
    }

    // MARK: - Frames, stepper, scale (ImportModel.swift:111-137, 148-154)

    [Fact]
    public void ToggleLeavesAFrameOutAndBackIn()
    {
        var model = LoadedWalk();
        model.Toggle(2);
        Assert.Equal([2], model.Excluded.Order());
        Assert.Equal([0, 1, 3, 4, 5, 6, 7], model.KeptIndices);
        Assert.Equal(UnsavedChanges.LossKind.Image, model.UnsavedChanges.Loss);

        model.Toggle(2);
        Assert.Empty(model.Excluded);
    }

    [Fact]
    public void ToggleOutsideTheFramesChangesNothing()
    {
        var model = LoadedWalk();
        var changes = _changes;
        model.Toggle(8);
        model.Toggle(-1);

        Assert.Empty(model.Excluded);
        Assert.Equal(changes, _changes);
    }

    [Fact]
    public void FewerThanTwoKeptFramesCannotBeSaved()
    {
        var model = LoadedWalk();
        for (var index = 0; index < 6; index++)
        {
            model.Toggle(index);
        }
        Assert.True(model.CanSave);
        model.Toggle(6);
        Assert.False(model.CanSave);
    }

    [Fact]
    public void TheStepperResplitsTheSheetWithTheHint()
    {
        var model = LoadedWalk();
        model.Toggle(1);
        model.StepperCount = 4;

        Assert.Equal(4, model.FrameCountHint);
        Assert.True(model.IsProcessing);
        _work.RunAll();
        Assert.Equal(4, model.Frames.Count);
        Assert.Empty(model.Excluded);
        Assert.Equal(8, model.DetectedCount);
        Assert.Equal(4, model.StepperCount);
        Assert.True(model.UnsavedChanges.HasFreshImage);
    }

    [Fact]
    public void TheStepperIsClampedAndASameValueDoesNothing()
    {
        var model = LoadedWalk();
        model.StepperCount = 8;
        Assert.Equal(0, _work.Pending);
        Assert.Null(model.FrameCountHint);

        model.StepperCount = 99;
        Assert.Equal(ImportModel.FrameCountMaximum, model.FrameCountHint);
        _work.RunAll();
        model.StepperCount = 0;
        Assert.Equal(ImportModel.FrameCountMinimum, model.FrameCountHint);
    }

    [Fact]
    public void TheStepperDoesNothingWithoutASheetOrOnAGrid()
    {
        var model = Opened();
        model.StepperCount = 3;
        Assert.Equal(0, _work.Pending);

        model.Load(ImportFiles.Grid);
        _work.RunAll();
        model.StepperCount = 3;
        Assert.Equal(0, _work.Pending);
    }

    [Fact]
    public void ResetScaleTakesTheSuggestion()
    {
        SaveStored(PetAction.Walk, Frames(4, height: 40));
        var model = NewModel();
        _work.RunAll();
        model.SelectedAction = PetAction.Run;
        _work.RunAll();
        model.Load(_files.Write("small-run.png", SmallRun()));
        _work.RunAll();

        Assert.NotEqual(1.0, model.SuggestedScale);
        Assert.Equal(model.SuggestedScale, model.Scale);
        model.Scale = 1.5;
        Assert.Equal(1.5, model.Scale);
        model.ResetScale();
        Assert.Equal(model.SuggestedScale, model.Scale);
    }

    [Fact]
    public void AChangedScaleOnAStoredSheetIsUnsavedWork()
    {
        SaveStored(PetAction.Walk, Frames(4));
        SaveStored(PetAction.Run, Frames(4), scale: 0.8);
        var model = NewModel();
        _work.RunAll();
        model.SelectedAction = PetAction.Run;
        _work.RunAll();
        Assert.False(model.UnsavedChanges.NeedsConfirmation);

        model.Scale = 0.9;
        Assert.Equal(UnsavedChanges.LossKind.Scale, model.UnsavedChanges.Loss);
        Assert.True(model.ShowingAnotherActionNeedsConfirmation);
    }

    // MARK: - Action tabs (ImportModel.swift:101-105, 250-259)

    [Fact]
    public void AnotherTabShowsWhatIsStoredForIt()
    {
        SaveStored(PetAction.Walk, Frames(4));
        SaveStored(PetAction.Run, Frames(6));
        var model = NewModel();
        _work.RunAll();
        Assert.Equal(4, model.Frames.Count);

        model.SelectedAction = PetAction.Run;
        // The old action's frames are not left on screen under the new tab while the store is read.
        Assert.Empty(model.Frames);
        Assert.True(model.IsProcessing);
        _work.RunAll();
        Assert.Equal(6, model.Frames.Count);

        model.SelectedAction = PetAction.Sleep;
        _work.RunAll();
        Assert.Empty(model.Frames);
        Assert.True(model.ShowsDropZone);
    }

    [Fact]
    public void ALoadedFileStaysAcrossTabsWithTheSuggestedScale()
    {
        SaveStored(PetAction.Walk, Frames(4, height: 40));
        var model = NewModel();
        _work.RunAll();
        model.Load(_files.Write("small-run.png", SmallRun()));
        _work.RunAll();
        Assert.Equal(1.0, model.Scale);

        model.SelectedAction = PetAction.Run;
        Assert.Equal(0, _work.Pending);
        Assert.Equal(4, model.Frames.Count);
        Assert.Equal(model.SuggestedScale, model.Scale);
        Assert.NotEqual(1.0, model.Scale);
        Assert.False(model.ShowingAnotherActionNeedsConfirmation);
    }

    [Fact]
    public void OnAGridTheTabOnlyPicksTheRow()
    {
        var model = Opened();
        model.Load(ImportFiles.Grid);
        _work.RunAll();
        model.SelectedAction = PetAction.Sleep;

        Assert.Equal(0, _work.Pending);
        Assert.NotNull(model.Grid);
        Assert.False(model.ShowingAnotherActionNeedsConfirmation);
    }

    [Fact]
    public void ASameTabChangesNothing()
    {
        var model = Opened();
        var changes = _changes;
        model.SelectedAction = PetAction.Walk;

        Assert.Equal(0, _work.Pending);
        Assert.Equal(changes, _changes);
    }

    [Fact]
    public void LeavingAStoredSheetWithChangedMarksNeedsConfirmation()
    {
        SaveStored(PetAction.Walk, Frames(4));
        var model = NewModel();
        _work.RunAll();
        Assert.False(model.ShowingAnotherActionNeedsConfirmation);

        model.Toggle(0);
        Assert.Equal(UnsavedChanges.LossKind.FrameMarks, model.UnsavedChanges.Loss);
        Assert.True(model.ShowingAnotherActionNeedsConfirmation);
    }

    [Fact]
    public void GridToggleChangesTheShownRowAndClearsTheGridOutcome()
    {
        var model = Opened();
        model.Load(ImportFiles.Grid);
        _work.RunAll();
        model.Save();
        _work.RunAll();
        Assert.NotNull(model.LastGridSave);

        model.SelectedAction = PetAction.Run;
        model.Toggle(0);
        Assert.Equal([0], model.Grid!.Excluded(PetAction.Run).Order());
        Assert.Empty(model.Grid.Excluded(PetAction.Walk));
        Assert.Null(model.LastGridSave);
        Assert.Equal(UnsavedChanges.LossKind.FrameMarks, model.UnsavedChanges.Loss);
    }

    // MARK: - Saving (ImportModel.swift:156-188)

    [Fact]
    public void SavingEncodesAndWritesInTheBackgroundHalf()
    {
        var model = LoadedWalk();
        model.Toggle(7);
        model.Save();

        Assert.True(model.IsSaving);
        Assert.False(model.CanSave);
        Assert.Empty(_library.Library.Store(_id).LoadManifest().Actions);

        _work.RunBackground();
        Assert.True(_library.Library.Store(_id).LoadManifest().Actions.ContainsKey("walk"));
        Assert.Null(model.LastSave);
        _work.RunUi();

        Assert.False(model.IsSaving);
        Assert.Equal(ImportModel.SaveResult.Saved, model.LastSave);
        Assert.Null(model.LastSaveFailure);
        Assert.Contains(PetAction.Walk, model.ImportedActions);
        Assert.False(model.UnsavedChanges.NeedsConfirmation);
        var entry = _library.Library.Store(_id).LoadManifest().Actions["walk"];
        Assert.Equal([7], entry.ExcludedFrames);
        Assert.Equal(8, entry.FrameCount);
        Assert.Equal(1.0, entry.Scale);
        Assert.Null(entry.FrameCountHint);
    }

    [Fact]
    public void AnotherActionWithoutWalkSaysWalkIsNeeded()
    {
        var model = Opened();
        model.SelectedAction = PetAction.Run;
        _work.RunAll();
        model.Load(ImportFiles.Walk);
        _work.RunAll();
        model.StepperCount = 6;
        _work.RunAll();
        model.Scale = 0.5;
        model.Save();
        _work.RunAll();

        Assert.Equal(ImportModel.SaveResult.SavedNeedsWalk, model.LastSave);
        var entry = _library.Library.Store(_id).LoadManifest().Actions["run"];
        Assert.Equal(0.5, entry.Scale);
        Assert.Equal(6, entry.FrameCountHint);
        Assert.False(model.UnsavedChanges.NeedsConfirmation);
    }

    [Fact]
    public void SaveDoesNothingWhenNothingCanBeSaved()
    {
        var model = Opened();
        model.Save();
        Assert.Equal(0, _work.Pending);
        Assert.False(model.IsSaving);
    }

    [Fact]
    public void ASecondSaveWhileSavingIsIgnored()
    {
        var model = LoadedWalk();
        model.Save();
        model.Save();
        Assert.Equal(1, _work.Pending);
    }

    [Fact]
    public void SavingAGridSavesEveryRowAndReportsTheOutcome()
    {
        var model = Opened();
        model.Load(ImportFiles.Grid);
        _work.RunAll();
        model.Save();
        _work.RunAll();

        var outcome = model.LastGridSave;
        Assert.NotNull(outcome);
        Assert.Equal(PetAction.GridOrder, outcome.Saved);
        Assert.Empty(outcome.Skipped);
        Assert.Null(model.LastSaveFailure);
        Assert.False(model.UnsavedChanges.NeedsConfirmation);
        Assert.Equal(PetAction.GridOrder.ToHashSet(), model.ImportedActions.ToHashSet());
        Assert.True(model.WalkIsImported);
        Assert.Equal(8, _library.Library.Store(_id).LoadManifest().Actions.Count);
    }

    [Fact]
    public void ARemovedPetIsReportedAsGoneAndNothingIsWritten()
    {
        var model = LoadedWalk();
        var gone = 0;
        model.PetGone = () => gone++;
        _library.Library.Remove(_id);
        model.Save();
        _work.RunAll();

        Assert.Equal(ImportModel.SaveFailure.PetGone, model.LastSaveFailure);
        Assert.Equal(1, gone);
        Assert.Null(model.LastSave);
        Assert.False(model.IsSaving);
        Assert.True(model.UnsavedChanges.HasFreshImage);
        Assert.False(Directory.Exists(_library.FolderOf(_id)));
    }

    [Fact]
    public void ABusyLibraryIsReportedAsBusy()
    {
        var model = LoadedWalk(write: _ => throw new FileLockException(FileLockError.TimedOut, "pets.lock"));
        model.Save();
        _work.RunAll();

        Assert.Equal(ImportModel.SaveFailure.Busy, model.LastSaveFailure);
        Assert.True(model.CanSave);
        Assert.True(model.UnsavedChanges.HasFreshImage);
    }

    [Fact]
    public void AnyOtherFailureIsReportedAsFailed()
    {
        var model = LoadedWalk(write: _ => throw new IOException("disk full"));
        model.Save();
        _work.RunAll();

        Assert.Equal(ImportModel.SaveFailure.Failed, model.LastSaveFailure);
        Assert.Null(model.LastSave);
        Assert.True(model.CanSave);
    }

    [Fact]
    public void ALockThatCannotBeOpenedIsAFailureNotBusy()
    {
        var model = LoadedWalk(write: _ => throw new FileLockException(FileLockError.OpenFailed, "pets.lock"));
        model.Save();
        _work.RunAll();

        Assert.Equal(ImportModel.SaveFailure.Failed, model.LastSaveFailure);
    }

    [Fact]
    public void ANewSheetClearsTheSaveFailure()
    {
        var model = LoadedWalk(write: _ => throw new IOException("disk full"));
        model.Save();
        _work.RunAll();
        model.Load(ImportFiles.Walk);
        _work.RunAll();

        Assert.Null(model.LastSaveFailure);
    }

    [Fact]
    public void ASaveFinishingAfterANewerFileDoesNotMarkTheNewerFileSaved()
    {
        var model = LoadedWalk();
        model.Save();
        model.Load(ImportFiles.Grid);
        _work.RunOne(0);
        _work.RunAll();

        Assert.NotNull(model.Grid);
        Assert.True(model.UnsavedChanges.HasFreshImage);
        Assert.Null(model.LastSave);
        // The store did change, so what is imported is read again.
        Assert.Contains(PetAction.Walk, model.ImportedActions);
    }

    [Fact]
    public void AFrameLeftOutDuringASaveStaysUnsaved()
    {
        var model = LoadedWalk();
        model.Save();
        model.Toggle(3);
        _work.RunAll();

        Assert.Equal(UnsavedChanges.LossKind.FrameMarks, model.UnsavedChanges.Loss);
        Assert.Empty(_library.Library.Store(_id).LoadManifest().Actions["walk"].ExcludedFrames);
    }

    [Fact]
    public void ASavedFileIsThenTreatedAsStoredWhenTheTabChanges()
    {
        var model = LoadedWalk();
        model.Save();
        _work.RunAll();

        model.SelectedAction = PetAction.Run;
        Assert.Equal(1, _work.Pending);
        _work.RunAll();
        Assert.Empty(model.Frames);
        model.SelectedAction = PetAction.Walk;
        _work.RunAll();
        Assert.Equal(LocalizedText.Key(L10n.Key.ImportStoredSheet), model.SourceName);
        Assert.Equal(8, model.Frames.Count);
    }

    // MARK: - Status lines (ImportWindow.swift:423-480, 513-519)

    [Fact]
    public void StatusLinesFollowTheMacOrder()
    {
        var model = LoadedWalk();
        Assert.Empty(model.StatusLines(hiddenPetName: null, "en"));

        for (var index = 0; index < 7; index++)
        {
            model.Toggle(index);
        }
        Assert.Equal([new ImportStatusLine(L10n.String(L10n.Key.ImportNeedTwoFrames, "en"), ImportStatusSymbol.Attention)],
                     model.StatusLines(null, "en"));
        for (var index = 0; index < 7; index++)
        {
            model.Toggle(index);
        }

        model.Save();
        _work.RunAll();
        Assert.Equal([new ImportStatusLine(L10n.String(L10n.Key.ImportSaved, "en"), ImportStatusSymbol.Success)],
                     model.StatusLines(null, "en"));
        Assert.Equal([new ImportStatusLine(L10n.Format(L10n.Key.ImportSavedHidden, "tr", "Pamuk"), ImportStatusSymbol.Success)],
                     model.StatusLines("Pamuk", "tr"));
    }

    [Fact]
    public void ASaveFailureLineComesFirst()
    {
        var model = LoadedWalk(write: _ => throw new FileLockException(FileLockError.TimedOut, "pets.lock"));
        model.Save();
        _work.RunAll();

        Assert.Equal([new ImportStatusLine(L10n.String(L10n.Key.ImportLibraryBusy, "en"), ImportStatusSymbol.Warning)],
                     model.StatusLines(null, "en"));
    }

    [Fact]
    public void AnotherActionWithoutWalkGetsTheWalkHint()
    {
        var model = Opened();
        model.SelectedAction = PetAction.Run;
        _work.RunAll();
        model.Load(ImportFiles.Walk);
        _work.RunAll();

        Assert.Equal([new ImportStatusLine(L10n.String(L10n.Key.ImportNeedsWalk, "en"), ImportStatusSymbol.Info)],
                     model.StatusLines(null, "en"));
    }

    [Fact]
    public void GridStatusListsSavedSkippedAndKeptActions()
    {
        SaveStored(PetAction.Walk, Frames(4));
        var model = NewModel();
        _work.RunAll();
        model.Load(_files.Write("two-rows.png", ImportFiles.Rows(8)));
        _work.RunAll();
        // Leave every walk frame but one out: walk is skipped, the stored walk is kept.
        for (var index = 0; index < 5; index++)
        {
            model.Toggle(index);
        }
        model.Save();
        _work.RunAll();

        var lines = model.StatusLines("Pamuk", "en");
        var saved = string.Join(", ", PetAction.GridOrder.Where(action => action != PetAction.Walk)
            .Select(action => L10n.String(ImportText.TitleKey(action), "en")));
        Assert.Equal(
            [
                new ImportStatusLine(L10n.Format(L10n.Key.ImportGridSaved, "en", saved), ImportStatusSymbol.Success),
                new ImportStatusLine(L10n.Format(L10n.Key.ImportGridSkipped, "en",
                    $"Walk ({L10n.String(L10n.Key.ImportGridReasonTooFew, "en")})"), ImportStatusSymbol.Warning),
                new ImportStatusLine(L10n.Format(L10n.Key.ImportGridKeptFromBefore, "en", "Walk"), ImportStatusSymbol.Info),
                new ImportStatusLine(L10n.Format(L10n.Key.ImportPetHidden, "en", "Pamuk"), ImportStatusSymbol.Hidden),
            ],
            lines);
    }

    [Fact]
    public void AGridWithNothingToSaveSaysKeepTwoFrames()
    {
        var model = Opened();
        model.Load(ImportFiles.Grid);
        _work.RunAll();
        foreach (var action in PetAction.GridOrder)
        {
            model.SelectedAction = action;
            for (var index = 1; index < model.Grid!.Frames(action).Count; index++)
            {
                model.Toggle(index);
            }
        }

        Assert.False(model.CanSave);
        Assert.Equal([new ImportStatusLine(L10n.String(L10n.Key.ImportNeedTwoFrames, "en"), ImportStatusSymbol.Attention)],
                     model.StatusLines(null, "en"));
    }

    // MARK: - SpriteMetrics (ImportModel.swift:333-350)

    [Fact]
    public void SpriteMetricsTakeTheSmallestBottomInset()
    {
        var high = TestFrames.Canvas(10, 20, new PixelRect(2, 2, 4, 6));
        var low = TestFrames.Canvas(10, 20, new PixelRect(2, 10, 4, 7));
        var empty = TestFrames.Canvas(10, 20, block: null);
        var metrics = SpriteMetrics.Of([high, low, empty]);

        Assert.NotNull(metrics);
        Assert.Equal(10, metrics.Width);
        Assert.Equal(20, metrics.Height);
        Assert.Equal(3, metrics.BottomInset);
        Assert.Equal(17, metrics.StandingHeight);
        Assert.Null(SpriteMetrics.Of([]));
        Assert.Equal(0, SpriteMetrics.Of([empty])!.BottomInset);
    }

    // MARK: - Helpers

    private ImportModel NewModel(ImportModel.GuardedWrite? write = null)
    {
        var model = new ImportModel(_library.Library.Store(_id), write ?? (body => _library.Library.Writing(_id, body)),
            _images, _work);
        model.Changed += () => _changes++;
        return model;
    }

    private ImportModel Opened(ImportModel.GuardedWrite? write = null)
    {
        var model = NewModel(write);
        _work.RunAll();
        return model;
    }

    private ImportModel LoadedWalk(ImportModel.GuardedWrite? write = null)
    {
        var model = Opened(write);
        model.Load(ImportFiles.Walk);
        _work.RunAll();
        Assert.Equal(8, model.Frames.Count);
        return model;
    }

    private (string Path, LocalizedText Expected) BadFile(string kind)
    {
        var unreadable = LocalizedText.Key(L10n.Key.ImportErrorUnreadable);
        switch (kind)
        {
            case "text":
                return (_files.WriteBytes("notes.png", "hello, not an image"u8.ToArray()), unreadable);
            case "empty":
                return (_files.WriteBytes("empty.png", []), unreadable);
            case "missing":
                return (_files.Missing("gone.png"), unreadable);
            case "photo":
                return (_files.Write("photo.png", ImportFiles.Photo()), LocalizedText.Key(L10n.Key.ImportErrorNoBackground));
            case "seven":
                return (_files.Write("seven.png", ImportFiles.Rows(7)),
                    LocalizedText.Key(L10n.Key.ImportErrorRowCount, new LocalizedText.Argument.Int(7), new LocalizedText.Argument.Int(8)));
            case "nine":
                return (_files.Write("nine.png", ImportFiles.Rows(9)),
                    LocalizedText.Key(L10n.Key.ImportErrorRowCount, new LocalizedText.Argument.Int(9), new LocalizedText.Argument.Int(8)));
            case "huge":
                _images.Throws = new ImageTooLargeException(20_000, 20_000);
                return (ImportFiles.Walk, unreadable);
            default:
                _images.Throws = new InvalidOperationException("decoder bug");
                return (ImportFiles.Walk, unreadable);
        }
    }

    /// <summary>The Mac's walk fixture saved as the first frames of a walk sheet: a real source image, so a stored
    /// hint can be detected again.</summary>
    private static RgbaImage Sheet() => RgbaImage.Load(ImportFiles.Walk);

    /// <summary>A one-row sheet of four 10-px-tall blocks: run frames much smaller than a 40-px walk.</summary>
    private static RgbaImage SmallRun()
    {
        var image = new RgbaImage(5 + 4 * 35, 40, fill: ImportFiles.Magenta);
        for (var frame = 0; frame < 4; frame++)
        {
            for (var y = 20; y < 30; y++)
            {
                for (var x = 5 + frame * 35; x < 30 + frame * 35; x++)
                {
                    image.SetPixel(x, y, ImportFiles.Fur);
                }
            }
        }
        return image;
    }

    private static List<RgbaImage> Frames(int count, int height = 20) =>
        Enumerable.Range(0, count)
            .Select(index => TestFrames.Canvas(30, height + 4, new PixelRect(2 + index % 3, 2, 20, height)))
            .ToList();

    private void SaveStored(PetAction action, IReadOnlyList<RgbaImage> frames, IReadOnlyCollection<int>? excluded = null,
                            double scale = 1.0, int? hint = null, RgbaImage? source = null) =>
        _library.Library.Writing(_id, store =>
            store.SaveAction(action, source ?? frames[0], frames, excluded ?? [], scale, hint));
}

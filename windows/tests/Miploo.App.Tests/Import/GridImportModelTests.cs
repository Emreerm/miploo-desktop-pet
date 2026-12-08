using Miploo.App.Platform;
using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 1: <see cref="LoadedSheet"/> and <see cref="GridImportState"/> (GridImportModel.swift). The Mac
/// has no tests for them; these follow its source, on the Mac's own grid fixture.</summary>
public sealed class GridImportModelTests : IDisposable
{
    private readonly ImportFiles _files = new();

    public void Dispose() => _files.Dispose();

    // MARK: - LoadedSheet.load (GridImportModel.swift:16-27)

    [Fact]
    public void AOneRowFileIsASingleSheet()
    {
        var single = Assert.IsType<LoadedSheet.Single>(LoadedSheet.Load(ImportFiles.Walk, new SkiaImageFile()));
        Assert.Equal(8, single.Sheet.Frames.Count);
        Assert.Equal(2172, single.Image.Width);
    }

    [Fact]
    public void AnEightRowFileIsAGrid()
    {
        var grid = Assert.IsType<LoadedSheet.Grid>(LoadedSheet.Load(ImportFiles.Grid, new SkiaImageFile()));
        Assert.Equal(PetAction.GridOrder, grid.Rows.Select(row => row.Action));
    }

    [Fact]
    public void AnyReadFailureIsUnreadable()
    {
        var images = new CountingImageFile { Throws = new IOException("locked") };
        Assert.Throws<LoadedSheetUnreadableException>(() => LoadedSheet.Load(ImportFiles.Walk, images));
        Assert.Throws<LoadedSheetUnreadableException>(() => LoadedSheet.Load(_files.Missing("gone.png"), new SkiaImageFile()));
    }

    [Fact]
    public void PipelineErrorsPassThroughUnchanged()
    {
        var error = Assert.Throws<SpriteSheetException>(() =>
            LoadedSheet.Load(_files.Write("seven.png", ImportFiles.Rows(7)), new SkiaImageFile()));
        Assert.Equal(SpriteSheetError.RowCountMismatch(found: 7, expected: 8), error.Error);
    }

    // MARK: - GridImportState (GridImportModel.swift:31-115)

    [Fact]
    public void RowsArePlacedTopToBottomFromOne()
    {
        var state = new GridImportState(TestFrames.SampleGrid);
        Assert.Equal(1, state.Position(PetAction.GridOrder[0]));
        Assert.Equal(8, state.Position(PetAction.GridOrder[7]));
        Assert.Same(TestFrames.SampleGrid[2], state.Row(PetAction.GridOrder[2]));

        var partial = new GridImportState([TestFrames.SampleGrid[3]]);
        Assert.Null(partial.Position(PetAction.GridOrder[0]));
        Assert.Null(partial.Row(PetAction.GridOrder[0]));
        Assert.Null(partial.Sheet(PetAction.GridOrder[0]));
        Assert.Empty(partial.Frames(PetAction.GridOrder[0]));
    }

    [Fact]
    public void ToggleMakesANewStateAndLeavesTheOldOneAsItWas()
    {
        var state = new GridImportState(TestFrames.SampleGrid);
        var walk = PetAction.Walk;
        var count = state.Frames(walk).Count;

        var toggled = state.Toggled(walk, 1);
        Assert.Empty(state.Excluded(walk));
        Assert.Equal([1], toggled.Excluded(walk).Order());
        Assert.Equal(count - 1, toggled.KeptCount(walk));
        Assert.Equal(count - 1, toggled.KeptFrames(walk).Count);
        Assert.DoesNotContain(state.Frames(walk)[1], toggled.KeptFrames(walk));
        Assert.Equal([1], toggled.AllExcluded[walk].Order());

        Assert.Empty(toggled.Toggled(walk, 1).Excluded(walk));
    }

    [Fact]
    public void ToggleOutsideARowsFramesReturnsTheSameState()
    {
        var state = new GridImportState(TestFrames.SampleGrid);
        var walk = PetAction.Walk;
        Assert.Same(state, state.Toggled(walk, state.Frames(walk).Count));
        Assert.Same(state, state.Toggled(walk, -1));
    }

    [Fact]
    public void AFailedRowShowsItsCropAndItsReason()
    {
        var failed = new GridRow(PetAction.Sleep, ImportFiles.Photo(), SheetResult.Failure(SpriteSheetError.NoBackground));
        var state = new GridImportState([TestFrames.SampleGrid[0], failed]);

        Assert.Same(failed.Source, state.FailedRowImage(PetAction.Sleep));
        Assert.Null(state.FailedRowImage(TestFrames.SampleGrid[0].Action));
        Assert.Empty(state.Frames(PetAction.Sleep));
        Assert.Equal(0, state.KeptCount(PetAction.Sleep));
        Assert.Equal(GridSkipReason.UnreadableRow(SpriteSheetError.NoBackground), state.SkipReason(PetAction.Sleep));
        Assert.Null(state.SkipReason(TestFrames.SampleGrid[0].Action));
        Assert.True(state.CanSaveAny);
        // Toggling a failed row changes nothing.
        Assert.Same(state, state.Toggled(PetAction.Sleep, 0));
    }

    [Fact]
    public void NothingToSaveWhenEveryRowKeepsFewerThanTwoFrames()
    {
        var walk = TestFrames.SampleGrid.First(row => row.Action == PetAction.Walk);
        var state = new GridImportState([walk]);
        for (var index = 0; index < state.Frames(PetAction.Walk).Count - 2; index++)
        {
            state = state.Toggled(PetAction.Walk, index);
        }
        Assert.True(state.CanSaveAny);
        state = state.Toggled(PetAction.Walk, state.Frames(PetAction.Walk).Count - 1);
        Assert.False(state.CanSaveAny);
        Assert.Equal(GridSkipReason.TooFewFrames, state.SkipReason(PetAction.Walk));
    }

    public static TheoryData<GridSkipReason, L10n.Key> Reasons => new()
    {
        { GridSkipReason.UnreadableRow(SpriteSheetError.NoBackground), L10n.Key.ImportGridReasonNoBackground },
        { GridSkipReason.UnreadableRow(SpriteSheetError.NoFrames), L10n.Key.ImportGridReasonNoFrames },
        { GridSkipReason.UnreadableRow(SpriteSheetError.RowCountMismatch(2, 8)), L10n.Key.ImportGridReasonUnreadable },
        { GridSkipReason.TooFewFrames, L10n.Key.ImportGridReasonTooFew },
        { GridSkipReason.SaveFailed, L10n.Key.ImportGridReasonSaveFailed },
    };

    [Theory]
    [MemberData(nameof(Reasons))]
    public void EachSkipReasonHasItsLine(GridSkipReason reason, L10n.Key key) =>
        Assert.Equal(key, GridImportState.MessageKey(reason));

    public static TheoryData<PetAction, L10n.Key> Titles => new()
    {
        { PetAction.Idle, L10n.Key.ActionIdle },
        { PetAction.Sit, L10n.Key.ActionSit },
        { PetAction.Walk, L10n.Key.ActionWalk },
        { PetAction.Run, L10n.Key.ActionRun },
        { PetAction.Stretch, L10n.Key.ActionStretch },
        { PetAction.Sleep, L10n.Key.ActionSleep },
        { PetAction.Fall, L10n.Key.ActionFall },
        { PetAction.Petted, L10n.Key.ActionPetted },
    };

    [Theory]
    [MemberData(nameof(Titles))]
    public void EachActionHasItsTitle(PetAction action, L10n.Key key) => Assert.Equal(key, ImportText.TitleKey(action));
}

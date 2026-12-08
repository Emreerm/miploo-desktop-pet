namespace Miploo.Core.Tests;

public sealed class UnsavedChangesTests
{
    private static Dictionary<PetAction, IReadOnlySet<int>> Marks(params (PetAction Action, int[] Frames)[] entries) =>
        entries.ToDictionary(entry => entry.Action, entry => (IReadOnlySet<int>)entry.Frames.ToHashSet());

    [Fact]
    public void NothingLoadedNeedsNoConfirmation()
    {
        var changes = new UnsavedChanges();
        Assert.Null(changes.Loss);
        Assert.False(changes.NeedsConfirmation);
    }

    [Fact]
    public void FreshImageNeedsConfirmation()
    {
        var changes = new UnsavedChanges(hasFreshImage: true, marks: Marks((PetAction.Walk, [])), savedMarks: Marks());
        Assert.Equal(UnsavedChanges.LossKind.Image, changes.Loss);
        Assert.True(changes.NeedsConfirmation);
    }

    [Fact]
    public void StoredSheetWithTheSameMarksNeedsNoConfirmation()
    {
        var changes = new UnsavedChanges(hasFreshImage: false, marks: Marks((PetAction.Walk, [1, 3])),
                                         savedMarks: Marks((PetAction.Walk, [3, 1])));
        Assert.False(changes.NeedsConfirmation);
    }

    [Fact]
    public void ChangedMarksNeedConfirmationEvenWithTheSameCount()
    {
        var changes = new UnsavedChanges(hasFreshImage: false, marks: Marks((PetAction.Walk, [2])),
                                         savedMarks: Marks((PetAction.Walk, [1])));
        Assert.Equal(UnsavedChanges.LossKind.FrameMarks, changes.Loss);
    }

    [Fact]
    public void AddedOrClearedMarksNeedConfirmation()
    {
        Assert.True(new UnsavedChanges(marks: Marks((PetAction.Sit, [0])), savedMarks: Marks()).NeedsConfirmation);
        Assert.True(new UnsavedChanges(marks: Marks((PetAction.Sit, [])), savedMarks: Marks((PetAction.Sit, [0])))
            .NeedsConfirmation);
    }

    [Fact]
    public void AnActionWithNoMarksEqualsAMissingOne()
    {
        Assert.False(new UnsavedChanges(marks: Marks((PetAction.Walk, []), (PetAction.Run, [])), savedMarks: Marks())
            .NeedsConfirmation);
    }

    [Fact]
    public void GridWithMarksNeedsConfirmation()
    {
        var changes = new UnsavedChanges(hasFreshImage: true, marks: Marks((PetAction.Walk, [0]), (PetAction.Sleep, [5])),
                                         savedMarks: Marks());
        Assert.Equal(UnsavedChanges.LossKind.Image, changes.Loss);
    }

    [Fact]
    public void GridWithoutMarksButUnsavedNeedsConfirmation()
    {
        Assert.Equal(UnsavedChanges.LossKind.Image,
                     new UnsavedChanges(hasFreshImage: true, marks: Marks(), savedMarks: Marks()).Loss);
    }

    [Fact]
    public void SavedGridIsCleanUntilItsMarksChange()
    {
        var saved = Marks((PetAction.Walk, [0]));
        Assert.False(new UnsavedChanges(hasFreshImage: false, marks: saved, savedMarks: saved).NeedsConfirmation);
        Assert.Equal(UnsavedChanges.LossKind.FrameMarks,
                     new UnsavedChanges(hasFreshImage: false, marks: Marks((PetAction.Walk, [0, 1])), savedMarks: saved).Loss);
    }

    // Scale (fix round 1, M3)

    [Fact]
    public void ChangedScaleOnAStoredActionNeedsConfirmation()
    {
        var changes = new UnsavedChanges(marks: Marks((PetAction.Sit, [])), savedMarks: Marks((PetAction.Sit, [])),
                                         scale: 0.8, savedScale: 0.6);
        Assert.Equal(UnsavedChanges.LossKind.Scale, changes.Loss);
    }

    [Fact]
    public void ScaleWithinDisplayPrecisionIsUnchanged()
    {
        Assert.False(new UnsavedChanges(scale: 0.601, savedScale: 0.6).NeedsConfirmation);
        Assert.True(new UnsavedChanges(scale: 0.61, savedScale: 0.6).NeedsConfirmation);
    }

    [Fact]
    public void ScaleWithoutAStoredScaleCountsForNothing()
    {
        Assert.False(new UnsavedChanges(scale: 0.8, savedScale: null).NeedsConfirmation);
        Assert.False(new UnsavedChanges(scale: null, savedScale: 0.8).NeedsConfirmation);
    }

    [Fact]
    public void MarksAreReportedBeforeScale()
    {
        Assert.Equal(UnsavedChanges.LossKind.FrameMarks,
                     new UnsavedChanges(marks: Marks((PetAction.Sit, [1])), savedMarks: Marks(), scale: 0.8, savedScale: 0.6)
                         .Loss);
    }

    // Switching the action tab (fix round 1, M2)

    [Fact]
    public void SwitchingActionOnAStoredSheetWithChangesAsks()
    {
        var changes = new UnsavedChanges(marks: Marks((PetAction.Walk, [2])), savedMarks: Marks((PetAction.Walk, [])));
        Assert.True(changes.NeedsConfirmationToShowAnotherAction(keepsSheet: false));
    }

    [Fact]
    public void SwitchingActionKeepsALoadedFileOrGridSoItDoesNotAsk()
    {
        var changes = new UnsavedChanges(hasFreshImage: true, marks: Marks((PetAction.Walk, [2])), savedMarks: Marks());
        Assert.False(changes.NeedsConfirmationToShowAnotherAction(keepsSheet: true));
    }

    [Fact]
    public void SwitchingActionAfterAReSplitOfAStoredSheetAsks()
    {
        var changes = new UnsavedChanges(hasFreshImage: true, marks: Marks((PetAction.Walk, [])),
                                         savedMarks: Marks((PetAction.Walk, [])));
        Assert.True(changes.NeedsConfirmationToShowAnotherAction(keepsSheet: false));
    }

    [Fact]
    public void SwitchingActionWithNothingChangedDoesNotAsk()
    {
        Assert.False(new UnsavedChanges(marks: Marks((PetAction.Walk, [1])), savedMarks: Marks((PetAction.Walk, [1])))
            .NeedsConfirmationToShowAnotherAction(keepsSheet: false));
    }

    // Port-only

    /// <summary>Swift's struct is a value: equal when every field is equal, sets compared by content.</summary>
    [Fact]
    public void ChangesCompareByValueAndCopyTheCallersMarks()
    {
        var marks = new Dictionary<PetAction, IReadOnlySet<int>> { [PetAction.Walk] = new HashSet<int> { 1, 2 } };
        var changes = new UnsavedChanges(marks: marks, savedMarks: Marks((PetAction.Walk, [2, 1])), scale: 0.5);
        Assert.Equal(new UnsavedChanges(marks: Marks((PetAction.Walk, [2, 1])), savedMarks: Marks((PetAction.Walk, [1, 2])),
                                        scale: 0.5), changes);
        Assert.NotEqual(new UnsavedChanges(marks: Marks((PetAction.Walk, [1])), savedMarks: Marks((PetAction.Walk, [1, 2])),
                                           scale: 0.5), changes);

        marks[PetAction.Walk] = new HashSet<int> { 7 };
        Assert.False(changes.NeedsConfirmation, "a later change to the caller's dictionary does not leak in");
    }

    /// <summary>NaN or infinite scales never count as a change (Swift: <c>abs(NaN) &gt;= tolerance</c> is false).</summary>
    [Fact]
    public void NonFiniteScalesFollowSwiftComparison()
    {
        Assert.False(new UnsavedChanges(scale: double.NaN, savedScale: 0.6).NeedsConfirmation);
        Assert.True(new UnsavedChanges(scale: double.PositiveInfinity, savedScale: 0.6).NeedsConfirmation);
        Assert.Equal(0.005, UnsavedChanges.ScaleTolerance);
    }
}

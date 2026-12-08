namespace Miploo.Core.Tests;

public class FrameCountNoticeTests
{
    [Fact]
    public void FreshSheetWhoseCountDiffersShowsTheNotice()
    {
        Assert.True(FrameCountNotice.Shows(PetAction.Walk, detected: 6, origin: FrameCountNotice.Origin.Fresh));
        Assert.True(FrameCountNotice.Shows(PetAction.Walk, detected: 7, origin: FrameCountNotice.Origin.Fresh));
        Assert.True(FrameCountNotice.Shows(PetAction.Idle, detected: 8, origin: FrameCountNotice.Origin.Fresh));
    }

    [Fact]
    public void SheetWithTheActionsCountShowsNothing()
    {
        foreach (var action in PetAction.AllCases)
        {
            foreach (var origin in new[]
                     {
                         FrameCountNotice.Origin.Fresh, FrameCountNotice.Origin.Stored(frameCountHint: null),
                         FrameCountNotice.Origin.Stored(frameCountHint: 8),
                     })
            {
                Assert.False(FrameCountNotice.Shows(action, detected: action.ExpectedFrameCount, origin: origin),
                             $"{action} {origin}");
            }
        }
    }

    [Fact]
    public void NothingDetectedShowsNothing()
    {
        Assert.False(FrameCountNotice.Shows(PetAction.Walk, detected: 0, origin: FrameCountNotice.Origin.Fresh));
        Assert.False(FrameCountNotice.Shows(PetAction.Walk, detected: 0,
                                            origin: FrameCountNotice.Origin.Stored(frameCountHint: null)));
    }

    [Fact]
    public void ActionSavedFromAGridShowsNothingWhateverReDetectionFinds()
    {
        foreach (var action in new[] { PetAction.Walk, PetAction.Run, PetAction.Stretch })
        {
            foreach (var detected in new[] { 5, 6, 7 })
            {
                Assert.False(FrameCountNotice.Shows(action, detected: detected,
                                                    origin: FrameCountNotice.Origin.Stored(PetAction.GridFrameCount)),
                             $"{action} {detected}");
            }
        }
    }

    // Changed in round 1: was testStoredSheetWhoseDetectionMatchesWhatWasSavedShowsNothing (expected false).
    // A stored single-action sheet keeps the notice, because the stepper lives only inside it.
    [Fact]
    public void StoredSingleSheetWhoseCountDiffersKeepsTheNotice()
    {
        Assert.True(FrameCountNotice.Shows(PetAction.Walk, detected: 7, origin: FrameCountNotice.Origin.Stored(frameCountHint: null)));
        Assert.True(FrameCountNotice.Shows(PetAction.Walk, detected: 7, origin: FrameCountNotice.Origin.Stored(frameCountHint: 8)));
        Assert.True(FrameCountNotice.Shows(PetAction.Idle, detected: 5, origin: FrameCountNotice.Origin.Stored(frameCountHint: null)));
    }

    // C#-only: Swift `Origin` is Equatable.
    [Fact]
    public void OriginHasValueEquality()
    {
        Assert.Equal(FrameCountNotice.Origin.Stored(6), FrameCountNotice.Origin.Stored(6));
        Assert.NotEqual(FrameCountNotice.Origin.Stored(null), FrameCountNotice.Origin.Fresh);
        Assert.NotEqual(FrameCountNotice.Origin.Stored(null), FrameCountNotice.Origin.Stored(6));
    }
}

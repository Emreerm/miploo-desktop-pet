namespace Miploo.Core.Tests;

public class PetActionTests
{
    [Fact]
    public void GridOrderIsFixed()
    {
        Assert.Equal(
            [PetAction.Walk, PetAction.Run, PetAction.Idle, PetAction.Sit,
             PetAction.Stretch, PetAction.Sleep, PetAction.Fall, PetAction.Petted],
            PetAction.GridOrder);
    }

    [Fact]
    public void GridOrderContainsEveryCaseExactlyOnce()
    {
        Assert.Equal(PetAction.AllCases.Count, PetAction.GridOrder.Count);
        Assert.Equal(PetAction.AllCases.ToHashSet(), PetAction.GridOrder.ToHashSet());
    }

    [Fact]
    public void GridFrameCountIsSix()
    {
        Assert.Equal(6, PetAction.GridFrameCount);
    }

    [Fact]
    public void OnlyFallAndPettedAreReactive()
    {
        foreach (var action in PetAction.AllCases)
        {
            Assert.True(
                action.IsReactive == (action == PetAction.Fall || action == PetAction.Petted),
                action.ToString());
        }
    }

    [Fact]
    public void FallTiming()
    {
        Assert.Equal("fall", PetAction.Fall.RawValue);
        Assert.Equal(6, PetAction.Fall.ExpectedFrameCount);
        Assert.Equal(10, PetAction.Fall.DefaultFps);
        Assert.True(PetAction.Fall.Loops);
    }

    [Fact]
    public void PettedTiming()
    {
        Assert.Equal("petted", PetAction.Petted.RawValue);
        Assert.Equal(6, PetAction.Petted.ExpectedFrameCount);
        Assert.Equal(8, PetAction.Petted.DefaultFps);
        Assert.True(PetAction.Petted.Loops);
    }

    [Fact]
    public void OriginalActionsKeepTheirTiming()
    {
        var expected = new Dictionary<PetAction, (int Frames, double Fps, bool Loops)>
        {
            [PetAction.Idle] = (6, 5, true),
            [PetAction.Sit] = (6, 5, true),
            [PetAction.Walk] = (8, 9, true),
            [PetAction.Run] = (8, 12, true),
            [PetAction.Stretch] = (8, 8, false),
            [PetAction.Sleep] = (6, 3, true),
        };
        foreach (var (action, (frames, fps, loops)) in expected)
        {
            Assert.True(frames == action.ExpectedFrameCount, action.ToString());
            Assert.True(fps == action.DefaultFps, action.ToString());
            Assert.True(loops == action.Loops, action.ToString());
        }
    }
}

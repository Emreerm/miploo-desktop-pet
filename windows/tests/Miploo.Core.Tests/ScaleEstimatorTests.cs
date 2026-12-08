using static Miploo.Core.Tests.TestImages;

namespace Miploo.Core.Tests;

public class ScaleEstimatorTests
{
    /// <summary>A transparent frame with an opaque column <paramref name="contentHeight"/> pixels tall.</summary>
    private static RgbaImage Frame(int contentHeight)
    {
        var img = new RgbaImage(8, contentHeight + 10, fill: (0, 0, 0, 0));
        Fill(img, (3, 4), (5, 5 + contentHeight), (200, 150, 100, 255));
        return img;
    }

    [Fact]
    public void SuggestedScaleIsOneForWalk()
    {
        RgbaImage[] walk = [Frame(contentHeight: 100), Frame(contentHeight: 100)];
        Assert.Equal(1.0, ScaleEstimator.SuggestedScale(PetAction.Walk, frames: walk, walkFrames: walk));
    }

    [Fact]
    public void SuggestedScaleMatchesWalkHeight()
    {
        RgbaImage[] walk = [Frame(contentHeight: 100), Frame(contentHeight: 100), Frame(contentHeight: 100)];
        RgbaImage[] sit = [Frame(contentHeight: 200), Frame(contentHeight: 200)];
        Assert.Equal(0.575, ScaleEstimator.SuggestedScale(PetAction.Sit, frames: sit, walkFrames: walk), 1e-9);
    }

    [Fact]
    public void SuggestedScaleIsOneWithoutWalk()
    {
        RgbaImage[] sit = [Frame(contentHeight: 200)];
        Assert.Equal(1.0, ScaleEstimator.SuggestedScale(PetAction.Sit, frames: sit, walkFrames: null));
    }

    /// <summary>A transparent frame with an opaque <paramref name="width"/> x <paramref name="height"/> block.</summary>
    private static RgbaImage Frame(int width, int height)
    {
        var img = new RgbaImage(width + 10, height + 10, fill: (0, 0, 0, 0));
        Fill(img, (5, 5 + width), (5, 5 + height), (200, 150, 100, 255));
        return img;
    }

    private static IReadOnlyList<RgbaImage> GridRowFrames(PetAction action)
    {
        var rows = GridSheetProcessor.Process(Fixture("sample-grid8"));
        var row = rows.First(r => r.Action == action);
        return row.Result.Get().Frames;
    }

    /// <summary>Fall is matched by area, not height: a fall pose drawn at twice the walk's pixel density
    /// (twice as wide and twice as tall) is drawn at half scale.</summary>
    [Fact]
    public void FallDrawnAtTwiceTheDensityGetsHalfScale()
    {
        RgbaImage[] walk = [Frame(width: 60, height: 40), Frame(width: 60, height: 40), Frame(width: 60, height: 40)];
        RgbaImage[] fall = [Frame(width: 80, height: 100), Frame(width: 80, height: 100)];
        var reference = ScaleEstimator.SuggestedScale(PetAction.Fall, frames: fall, walkFrames: walk);
        RgbaImage[] doubled = [Frame(width: 160, height: 200), Frame(width: 160, height: 200)];
        Assert.Equal(reference / 2, ScaleEstimator.SuggestedScale(PetAction.Fall, frames: doubled, walkFrames: walk), 1e-9);
        Assert.Equal(Math.Sqrt(60.0 * 40.0 / (80.0 * 100.0)), reference, 1e-9);
    }

    [Fact]
    public void FallIsOneWithoutWalk()
    {
        Assert.Equal(1.0, ScaleEstimator.SuggestedScale(PetAction.Fall, frames: [Frame(width: 80, height: 100)],
                                                        walkFrames: null));
    }

    /// <summary>The fixture's walk and fall rows were drawn at the same scale, so a fall imported on its own over
    /// that walk should keep about the same size: within 10 % of 1.0 (measured 1.03; the height rule gives 0.85).</summary>
    [Fact]
    public void FallRowFromTheGridFixtureKeepsItsSizeAgainstTheWalkRow()
    {
        var scale = ScaleEstimator.SuggestedScale(PetAction.Fall, frames: GridRowFrames(PetAction.Fall),
                                                  walkFrames: GridRowFrames(PetAction.Walk));
        Assert.Equal(1.0, scale, 0.1);
        Assert.True(scale != 1.0, "fall must be estimated, not pinned");
    }

    [Fact]
    public void EffectiveScalePinsWalkToOne()
    {
        Assert.Equal(1.0, ScaleEstimator.EffectiveScale(PetAction.Walk, requested: 1.4));
        Assert.Equal(1.0, ScaleEstimator.EffectiveScale(PetAction.Walk, requested: 0.3));
    }

    [Fact]
    public void EffectiveScaleKeepsRequestedForOtherActions()
    {
        foreach (var action in PetAction.AllCases.Where(a => a != PetAction.Walk))
        {
            Assert.True(ScaleEstimator.EffectiveScale(action, requested: 1.4) == 1.4, $"{action}");
        }
    }

    // C#-only checks.

    /// <summary>Median of an even count is the mean of the two middle values; transparent frames are ignored.</summary>
    [Fact]
    public void MedianAveragesTheTwoMiddleValuesAndIgnoresEmptyFrames()
    {
        RgbaImage[] walk = [Frame(contentHeight: 100)];
        RgbaImage[] idle = [Frame(contentHeight: 50), Frame(contentHeight: 150), new RgbaImage(4, 4, fill: (0, 0, 0, 0))];
        Assert.Equal(1.0, ScaleEstimator.SuggestedScale(PetAction.Idle, frames: idle, walkFrames: walk), 1e-12);
        Assert.Equal(1.0, ScaleEstimator.SuggestedScale(PetAction.Idle, frames: [new RgbaImage(4, 4, fill: (0, 0, 0, 0))],
                                                        walkFrames: walk));
    }
}

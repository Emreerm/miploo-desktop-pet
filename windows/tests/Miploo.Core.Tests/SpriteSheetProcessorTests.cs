using System.Diagnostics;
using static Miploo.Core.Tests.TestImages;

namespace Miploo.Core.Tests;

public class SpriteSheetProcessorTests
{
    private static RgbaImage WalkFixture() => Fixture("sample-walk");

    private static RgbaImage SyntheticSheet((byte R, byte G, byte B, byte A) background)
    {
        var img = new RgbaImage(100, 20, fill: background);
        foreach (var (xs, ys) in new[] { ((5, 30), (6, 20)), ((40, 65), (10, 20)), ((70, 95), (6, 20)), ((34, 37), (15, 20)) })
        {
            Fill(img, xs, ys, Fur);
        }
        return img;
    }

    private static void AssertThrowsSheetError(SpriteSheetError expected, Action action)
    {
        var exception = Assert.Throws<SpriteSheetException>(action);
        Assert.Equal(expected, exception.Error);
    }

    [Fact]
    public void FixtureYieldsEightCleanFrames()
    {
        var sheet = SpriteSheetProcessor.Process(WalkFixture());
        Assert.Equal(8, sheet.Frames.Count);
        Assert.False(sheet.UsedEqualSplit);
        Assert.Equal(8, sheet.DetectedCount);

        var first = sheet.Frames[0];
        Assert.True(first.Width is >= 250 and <= 262, $"frame width {first.Width}");
        foreach (var frame in sheet.Frames)
        {
            Assert.Equal(first.Width, frame.Width);
            Assert.Equal(first.Height, frame.Height);
            var magentaLeft = 0;
            for (var i = 0; i < frame.Pixels.Length; i += 4)
            {
                if (frame.Pixels[i + 3] < 128)
                {
                    continue;
                }
                int r = frame.Pixels[i], g = frame.Pixels[i + 1], b = frame.Pixels[i + 2];
                if (Math.Min(r, b) - g >= 70)
                {
                    magentaLeft++;
                }
            }
            Assert.Equal(0, magentaLeft);
        }
    }

    [Fact]
    public void HintMatchingDetectionKeepsDetectedFrames()
    {
        var sheet = SpriteSheetProcessor.Process(WalkFixture(), frameCountHint: 8);
        Assert.Equal(8, sheet.Frames.Count);
        Assert.False(sheet.UsedEqualSplit);
    }

    [Fact]
    public void HintDifferentFromDetectionUsesEqualSplit()
    {
        var sheet = SpriteSheetProcessor.Process(WalkFixture(), frameCountHint: 4);
        Assert.Equal(4, sheet.Frames.Count);
        Assert.True(sheet.UsedEqualSplit);
        Assert.Equal(8, sheet.DetectedCount);
    }

    [Fact]
    public void OpaqueNonMagentaImageThrowsNoBackground()
    {
        var white = new RgbaImage(50, 50, fill: (255, 255, 255, 255));
        AssertThrowsSheetError(SpriteSheetError.NoBackground, () => SpriteSheetProcessor.Process(white));
    }

    /// <summary>A photo, not a sheet: a small magenta patch in an opaque image must not become a 1-frame "pet".</summary>
    [Fact]
    public void PhotoWithSmallMagentaPatchThrowsNoBackground()
    {
        var photo = new RgbaImage(300, 200, fill: (90, 120, 80, 255));
        Fill(photo, (100, 106), (50, 56), Magenta);
        AssertThrowsSheetError(SpriteSheetError.NoBackground, () => SpriteSheetProcessor.Process(photo));
    }

    /// <summary>An image whose left <paramref name="percent"/> columns are magenta and the rest opaque fur.</summary>
    private static RgbaImage Image(int backgroundPercent)
    {
        var img = new RgbaImage(100, 10, fill: Fur);
        Fill(img, (0, backgroundPercent), (0, 10), Magenta);
        return img;
    }

    [Fact]
    public void BackgroundShareBelowMinimumThrowsNoBackground()
    {
        Assert.Equal(0.25, SpriteSheetProcessor.MinimumBackgroundShare);
        AssertThrowsSheetError(SpriteSheetError.NoBackground, () => SpriteSheetProcessor.Process(Image(backgroundPercent: 24)));
        var exception = Record.Exception(() => SpriteSheetProcessor.Process(Image(backgroundPercent: 25)));
        Assert.Null(exception);
    }

    [Fact]
    public void FixtureAndSyntheticSheetsClearTheBackgroundShareComfortably()
    {
        var fixtureShare = SpriteSheetProcessor.BackgroundShare(ChromaKey.RemoveBackground(WalkFixture()));
        var syntheticShare = SpriteSheetProcessor.BackgroundShare(ChromaKey.RemoveBackground(SyntheticSheet(Magenta)));
        Assert.True(fixtureShare > 2 * SpriteSheetProcessor.MinimumBackgroundShare, $"fixture {fixtureShare}");
        Assert.True(syntheticShare > 2 * SpriteSheetProcessor.MinimumBackgroundShare, $"synthetic {syntheticShare}");
    }

    [Fact]
    public void AllMagentaImageThrowsNoFrames()
    {
        var allMagenta = new RgbaImage(50, 50, fill: Magenta);
        AssertThrowsSheetError(SpriteSheetError.NoFrames, () => SpriteSheetProcessor.Process(allMagenta));
    }

    [Fact]
    public void TransparentPngInputIsAccepted()
    {
        var sheet = SpriteSheetProcessor.Process(SyntheticSheet((0, 0, 0, 0)));
        Assert.Equal(3, sheet.Frames.Count);
        Assert.Equal(3, sheet.DetectedCount);
        Assert.False(sheet.UsedEqualSplit);
    }

    [Fact]
    public void FixtureProcessesQuickly()
    {
        var source = WalkFixture();
        var stopwatch = Stopwatch.StartNew();
        _ = SpriteSheetProcessor.Process(source);
        var elapsed = stopwatch.Elapsed.TotalSeconds;
        Assert.True(elapsed < 3.0, $"process took {elapsed} s");
    }

    // C#-only checks.

    [Fact]
    public void ProcessLeavesTheInputUnchanged()
    {
        var source = SyntheticSheet(Magenta);
        var before = source.Clone();
        var sheet = SpriteSheetProcessor.Process(source, frameCountHint: 3);
        Assert.Equal(before, source);
        Assert.Equal(3, sheet.Frames.Count);

        var keyed = ChromaKey.RemoveBackground(source);
        var keyedBefore = keyed.Clone();
        _ = SpriteSheetProcessor.ProcessKeyed(keyed, frameCountHint: null);
        Assert.Equal(keyedBefore, keyed);
    }

    [Fact]
    public void ErrorsHaveValueEquality()
    {
        Assert.Equal(SpriteSheetError.RowCountMismatch(found: 7, expected: 8),
                     SpriteSheetError.RowCountMismatch(found: 7, expected: 8));
        Assert.NotEqual(SpriteSheetError.RowCountMismatch(found: 7, expected: 8),
                        SpriteSheetError.RowCountMismatch(found: 8, expected: 7));
        Assert.NotEqual(SpriteSheetError.NoBackground, SpriteSheetError.NoFrames);
        Assert.Equal(SpriteSheetErrorKind.RowCountMismatch, SpriteSheetError.RowCountMismatch(1, 2).Kind);
    }

    [Fact]
    public void BackgroundShareOfAnEmptyImageIsZero()
    {
        Assert.Equal(0, SpriteSheetProcessor.BackgroundShare(new RgbaImage(0, 0, fill: (0, 0, 0, 0))));
        AssertThrowsSheetError(SpriteSheetError.NoBackground,
                               () => SpriteSheetProcessor.Process(new RgbaImage(0, 0, fill: (0, 0, 0, 0))));
    }
}

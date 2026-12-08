using static Miploo.Core.Tests.TestImages;

namespace Miploo.Core.Tests;

public class GridSheetProcessorTests
{
    private const int RowHeight = 30;
    private const int RowGap = 5;
    private const int SheetWidth = 215;

    private static void AssertThrowsSheetError(SpriteSheetError expected, Action action)
    {
        var exception = Assert.Throws<SpriteSheetException>(action);
        Assert.Equal(expected, exception.Error);
    }

    /// <summary>Magenta sheet with <paramref name="rowCount"/> rows of six 25 px wide blobs, rows 30 px tall and
    /// 5 px apart. The row at <paramref name="badRow"/> instead holds 19 px wide blobs (narrower than the frame
    /// minimum) one pixel apart. That row fails on background share (<c>NoBackground</c>): with a hint,
    /// too-narrow blobs alone would just be equal-split, exactly as single-action import does.</summary>
    private static RgbaImage SyntheticGrid(int rowCount, int? badRow = null)
    {
        var height = RowGap + rowCount * (RowHeight + RowGap);
        var img = new RgbaImage(SheetWidth, height, fill: Magenta);
        for (var row = 0; row < rowCount; row++)
        {
            var y0 = RowGap + row * (RowHeight + RowGap);
            var ys = (y0, y0 + RowHeight);
            if (row == badRow)
            {
                for (var x0 = 0; x0 < SheetWidth; x0 += 20)
                {
                    Fill(img, (x0, Math.Min(x0 + 19, SheetWidth)), ys, Fur);
                }
            }
            else
            {
                for (var frame = 0; frame < 6; frame++)
                {
                    var x0 = 5 + frame * 35;
                    Fill(img, (x0, x0 + 25), ys, Fur);
                }
            }
        }
        return img;
    }

    // detectRows

    [Fact]
    public void DetectRowsFindsBandsSeparatedByFivePixels()
    {
        var img = new RgbaImage(40, 80, fill: (0, 0, 0, 0));
        Fill(img, (3, 10), (2, 22), Fur);
        Fill(img, (20, 30), (27, 50), Fur);
        Fill(img, (0, 40), (55, 78), Fur);
        var rects = FrameSlicer.DetectRows(img);
        Assert.Equal(
            [
                new PixelRect(X: 0, Y: 2, Width: 40, Height: 20),
                new PixelRect(X: 0, Y: 27, Width: 40, Height: 23),
                new PixelRect(X: 0, Y: 55, Width: 40, Height: 23),
            ],
            rects);
    }

    [Fact]
    public void DetectRowsDropsSpecks()
    {
        var img = new RgbaImage(40, 60, fill: (0, 0, 0, 0));
        Fill(img, (5, 35), (2, 8), Fur);
        Fill(img, (5, 35), (20, 50), Fur);
        Assert.Equal([new PixelRect(X: 0, Y: 20, Width: 40, Height: 30)], FrameSlicer.DetectRows(img));
    }

    // Real sheet

    [Fact]
    public void RealGridFixtureYieldsEightRowsOfSixFrames()
    {
        var rows = GridSheetProcessor.Process(Fixture("sample-grid8"));
        Assert.Equal(PetAction.GridOrder, rows.Select(r => r.Action));
        foreach (var row in rows)
        {
            var sheet = row.Result.Get();
            Assert.True(sheet.Frames.Count == 6, $"{row.Action}");
            Assert.True(sheet.DetectedCount == 6, $"{row.Action}");
            Assert.False(sheet.UsedEqualSplit, $"{row.Action}");
        }
    }

    [Fact]
    public void RowSourcesDoNotLeakNeighbors()
    {
        var source = Fixture("sample-grid8");
        var bands = FrameSlicer.DetectRows(ChromaKey.RemoveBackground(source));
        var rows = GridSheetProcessor.Process(source);
        Assert.Equal(bands.Count, rows.Count);
        foreach (var (band, row) in bands.Zip(rows))
        {
            Assert.Equal(source.Width, row.Source.Width);
            Assert.True(row.Source.Height <= band.Height + 4, $"{row.Action}");
            var alone = SpriteSheetProcessor.Process(row.Source, frameCountHint: PetAction.GridFrameCount);
            Assert.Equal(alone.Frames, row.Result.Get().Frames);
        }
    }

    // Row count

    [Fact]
    public void WrongRowCountThrows()
    {
        var sheet = SyntheticGrid(rowCount: 7);
        AssertThrowsSheetError(SpriteSheetError.RowCountMismatch(found: 7, expected: 8),
                               () => GridSheetProcessor.Process(sheet));
        var explicitRows = PetAction.GridOrder.Take(7).ToArray();
        var rows = GridSheetProcessor.Process(sheet, rows: explicitRows);
        Assert.Equal(explicitRows, rows.Select(r => r.Action));
        foreach (var row in rows)
        {
            Assert.True(row.Result.Get().Frames.Count == 6, $"{row.Action}");
        }
    }

    [Fact]
    public void OneBadRowDoesNotFailOthers()
    {
        var rows = GridSheetProcessor.Process(SyntheticGrid(rowCount: 8, badRow: 3));
        Assert.Equal(8, rows.Count);
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (index == 3)
            {
                AssertThrowsSheetError(SpriteSheetError.NoBackground, () => row.Result.Get());
            }
            else
            {
                Assert.True(row.Result.Get().Frames.Count == 6, $"{row.Action}");
            }
        }
    }

    // Crop bounds

    /// <summary>Six 22 px wide fur blobs across the full height of each band in <paramref name="bands"/>, on magenta.</summary>
    private static RgbaImage BandedSheet(int height, (int Start, int End)[] bands)
    {
        var img = new RgbaImage(SheetWidth, height, fill: Magenta);
        foreach (var ys in bands)
        {
            for (var frame = 0; frame < 6; frame++)
            {
                var x0 = 5 + frame * 35;
                Fill(img, (x0, x0 + 22), ys, Fur);
            }
        }
        return img;
    }

    private static void AssertRows(IReadOnlyList<GridRow> rows, RgbaImage source, (int Start, int End)[] cropYs)
    {
        Assert.Equal(cropYs.Length, rows.Count);
        foreach (var (row, ys) in rows.Zip(cropYs))
        {
            var rect = new PixelRect(X: 0, Y: ys.Start, Width: source.Width, Height: ys.End - ys.Start);
            Assert.True(row.Source == source.Cropped(rect), $"{row.Action} crop");
            var alone = SpriteSheetProcessor.Process(row.Source, frameCountHint: PetAction.GridFrameCount);
            Assert.True(alone.Frames.SequenceEqual(row.Result.Get().Frames), $"{row.Action} frames");
            Assert.True(alone.Frames.Count == 6, $"{row.Action}");
        }
    }

    [Fact]
    public void CropBoundsAtImageEdgesAndNarrowGaps()
    {
        // Band 0 starts at y = 0, a 1 px gap, band 1, a 2 px gap, band 2 ends at the image height.
        var source = BandedSheet(height: 78, bands: [(0, 25), (26, 51), (53, 78)]);
        var rows = GridSheetProcessor.Process(source, rows: [PetAction.Walk, PetAction.Run, PetAction.Idle]);
        AssertRows(rows, source, cropYs: [(0, 26), (25, 53), (51, 78)]);
    }

    [Fact]
    public void CropMarginStopsBeforeDroppedSpeck()
    {
        // A 3 px tall speck (dropped by detectRows) sits 1 px above band 1 and 4 px below band 0's crop.
        var source = BandedSheet(height: 100, bands: [(5, 35), (45, 75)]);
        Fill(source, (10, 20), (41, 44), Fur);
        var rows = GridSheetProcessor.Process(source, rows: [PetAction.Walk, PetAction.Run]);
        AssertRows(rows, source, cropYs: [(3, 37), (44, 77)]);
        var frame = rows[1].Result.Get().Frames[0];
        Assert.True(frame.Height == 30 + 2 * 4, "speck leaked into the frames");
    }

    [Fact]
    public void TouchingRowsAreCountedAsOne()
    {
        var sheet = SyntheticGrid(rowCount: 8);
        var gapStart = RowGap + 4 * (RowHeight + RowGap) - RowGap;
        Fill(sheet, (5, 30), (gapStart, gapStart + RowGap), Fur);
        AssertThrowsSheetError(SpriteSheetError.RowCountMismatch(found: 7, expected: 8),
                               () => GridSheetProcessor.Process(sheet));
    }

    [Fact]
    public void RowCountOfSingleRowSheetIsOne()
    {
        Assert.Equal(1, GridSheetProcessor.RowCount(Fixture("sample-walk")));
    }

    [Fact]
    public void PhotoIsRejected()
    {
        var photo = new RgbaImage(300, 200, fill: (90, 120, 80, 255));
        Fill(photo, (0, 300), (100, 104), Magenta);
        AssertThrowsSheetError(SpriteSheetError.NoBackground, () => GridSheetProcessor.Process(photo));
    }

    // C#-only checks.

    [Fact]
    public void ProcessLeavesTheInputUnchanged()
    {
        var source = SyntheticGrid(rowCount: 8, badRow: 3);
        var before = source.Clone();
        var order = PetAction.GridOrder.ToArray();
        var rows = GridSheetProcessor.Process(source, rows: order);
        Assert.Equal(before, source);
        Assert.Equal(PetAction.GridOrder, order);
        Assert.All(rows, row => Assert.NotSame(source.Pixels, row.Source.Pixels));
    }

    [Fact]
    public void RowsMustBeNonEmptyAndDistinct()
    {
        var sheet = SyntheticGrid(rowCount: 2);
        Assert.Throws<ArgumentException>(() => GridSheetProcessor.Process(sheet, rows: []));
        Assert.Throws<ArgumentException>(() => GridSheetProcessor.Process(sheet, rows: [PetAction.Walk, PetAction.Walk]));
    }

    [Fact]
    public void RowMarginIsTwo()
    {
        Assert.Equal(2, GridSheetProcessor.RowMargin);
    }

    [Fact]
    public void SheetResultHoldsExactlyOneSide()
    {
        var success = SheetResult.Success(new ProcessedSheet([], detectedCount: 0, usedEqualSplit: false));
        Assert.True(success.IsSuccess);
        Assert.NotNull(success.Sheet);
        Assert.Null(success.Error);

        var failure = SheetResult.Failure(SpriteSheetError.NoFrames);
        Assert.False(failure.IsSuccess);
        Assert.Null(failure.Sheet);
        Assert.Equal(SpriteSheetError.NoFrames, failure.Error);
        Assert.Equal(SpriteSheetError.NoFrames, Assert.Throws<SpriteSheetException>(() => failure.Get()).Error);
    }
}

using static Miploo.Core.Tests.TestImages;

namespace Miploo.Core.Tests;

public sealed class GridImporterTests : IDisposable
{
    private static readonly Dictionary<PetAction, IReadOnlyCollection<int>> NoExclusions = [];

    private readonly TempDirectory _root = new("GridImporterTests");
    private readonly PetStore _store;

    public GridImporterTests()
    {
        _store = PetStore.WithCallerLocking(_root.Path);
    }

    public void Dispose() => _root.Dispose();

    private string RootPath => _root.Path;

    /// <summary>A 4x4 image whose top-left pixel encodes <paramref name="marker"/>, so frames can be told apart
    /// after a round trip.</summary>
    private static RgbaImage Image(byte marker)
    {
        var img = new RgbaImage(4, 4, fill: (0, 0, 0, 0));
        img.SetPixel(0, 0, (marker, 10, 20, 255));
        return img;
    }

    private static GridRow Row(PetAction action, int frames, byte marker)
    {
        var list = Enumerable.Range(0, frames).Select(i => Image(unchecked((byte)(marker + i)))).ToList();
        var sheet = new ProcessedSheet(list, detectedCount: frames, usedEqualSplit: false);
        return new GridRow(action, Image(unchecked((byte)(marker + 200))), SheetResult.Success(sheet));
    }

    private static GridRow FailedRow(PetAction action, SpriteSheetError error) =>
        new(action, Image(1), SheetResult.Failure(error));

    private static Dictionary<PetAction, IReadOnlyCollection<int>> Excluding(PetAction action, params int[] frames) =>
        new() { [action] = frames };

    // skipReason

    [Fact]
    public void SkipReasonIsNilWhenTwoFramesStay()
    {
        Assert.Null(GridImporter.SkipReason(Row(PetAction.Walk, frames: 6, marker: 10), excluded: [0, 1, 2, 3]));
    }

    [Fact]
    public void SkipReasonForTooFewKeptFrames()
    {
        Assert.Equal(GridSkipReason.TooFewFrames,
                     GridImporter.SkipReason(Row(PetAction.Walk, frames: 6, marker: 10), excluded: [0, 1, 2, 3, 4]));
    }

    [Fact]
    public void SkipReasonForFailedRow()
    {
        Assert.Equal(GridSkipReason.UnreadableRow(SpriteSheetError.NoBackground),
                     GridImporter.SkipReason(FailedRow(PetAction.Fall, SpriteSheetError.NoBackground), excluded: []));
        Assert.Equal(GridSkipReason.UnreadableRow(SpriteSheetError.NoFrames),
                     GridImporter.SkipReason(FailedRow(PetAction.Fall, SpriteSheetError.NoFrames), excluded: []));
    }

    // save

    [Fact]
    public void PreparedRowsSaveTheSameAndSkipRowsThatCannotBeSaved()
    {
        var walk = Row(PetAction.Walk, frames: 6, marker: 10);
        var run = Row(PetAction.Run, frames: 6, marker: 50);
        var fall = FailedRow(PetAction.Fall, SpriteSheetError.NoFrames);
        var excluded = Excluding(PetAction.Run, 1, 4);
        var prepared = GridImporter.Prepare([walk, run, fall], excluded, _store);
        Assert.Equal([PetAction.Walk, PetAction.Run], prepared.Encoded.Keys.Order());

        var outcome = GridImporter.Save([walk, run, fall], excluded, _store, prepared);
        Assert.Equal([PetAction.Walk, PetAction.Run], outcome.Saved);
        Assert.Equal(run.Result.Get().Frames, _store.LoadAllFrames(PetAction.Run));
        Assert.Equal([1, 4], _store.LoadManifest().Actions["run"].ExcludedFrames);
    }

    [Fact]
    public void SaveStoresEachRowLikeTheCLI()
    {
        var walk = Row(PetAction.Walk, frames: 6, marker: 10);
        var run = Row(PetAction.Run, frames: 6, marker: 50);
        var outcome = GridImporter.Save([walk, run], Excluding(PetAction.Run, 1, 4), _store);

        Assert.Equal([PetAction.Walk, PetAction.Run], outcome.Saved);
        Assert.Empty(outcome.Skipped);
        Assert.Empty(outcome.Kept);
        var manifest = _store.LoadManifest();
        foreach (var (gridRow, excluded) in new[] { (walk, Array.Empty<int>()), (run, new[] { 1, 4 }) })
        {
            var action = gridRow.Action;
            Assert.True(manifest.Actions.TryGetValue(action.RawValue, out var entry), $"{action}");
            Assert.Equal(1.0, entry.Scale);
            Assert.Equal(PetAction.GridFrameCount, entry.FrameCountHint);
            Assert.Equal(excluded, entry.ExcludedFrames);
            Assert.Equal(action.DefaultFps, entry.Fps);
            Assert.Equal(gridRow.Result.Get().Frames, _store.LoadAllFrames(action));
            Assert.Equal(gridRow.Source, _store.LoadSource(action));
        }
    }

    [Fact]
    public void SaveSkipsFailedAndTooFewRowsAndKeepsTheOthers()
    {
        GridRow[] rows =
        [
            Row(PetAction.Walk, frames: 6, marker: 10),
            Row(PetAction.Run, frames: 6, marker: 50),
            FailedRow(PetAction.Fall, SpriteSheetError.NoFrames),
            Row(PetAction.Petted, frames: 6, marker: 90),
        ];
        var outcome = GridImporter.Save(rows, Excluding(PetAction.Run, 0, 1, 2, 3, 4), _store);

        Assert.Equal([PetAction.Walk, PetAction.Petted], outcome.Saved);
        Assert.Equal(
            [
                new GridSkip(PetAction.Run, GridSkipReason.TooFewFrames),
                new GridSkip(PetAction.Fall, GridSkipReason.UnreadableRow(SpriteSheetError.NoFrames)),
            ],
            outcome.Skipped);
        Assert.Equal(["petted", "walk"], _store.LoadManifest().Actions.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void SaveDoesNotTouchAnActionItSkips()
    {
        var stored = Row(PetAction.Run, frames: 4, marker: 120);
        _store.SaveAction(PetAction.Run, stored.Source, stored.Result.Get().Frames, excluded: [], scale: 1.3,
                          frameCountHint: null);

        var outcome = GridImporter.Save([Row(PetAction.Run, frames: 6, marker: 50)],
                                        Excluding(PetAction.Run, 0, 1, 2, 3, 4, 5), _store);

        Assert.Empty(outcome.Saved);
        Assert.Equal([PetAction.Run], outcome.Kept);
        var entry = _store.LoadManifest().Actions["run"];
        Assert.Equal(4, entry.FrameCount);
        Assert.Equal(1.3, entry.Scale);
    }

    [Fact]
    public void WriteFailureIsReportedPerAction()
    {
        // A plain file where the store's folder should be: every write fails (on Windows and macOS alike).
        File.WriteAllBytes(RootPath, []);
        var outcome = GridImporter.Save([Row(PetAction.Walk, frames: 6, marker: 10)], NoExclusions, _store);

        Assert.Empty(outcome.Saved);
        Assert.Equal([new GridSkip(PetAction.Walk, GridSkipReason.SaveFailed)], outcome.Skipped);
    }

    [Fact]
    public void WriteFailureIsPassedToTheCaller()
    {
        File.WriteAllBytes(RootPath, []);
        var failed = new List<PetAction>();
        _ = GridImporter.Save([Row(PetAction.Walk, frames: 6, marker: 10), Row(PetAction.Run, frames: 6, marker: 50)],
                              NoExclusions, _store, onSaveError: (action, _) => failed.Add(action));
        Assert.Equal([PetAction.Walk, PetAction.Run], failed);
    }

    [Fact]
    public void ExclusionsForOtherActionsAreIgnored()
    {
        var outcome = GridImporter.Save([Row(PetAction.Walk, frames: 6, marker: 10)],
                                        Excluding(PetAction.Run, 0, 1, 2, 3, 4, 5), _store);
        Assert.Equal([PetAction.Walk], outcome.Saved);
        Assert.Equal([], _store.LoadManifest().Actions["walk"].ExcludedFrames);
    }

    [Fact]
    public void SaveRowThrowsForAFailedRowAndWritesNothing()
    {
        var error = Assert.Throws<SpriteSheetException>(() =>
            GridImporter.SaveRow(FailedRow(PetAction.Fall, SpriteSheetError.NoFrames), excluded: [], _store));
        Assert.Equal(SpriteSheetError.NoFrames, error.Error);
        Assert.False(_store.LoadManifest().Actions.ContainsKey("fall"));
    }

    [Fact]
    public void SaveRowThrowsWhenTooFewFramesStay()
    {
        var error = Assert.Throws<PetStoreException>(() =>
            GridImporter.SaveRow(Row(PetAction.Walk, frames: 6, marker: 10), excluded: [0, 1, 2, 3, 4], _store));
        Assert.Equal(PetStoreError.TooFewFrames, error.Error);
    }

    // Actions left over from before

    /// <summary>A frame with an opaque <paramref name="width"/> x <paramref name="height"/> block, so the scale
    /// estimate has content to measure.</summary>
    private static RgbaImage Block(int width, int height, byte marker)
    {
        var img = new RgbaImage(width + 4, height + 4, fill: (0, 0, 0, 0));
        Fill(img, (2, 2 + width), (2, 2 + height), (marker, 10, 20, 255));
        return img;
    }

    private static List<RgbaImage> BlockFrames(int width, int height, int count = 6) =>
        Enumerable.Range(0, count).Select(i => Block(width, height, (byte)(10 + i))).ToList();

    private static GridRow BlockRow(PetAction action, int width, int height)
    {
        var frames = BlockFrames(width, height);
        var sheet = new ProcessedSheet(frames, detectedCount: frames.Count, usedEqualSplit: false);
        return new GridRow(action, Image(200), SheetResult.Success(sheet));
    }

    private void StoreAction(PetAction action, int width, int height, double scale) =>
        _store.SaveAction(action, Image(201), BlockFrames(width, height), excluded: [], scale: scale,
                          frameCountHint: null);

    [Fact]
    public void LeftoverActionsAreKeptAndReportedInActionOrder()
    {
        StoreAction(PetAction.Walk, width: 30, height: 20, scale: 1.0);
        StoreAction(PetAction.Sleep, width: 30, height: 10, scale: 1.3);
        StoreAction(PetAction.Run, width: 30, height: 20, scale: 0.9);
        StoreAction(PetAction.Fall, width: 20, height: 20, scale: 1.0);

        var outcome = GridImporter.Save(
            [BlockRow(PetAction.Walk, width: 30, height: 20), BlockRow(PetAction.Run, width: 30, height: 20)],
            NoExclusions, _store);

        Assert.Equal([PetAction.Walk, PetAction.Run], outcome.Saved);
        Assert.Equal([PetAction.Sleep, PetAction.Fall], outcome.Kept);
        var manifest = _store.LoadManifest();
        Assert.Equal(["fall", "run", "sleep", "walk"], manifest.Actions.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(BlockFrames(width: 30, height: 10), _store.LoadAllFrames(PetAction.Sleep));
    }

    [Fact]
    public void SavingWalkRescalesKeptActionsAgainstTheNewWalk()
    {
        StoreAction(PetAction.Walk, width: 30, height: 20, scale: 1.0);
        StoreAction(PetAction.Sleep, width: 30, height: 10, scale: 1.1);
        StoreAction(PetAction.Fall, width: 20, height: 20, scale: 1.0);
        var newWalk = BlockRow(PetAction.Walk, width: 60, height: 40);

        var outcome = GridImporter.Save([newWalk, BlockRow(PetAction.Run, width: 30, height: 20)], NoExclusions,
                                        _store);

        Assert.Equal([PetAction.Sleep, PetAction.Fall], outcome.Kept);
        var manifest = _store.LoadManifest();
        var walkFrames = newWalk.Result.Get().Frames;
        Assert.Equal(ScaleEstimator.SuggestedScale(PetAction.Sleep, BlockFrames(width: 30, height: 10), walkFrames),
                     manifest.Actions["sleep"].Scale, 1e-9);
        Assert.Equal(40.0 / 10.0 * 0.55, manifest.Actions["sleep"].Scale, 1e-9);
        Assert.Equal(Math.Sqrt(60.0 * 40.0 / (20.0 * 20.0)), manifest.Actions["fall"].Scale, 1e-9);
        // Rows saved with this walk keep the size they were drawn at.
        Assert.Equal(1.0, manifest.Actions["run"].Scale);
        Assert.Equal(1.0, manifest.Actions["walk"].Scale);
    }

    [Fact]
    public void PreparedSaveRescalesKeptActionsTheSameWithoutDecodingUnderTheLock()
    {
        StoreAction(PetAction.Walk, width: 30, height: 20, scale: 1.0);
        StoreAction(PetAction.Sleep, width: 30, height: 10, scale: 1.1);
        var newWalk = BlockRow(PetAction.Walk, width: 60, height: 40);
        var prepared = GridImporter.Prepare([newWalk], NoExclusions, _store);
        // The stored frames are gone by the time the save runs: the scale must come from `Prepare`.
        File.Delete(Path.Combine(RootPath, "sleep", "frame-00.png"));

        var outcome = GridImporter.Save([newWalk], NoExclusions, _store, prepared);

        Assert.Equal([PetAction.Sleep], outcome.Kept);
        Assert.Equal(40.0 / 10.0 * 0.55, _store.LoadManifest().Actions["sleep"].Scale, 1e-9);
    }

    [Fact]
    public void RescaleUsesTheNewWalksVisibleFrames()
    {
        StoreAction(PetAction.Sleep, width: 30, height: 10, scale: 1.0);
        var frames = BlockFrames(width: 60, height: 40);
        frames[0] = Block(width: 60, height: 80, marker: 99);
        frames[1] = Block(width: 60, height: 80, marker: 98);
        frames[2] = Block(width: 60, height: 80, marker: 97);
        frames[3] = Block(width: 60, height: 80, marker: 96);
        var sheet = new ProcessedSheet(frames, detectedCount: 6, usedEqualSplit: false);
        var walk = new GridRow(PetAction.Walk, Image(200), SheetResult.Success(sheet));

        _ = GridImporter.Save([walk], Excluding(PetAction.Walk, 0, 1, 2, 3), _store);

        Assert.Equal(40.0 / 10.0 * 0.55, _store.LoadManifest().Actions["sleep"].Scale, 1e-9);
    }

    [Fact]
    public void RowsSavedWithoutWalkAreScaledAgainstTheStoredWalk()
    {
        StoreAction(PetAction.Walk, width: 30, height: 20, scale: 1.0);
        var failedWalk = FailedRow(PetAction.Walk, SpriteSheetError.NoFrames);

        var outcome = GridImporter.Save(
            [failedWalk, BlockRow(PetAction.Run, width: 60, height: 40), BlockRow(PetAction.Fall, width: 60, height: 40)],
            NoExclusions, _store);

        Assert.Equal([PetAction.Run, PetAction.Fall], outcome.Saved);
        Assert.Equal([PetAction.Walk], outcome.Kept);
        var manifest = _store.LoadManifest();
        Assert.Equal(20.0 / 40.0 * 0.95, manifest.Actions["run"].Scale, 1e-9);
        Assert.Equal(0.5, manifest.Actions["fall"].Scale, 1e-9);
        Assert.Equal(BlockFrames(width: 30, height: 20), _store.LoadAllFrames(PetAction.Walk));
    }

    [Fact]
    public void RowsSavedWithoutAnyWalkStayAtOne()
    {
        var outcome = GridImporter.Save([BlockRow(PetAction.Run, width: 60, height: 40)], NoExclusions, _store);
        Assert.Equal([PetAction.Run], outcome.Saved);
        Assert.Empty(outcome.Kept);
        Assert.Equal(1.0, _store.LoadManifest().Actions["run"].Scale);
    }

    /// <summary>The walk row is saved first even when <c>--rows</c> puts it later, so earlier rows do not get a
    /// scale measured against the walk that is about to be replaced.</summary>
    [Fact]
    public void WalkLaterInTheRowsStillSetsTheSize()
    {
        StoreAction(PetAction.Walk, width: 30, height: 20, scale: 1.0);
        var outcome = GridImporter.Save(
            [BlockRow(PetAction.Run, width: 60, height: 40), BlockRow(PetAction.Walk, width: 60, height: 40)],
            NoExclusions, _store);
        Assert.Equal([PetAction.Run, PetAction.Walk], outcome.Saved);
        Assert.Empty(outcome.Kept);
        Assert.Equal(1.0, _store.LoadManifest().Actions["run"].Scale);
    }

    // Routing a dropped sheet

    /// <summary>Magenta sheet with <paramref name="rowCount"/> rows of six 25 px fur blobs, rows 30 px tall and
    /// 5 px apart.</summary>
    private static RgbaImage SyntheticGrid(int rowCount)
    {
        var img = new RgbaImage(215, 5 + rowCount * 35, fill: Magenta);
        for (var row = 0; row < rowCount; row++)
        {
            for (var frame = 0; frame < 6; frame++)
            {
                Fill(img, (5 + frame * 35, 30 + frame * 35), (5 + row * 35, 35 + row * 35), Fur);
            }
        }
        return img;
    }

    [Fact]
    public void SingleRowSheetTakesTheSingleActionFlow()
    {
        var single = Assert.IsType<ImportedSheet.Single>(ImportedSheet.Process(Fixture("sample-walk")));
        Assert.Equal(8, single.Sheet.Frames.Count);
    }

    [Fact]
    public void EightRowSheetTakesTheGridFlow()
    {
        var grid = Assert.IsType<ImportedSheet.Grid>(ImportedSheet.Process(Fixture("sample-grid8")));
        Assert.Equal(PetAction.GridOrder, grid.Rows.Select(row => row.Action));
    }

    [Fact]
    public void OtherRowCountsAreAMismatch()
    {
        foreach (var count in new[] { 2, 7 })
        {
            var error = Assert.Throws<SpriteSheetException>(() => ImportedSheet.Process(SyntheticGrid(rowCount: count)));
            Assert.Equal(SpriteSheetError.RowCountMismatch(found: count, expected: 8), error.Error);
        }
    }

    [Fact]
    public void PhotoIsRejectedAsNoBackground()
    {
        var photo = new RgbaImage(120, 80, fill: (90, 120, 80, 255));
        var error = Assert.Throws<SpriteSheetException>(() => ImportedSheet.Process(photo));
        Assert.Equal(SpriteSheetError.NoBackground, error.Error);
    }

    // Port-only: inputs are never changed (RgbaImage is a class here, a value in Swift).

    [Fact]
    public void SavingDoesNotChangeTheCallersRowsOrImages()
    {
        var walk = BlockRow(PetAction.Walk, width: 30, height: 20);
        var sourceBefore = walk.Source.Clone();
        var framesBefore = walk.Result.Get().Frames.Select(frame => frame.Clone()).ToList();

        _ = GridImporter.Save([walk], Excluding(PetAction.Walk, 1), _store,
                              GridImporter.Prepare([walk], Excluding(PetAction.Walk, 1), _store));

        Assert.Equal(sourceBefore, walk.Source);
        Assert.Equal(framesBefore, walk.Result.Get().Frames);
    }
}

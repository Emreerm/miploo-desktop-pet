using System.Text.RegularExpressions;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Tests;

public sealed class PetLoaderTests : IDisposable
{
    private readonly TestLibrary _pets = new("miploo-loader");

    public void Dispose() => _pets.Dispose();

    private LoadedPet? Load(string id) => PetLoader.Load(_pets.Library.Store(id));

    private string AddSampleGridPet() =>
        _pets.AddPet(store => GridImporter.Save(TestFrames.SampleGrid,
            new Dictionary<PetAction, IReadOnlyCollection<int>>(), store));

    // The fixture pet

    [Fact]
    public void FrameCountsTimingsAndScalesFollowTheManifest()
    {
        var id = AddSampleGridPet();
        _pets.Library.Writing(id, store =>
        {
            store.SetExcludedFrames([1, 3], PetAction.Run);
            store.SetScale(0.5, PetAction.Sit);
        });
        var manifest = _pets.Library.Store(id).LoadManifest();

        var pet = Assert.IsType<LoadedPet>(Load(id));

        Assert.Equal(id, pet.Id);
        Assert.Equal(manifest.Actions.Keys.Order(), pet.Actions.Keys.Select(action => action.RawValue).Order());
        foreach (var (action, loaded) in pet.Actions)
        {
            var entry = manifest.Actions[action.RawValue];
            var shown = entry.FrameCount - entry.ExcludedFrames.Distinct().Count();
            Assert.Equal(new ActionTiming(shown, entry.PlaybackFps(action)), loaded.Timing);
            Assert.Equal(shown, loaded.Frames.Count);
            Assert.Equal(shown, loaded.Flipped.Count);
            Assert.Equal(shown, loaded.OpaqueBounds.Count);
            Assert.Equal(shown, loaded.FlippedOpaqueBounds.Count);
            Assert.Equal(ScaleEstimator.EffectiveScale(action, entry.PlaybackScale), loaded.Scale);
            Assert.Equal(action.Loops, loaded.Loops);
        }
        Assert.Equal(manifest.Actions["run"].FrameCount - 2, pet.Actions[PetAction.Run].Frames.Count);
        Assert.Equal(0.5, pet.Actions[PetAction.Sit].Scale);
    }

    [Fact]
    public void FramesAreTheStoredFramesAndTheirMirrorImages()
    {
        var id = AddSampleGridPet();
        var stored = _pets.Library.Store(id).LoadFrames(PetAction.Walk);

        var walk = Assert.IsType<LoadedPet>(Load(id)).Actions[PetAction.Walk];

        Assert.Equal(stored, walk.Frames);
        Assert.Equal(stored.Select(frame => frame.FlippedHorizontally()), walk.Flipped);
        Assert.Equal(stored.Select(frame => frame.OpaqueBounds()), walk.OpaqueBounds);
        Assert.Equal(stored.Select(frame => frame.FlippedHorizontally().OpaqueBounds()), walk.FlippedOpaqueBounds);
        Assert.Equal(stored[0].Width, walk.PixelWidth);
        Assert.Equal(stored[0].Height, walk.PixelHeight);
    }

    [Fact]
    public void WalkContentHeightOfTheFixtureIsTheUpperMedianOfTheWalkHeights()
    {
        var id = AddSampleGridPet();
        var heights = _pets.Library.Store(id).LoadFrames(PetAction.Walk)
            .Select(frame => frame.OpaqueBounds()!.Value.Height).Order().ToList();

        var pet = Assert.IsType<LoadedPet>(Load(id));

        Assert.Equal(heights[heights.Count / 2], pet.WalkContentHeight);
    }

    /// <summary>Windows cannot rename a folder while a file inside it is open, even with delete sharing (seen on CI).
    /// A loaded pet must hold no handle, so saving the action again (a staging swap) and removing the pet (a move to
    /// the recycle bin) both work while the loaded pet is still in use.</summary>
    [Fact]
    public void ALoadedPetHoldsNoFileOpen()
    {
        var id = AddSampleGridPet();
        var pet = Assert.IsType<LoadedPet>(Load(id));
        var walkRow = TestFrames.SampleGrid.Single(row => row.Action == PetAction.Walk);

        _pets.Library.Writing(id, store => GridImporter.SaveRow(walkRow, [], store));
        _pets.Library.Remove(id);

        Assert.False(Directory.Exists(_pets.FolderOf(id)));
        Assert.NotEmpty(pet.Actions[PetAction.Walk].Frames[0].Pixels);
    }

    // Synthetic pets with known opaque areas

    [Fact]
    public void WalkContentHeightIsTheUpperMedianNotTheAverage()
    {
        // Opaque heights 10, 4, 7, 12 and an empty frame: sorted 4, 7, 10, 12, index 4 / 2 = 2 gives 10 (the
        // average of the middle two would be 8.5). The empty frame has no height and is left out.
        var frames = new[] { 10, 4, 7, 12 }
            .Select(height => TestFrames.Canvas(16, 20, new PixelRect(2, 20 - height, 5, height)))
            .Append(TestFrames.Canvas(16, 20, block: null))
            .ToList();
        var id = _pets.AddPet(store => TestFrames.Save(store, PetAction.Walk, frames));

        var pet = Assert.IsType<LoadedPet>(Load(id));

        Assert.Equal(10, pet.WalkContentHeight);
    }

    [Fact]
    public void BottomInsetIsTheSmallestGapUnderTheOpaquePixelsAcrossAllFrames()
    {
        // Gaps under the blocks: 5, 2, 7 rows; an empty frame does not count.
        var frames = new List<RgbaImage>
        {
            TestFrames.Canvas(10, 30, new PixelRect(1, 15, 4, 10)),
            TestFrames.Canvas(10, 30, new PixelRect(1, 20, 4, 8)),
            TestFrames.Canvas(10, 30, new PixelRect(1, 3, 4, 20)),
            TestFrames.Canvas(10, 30, block: null),
        };
        var id = _pets.AddPet(store => TestFrames.Save(store, PetAction.Walk, frames));

        var walk = Assert.IsType<LoadedPet>(Load(id)).Actions[PetAction.Walk];

        Assert.Equal(2, walk.BottomInset);
        Assert.Equal([new PixelRect(1, 15, 4, 10), new PixelRect(1, 20, 4, 8), new PixelRect(1, 3, 4, 20), null],
            walk.OpaqueBounds);
        Assert.Equal(new PixelRect(1, 3, 4, 25), walk.UnionOpaque);
        Assert.Equal(new PixelRect(5, 15, 4, 10), walk.FlippedOpaqueBounds[0]);
    }

    [Fact]
    public void PixelsBelowHalfAlphaAreNotOpaque()
    {
        var frames = new List<RgbaImage>
        {
            TestFrames.Canvas(10, 30, new PixelRect(0, 0, 10, 30), alpha: 127),
            TestFrames.Canvas(10, 30, new PixelRect(2, 4, 3, 6), alpha: 128),
        };
        var id = _pets.AddPet(store => TestFrames.Save(store, PetAction.Walk, frames));

        var walk = Assert.IsType<LoadedPet>(Load(id)).Actions[PetAction.Walk];

        Assert.Equal([null, new PixelRect(2, 4, 3, 6)], walk.OpaqueBounds);
        Assert.Equal(20, walk.BottomInset);
    }

    [Fact]
    public void AnActionWithNoOpaquePixelsHasNoInset()
    {
        var walk = new[] { TestFrames.Canvas(8, 8, new PixelRect(0, 0, 8, 8)), TestFrames.Canvas(8, 8, new PixelRect(0, 0, 8, 8)) };
        var empty = new[] { TestFrames.Canvas(8, 12, block: null), TestFrames.Canvas(8, 12, block: null) };
        var id = _pets.AddPet(store =>
        {
            TestFrames.Save(store, PetAction.Walk, walk);
            TestFrames.Save(store, PetAction.Idle, empty);
        });

        var idle = Assert.IsType<LoadedPet>(Load(id)).Actions[PetAction.Idle];

        Assert.Equal(0, idle.BottomInset);
        Assert.Null(idle.UnionOpaque);
    }

    [Fact]
    public void FpsAndScaleFromAHandEditedManifestAreSanitisedAsOnTheMac()
    {
        var frames = new[] { TestFrames.Canvas(8, 8, new PixelRect(0, 0, 8, 8)), TestFrames.Canvas(8, 8, new PixelRect(0, 0, 8, 8)) };
        var id = _pets.AddPet(store =>
        {
            TestFrames.Save(store, PetAction.Walk, frames);
            TestFrames.Save(store, PetAction.Run, frames, scale: 0.75);
            TestFrames.Save(store, PetAction.Sit, frames, scale: 0.75);
        });
        var manifestPath = Path.Combine(_pets.FolderOf(id), "pet.json");
        var text = File.ReadAllText(manifestPath);
        // Every action: fps 0 (not usable, so the action's default) and walk's scale 2 (walk is always 1.0).
        text = Regex.Replace(text, "\"fps\" : [0-9.]+", "\"fps\" : 0");
        File.WriteAllText(manifestPath, text);
        _pets.Library.Writing(id, store => store.SetScale(-1, PetAction.Sit));

        var pet = Assert.IsType<LoadedPet>(Load(id));

        Assert.Equal(PetAction.Walk.DefaultFps, pet.Actions[PetAction.Walk].Timing.Fps);
        Assert.Equal(PetAction.Run.DefaultFps, pet.Actions[PetAction.Run].Timing.Fps);
        Assert.Equal(1.0, pet.Actions[PetAction.Walk].Scale);
        Assert.Equal(0.75, pet.Actions[PetAction.Run].Scale);
        Assert.Equal(1.0, pet.Actions[PetAction.Sit].Scale);
    }

    // Pets that cannot be shown, and broken optional actions

    [Fact]
    public void APetWithoutWalkIsNotLoaded()
    {
        var frames = new[] { TestFrames.Canvas(8, 8, new PixelRect(0, 0, 8, 8)), TestFrames.Canvas(8, 8, new PixelRect(0, 0, 8, 8)) };
        var id = _pets.AddPet(store => TestFrames.Save(store, PetAction.Idle, frames));

        Assert.Null(Load(id));
    }

    [Fact]
    public void AnEmptyPetIsNotLoaded()
    {
        var id = _pets.AddPet(_ => { });

        Assert.Null(Load(id));
    }

    [Fact]
    public void AWalkWithoutOpaquePixelsIsNotLoaded()
    {
        var frames = new[] { TestFrames.Canvas(8, 8, block: null), TestFrames.Canvas(8, 8, block: null) };
        var id = _pets.AddPet(store => TestFrames.Save(store, PetAction.Walk, frames));
        var errors = new List<(PetAction?, Exception)>();

        Assert.Null(PetLoader.Load(_pets.Library.Store(id), (action, error) => errors.Add((action, error))));
        Assert.Equal(PetAction.Walk, Assert.Single(errors).Item1);
    }

    [Fact]
    public void AnUnreadableWalkFrameMeansNoPet()
    {
        var id = AddSampleGridPet();
        File.WriteAllBytes(Path.Combine(_pets.FolderOf(id), "walk", "frame-02.png"), [1, 2, 3]);
        var errors = new List<(PetAction?, Exception)>();

        Assert.Null(PetLoader.Load(_pets.Library.Store(id), (action, error) => errors.Add((action, error))));
        var (failed, exception) = Assert.Single(errors);
        Assert.Equal(PetAction.Walk, failed);
        Assert.IsType<ImageError>(exception);
    }

    [Fact]
    public void AMissingWalkFrameMeansNoPet()
    {
        var id = AddSampleGridPet();
        File.Delete(Path.Combine(_pets.FolderOf(id), "walk", "frame-00.png"));

        Assert.Null(Load(id));
    }

    [Fact]
    public void ACorruptManifestMeansNoPet()
    {
        var id = AddSampleGridPet();
        File.WriteAllText(Path.Combine(_pets.FolderOf(id), "pet.json"), "{ not json");
        var errors = new List<(PetAction?, Exception)>();

        Assert.Null(PetLoader.Load(_pets.Library.Store(id), (action, error) => errors.Add((action, error))));
        var (failed, exception) = Assert.Single(errors);
        Assert.Null(failed);
        Assert.IsType<PetStoreException>(exception);
    }

    [Fact]
    public void ACorruptOptionalActionIsSkipped()
    {
        var id = AddSampleGridPet();
        File.WriteAllBytes(Path.Combine(_pets.FolderOf(id), "petted", "frame-01.png"), [1, 2, 3]);
        File.Delete(Path.Combine(_pets.FolderOf(id), "fall", "frame-00.png"));
        var errors = new List<(PetAction?, Exception)>();

        var pet = Assert.IsType<LoadedPet>(PetLoader.Load(_pets.Library.Store(id), (action, error) => errors.Add((action, error))));

        Assert.DoesNotContain(PetAction.Petted, pet.Actions.Keys);
        Assert.DoesNotContain(PetAction.Fall, pet.Actions.Keys);
        Assert.Equal(6, pet.Actions.Count);
        Assert.Equal([PetAction.Fall, PetAction.Petted], errors.Select(error => error.Item1!.Value).Order());
    }

    [Fact]
    public void SkippedActionsAreListedWithTheirReason()
    {
        var id = AddSampleGridPet();
        File.WriteAllBytes(Path.Combine(_pets.FolderOf(id), "petted", "frame-01.png"), [1, 2, 3]);
        File.Delete(Path.Combine(_pets.FolderOf(id), "fall", "frame-00.png"));

        var pet = Assert.IsType<LoadedPet>(Load(id));

        var skipped = pet.Skipped.OrderBy(entry => entry.Action).ToList();
        Assert.Equal([PetAction.Fall, PetAction.Petted], skipped.Select(entry => entry.Action));
        var missing = Assert.IsType<PetStoreException>(skipped[0].Reason);
        Assert.Equal(PetStoreErrorKind.MissingFrame, missing.Error.Kind);
        Assert.Equal(ImageErrorKind.Unreadable, Assert.IsType<ImageError>(skipped[1].Reason).Kind);
    }

    [Fact]
    public void APetThatLoadedWholeHasNothingSkipped()
    {
        Assert.Empty(Assert.IsType<LoadedPet>(Load(AddSampleGridPet())).Skipped);
    }

    [Fact]
    public void TheStoreIsOnlyRead()
    {
        var id = AddSampleGridPet();
        var before = _pets.Library.Store(id).Fingerprint();

        Assert.NotNull(Load(id));

        Assert.False(_pets.Library.Store(id).Fingerprint().Changed(since: before));
    }
}

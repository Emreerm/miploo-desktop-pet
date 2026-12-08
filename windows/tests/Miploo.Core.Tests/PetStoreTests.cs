namespace Miploo.Core.Tests;

public sealed class PetStoreTests : IDisposable
{
    private readonly TempDirectory _root = new("PetStoreTests");
    private readonly PetStore _store;

    public PetStoreTests()
    {
        _store = PetStore.WithCallerLocking(_root.Path);
    }

    public void Dispose() => _root.Dispose();

    private string RootPath => _root.Path;

    /// <summary>A 4x4 image whose top-left pixel encodes <paramref name="marker"/>, so frames can be told apart
    /// after a round trip.</summary>
    private static RgbaImage Frame(byte marker)
    {
        var img = new RgbaImage(4, 4, fill: (0, 0, 0, 0));
        img.SetPixel(0, 0, (marker, 10, 20, 255));
        return img;
    }

    private static List<RgbaImage> Frames(int count) =>
        Enumerable.Range(0, count).Select(i => Frame((byte)(100 + i))).ToList();

    private string ActionFolder(PetAction action) => Path.Combine(RootPath, action.RawValue);

    private static void AssertStoreError(PetStoreError expected, Action action)
    {
        var error = Assert.Throws<PetStoreException>(action);
        Assert.Equal(expected, error.Error);
    }

    [Fact]
    public void SetScaleRewritesOnlyTheScale()
    {
        _store.SaveAction(PetAction.Sleep, Frame(1), Frames(4), excluded: [2], scale: 1.0, frameCountHint: 6);
        _store.SetScale(0.7, PetAction.Sleep);
        var entry = _store.LoadManifest().Actions["sleep"];
        Assert.Equal(0.7, entry.Scale);
        Assert.Equal([2], entry.ExcludedFrames);
        Assert.Equal(6, entry.FrameCountHint);
        Assert.Equal(Frames(4), _store.LoadAllFrames(PetAction.Sleep));
    }

    [Fact]
    public void SetExcludedFramesRewritesOnlyTheExclusions()
    {
        _store.SaveAction(PetAction.Sleep, Frame(1), Frames(4), excluded: [2], scale: 0.8, frameCountHint: 6);
        var framesBefore = File.ReadAllBytes(Path.Combine(ActionFolder(PetAction.Sleep), "frame-00.png"));
        _store.SetExcludedFrames([0, 3], PetAction.Sleep);
        var entry = _store.LoadManifest().Actions["sleep"];
        Assert.Equal([0, 3], entry.ExcludedFrames);
        Assert.Equal(4, entry.FrameCount);
        Assert.Equal(0.8, entry.Scale);
        Assert.Equal(6, entry.FrameCountHint);
        Assert.Equal(framesBefore, File.ReadAllBytes(Path.Combine(ActionFolder(PetAction.Sleep), "frame-00.png")));

        AssertStoreError(PetStoreError.TooFewFrames, () => _store.SetExcludedFrames([0, 1, 2], PetAction.Sleep));
        Assert.Equal([0, 3], _store.LoadManifest().Actions["sleep"].ExcludedFrames);
        // An action never saved is left alone.
        _store.SetExcludedFrames([1], PetAction.Run);
        Assert.False(_store.LoadManifest().Actions.ContainsKey("run"));
    }

    [Fact]
    public void SetScaleKeepsWalkAtOneAndIgnoresMissingActions()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(4), excluded: [], scale: 1.0, frameCountHint: null);
        _store.SetScale(0.7, PetAction.Walk);
        _store.SetScale(0.7, PetAction.Run);
        var manifest = _store.LoadManifest();
        Assert.Equal(1.0, manifest.Actions["walk"].Scale);
        Assert.False(manifest.Actions.ContainsKey("run"));
    }

    [Fact]
    public void FirstFrameIsTheFirstOneKept()
    {
        Assert.Null(_store.LoadFirstFrame(PetAction.Walk));
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(4), excluded: [0, 1], scale: 1.0, frameCountHint: null);
        Assert.Equal((byte)102, _store.LoadFirstFrame(PetAction.Walk)?.Pixel(0, 0).R);
    }

    [Fact]
    public void EncodedSaveMatchesADirectSave()
    {
        var encoded = PetStore.Encode(Frame(1), Frames(3));
        Assert.Equal(3, encoded.FrameCount);
        _store.SaveAction(PetAction.Sit, encoded, excluded: [1], scale: 0.7, frameCountHint: 4);
        Assert.Equal(Frames(3), _store.LoadAllFrames(PetAction.Sit));
        Assert.Equal(Frame(1), _store.LoadSource(PetAction.Sit));
        var entry = _store.LoadManifest().Actions["sit"];
        Assert.Equal([1], entry.ExcludedFrames);
        Assert.Equal(4, entry.FrameCountHint);
        Assert.Equal(0.7, entry.Scale, 0.0001);
        Assert.Throws<PetStoreException>(() =>
            _store.SaveAction(PetAction.Run, encoded, excluded: [0, 1], scale: 1, frameCountHint: null));
    }

    [Fact]
    public void LoadManifestIsEmptyWhenNothingSaved()
    {
        var manifest = _store.LoadManifest();
        Assert.Empty(manifest.Actions);
    }

    [Fact]
    public void SaveThenLoadRoundTrip()
    {
        var source = new RgbaImage(12, 4, fill: (255, 0, 255, 255));
        var saved = Frames(3);
        _store.SaveAction(PetAction.Walk, source, saved, excluded: [1], scale: 1.0, frameCountHint: null);

        Assert.Equal([saved[0], saved[2]], _store.LoadFrames(PetAction.Walk));
        Assert.Equal(saved, _store.LoadAllFrames(PetAction.Walk));
        Assert.Equal(source, _store.LoadSource(PetAction.Walk));

        var entry = _store.LoadManifest().Actions["walk"];
        Assert.Equal(3, entry.FrameCount);
        Assert.Equal([1], entry.ExcludedFrames);
    }

    [Fact]
    public void ManifestRecordsScaleFpsAndHint()
    {
        _store.SaveAction(PetAction.Run, Frame(1), Frames(2), excluded: [], scale: 1.2, frameCountHint: 8);

        var entry = _store.LoadManifest().Actions["run"];
        Assert.Equal(PetAction.Run.DefaultFps, entry.Fps);
        Assert.Equal(1.2, entry.Scale);
        Assert.Equal(8, entry.FrameCountHint);
    }

    [Fact]
    public void SavingAgainReplacesOldFrames()
    {
        _store.SaveAction(PetAction.Idle, Frame(1), Frames(5), excluded: [4], scale: 1.0, frameCountHint: null);
        _store.SaveAction(PetAction.Idle, Frame(2), Frames(3), excluded: [], scale: 1.0, frameCountHint: null);

        var folder = ActionFolder(PetAction.Idle);
        Assert.True(File.Exists(Path.Combine(folder, "frame-02.png")));
        Assert.False(File.Exists(Path.Combine(folder, "frame-03.png")));
        Assert.False(File.Exists(Path.Combine(folder, "frame-04.png")));
        Assert.Equal(3, _store.LoadAllFrames(PetAction.Idle).Count);
        Assert.Equal([], _store.LoadManifest().Actions["idle"].ExcludedFrames);
        var entries = Directory.EnumerateFileSystemEntries(RootPath).Select(Path.GetFileName)
            .Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["idle", "pet.json"], entries);
    }

    [Fact]
    public void CorruptManifestThrows()
    {
        Directory.CreateDirectory(RootPath);
        File.WriteAllText(Path.Combine(RootPath, "pet.json"), "not json");

        AssertStoreError(PetStoreError.CorruptManifest, () => _store.LoadManifest());
    }

    [Fact]
    public void MissingFrameFileThrows()
    {
        _store.SaveAction(PetAction.Sit, Frame(1), Frames(3), excluded: [], scale: 1.0, frameCountHint: null);
        File.Delete(Path.Combine(ActionFolder(PetAction.Sit), "frame-01.png"));

        var error = Assert.Throws<PetStoreException>(() => _store.LoadFrames(PetAction.Sit));
        Assert.Equal(PetStoreErrorKind.MissingFrame, error.Error.Kind);
    }

    [Fact]
    public void RemoveActionDeletesFolderAndManifestEntry()
    {
        _store.SaveAction(PetAction.Sleep, Frame(1), Frames(2), excluded: [], scale: 0.5, frameCountHint: null);
        _store.SaveAction(PetAction.Walk, Frame(2), Frames(2), excluded: [], scale: 1.0, frameCountHint: null);

        _store.RemoveAction(PetAction.Sleep);

        Assert.False(Directory.Exists(ActionFolder(PetAction.Sleep)));
        var manifest = _store.LoadManifest();
        Assert.False(manifest.Actions.ContainsKey("sleep"));
        Assert.True(manifest.Actions.ContainsKey("walk"));
    }

    [Fact]
    public void SaveActionRepairsCorruptManifest()
    {
        Directory.CreateDirectory(RootPath);
        File.WriteAllText(Path.Combine(RootPath, "pet.json"), "not json");

        _store.SaveAction(PetAction.Walk, Frame(1), Frames(2), excluded: [], scale: 1.0, frameCountHint: null);

        var manifest = _store.LoadManifest();
        Assert.Equal(["walk"], manifest.Actions.Keys);
        Assert.Equal(2, manifest.Actions["walk"].FrameCount);
    }

    [Fact]
    public void RemoveActionWithCorruptManifestDeletesNothing()
    {
        _store.SaveAction(PetAction.Sleep, Frame(1), Frames(2), excluded: [], scale: 0.5, frameCountHint: null);
        File.WriteAllText(Path.Combine(RootPath, "pet.json"), "not json");

        AssertStoreError(PetStoreError.CorruptManifest, () => _store.RemoveAction(PetAction.Sleep));
        Assert.True(Directory.Exists(ActionFolder(PetAction.Sleep)));
    }

    [Fact]
    public void MinimumKeptFramesIsTwo()
    {
        Assert.Equal(2, PetStore.MinimumKeptFrames);
        Assert.True(PetStore.KeepsEnoughFrames(frameCount: 3, excluded: [1]));
        Assert.False(PetStore.KeepsEnoughFrames(frameCount: 2, excluded: [0]));
        Assert.False(PetStore.KeepsEnoughFrames(frameCount: 1, excluded: []));
        // Out-of-range indices hide nothing.
        Assert.True(PetStore.KeepsEnoughFrames(frameCount: 2, excluded: [5]));
    }

    [Fact]
    public void SaveRejectsFewerThanMinimumKeptFrames()
    {
        AssertStoreError(PetStoreError.TooFewFrames, () =>
            _store.SaveAction(PetAction.Walk, Frame(1), Frames(2), excluded: [1], scale: 1.0, frameCountHint: null));
        AssertStoreError(PetStoreError.TooFewFrames, () =>
            _store.SaveAction(PetAction.Sit, Frame(1), Frames(1), excluded: [], scale: 1.0, frameCountHint: null));
        Assert.False(Directory.Exists(RootPath), "nothing may be written");
    }

    [Fact]
    public void SaveWalkPinsScaleToOne()
    {
        _store.SaveAction(PetAction.Walk, Frame(1), Frames(2), excluded: [], scale: 2.0, frameCountHint: null);
        Assert.Equal(1.0, _store.LoadManifest().Actions["walk"].Scale);

        _store.SaveAction(PetAction.Sit, Frame(1), Frames(2), excluded: [], scale: 2.0, frameCountHint: null);
        Assert.Equal(2.0, _store.LoadManifest().Actions["sit"].Scale);
    }

    // Port-only

    [Fact]
    public void PostChangedUsesTheInjectedSignal()
    {
        var signal = new CountingSignal();
        PetStore.WithCallerLocking(RootPath, signal).PostChanged();
        Assert.Equal(1, signal.Posts);
        PetStore.WithCallerLocking(RootPath).PostChanged(); // the default signal does nothing and does not throw
    }

    [Fact]
    public void SavingDoesNotPostTheChangeSignal()
    {
        var signal = new CountingSignal();
        var store = PetStore.WithCallerLocking(RootPath, signal);
        store.SaveAction(PetAction.Walk, Frame(1), Frames(2), excluded: [], scale: 1.0, frameCountHint: null);
        Assert.Equal(0, signal.Posts);
    }

    private sealed class CountingSignal : IChangeSignal
    {
        public int Posts { get; private set; }

        public void Post() => Posts++;
    }
}

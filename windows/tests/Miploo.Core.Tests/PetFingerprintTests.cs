namespace Miploo.Core.Tests;

public sealed class PetFingerprintTests : IDisposable
{
    private readonly TempDirectory _root = new("PetFingerprintTests");
    private readonly PetStore _store;

    public PetFingerprintTests()
    {
        _store = PetStore.WithCallerLocking(_root.Path);
    }

    public void Dispose() => _root.Dispose();

    private static List<RgbaImage> Frames(int count, byte marker = 100) =>
        Enumerable.Range(0, count).Select(index =>
        {
            var image = new RgbaImage(4, 4, fill: (0, 0, 0, 0));
            image.SetPixel(0, 0, (unchecked((byte)(marker + index)), 10, 20, 255));
            return image;
        }).ToList();

    private void SaveWalk(byte marker = 100, int[]? excluded = null) =>
        _store.SaveAction(PetAction.Walk, Frames(1, marker)[0], Frames(4, marker), excluded: excluded ?? [],
                          scale: 1.0, frameCountHint: null);

    // Rule

    [Fact]
    public void NoPreviousAttemptAlwaysNeedsAReload()
    {
        Assert.True(_store.Fingerprint().Changed(since: null));
    }

    [Fact]
    public void UntouchedFolderIsUnchanged()
    {
        SaveWalk();
        var before = _store.Fingerprint();
        _ = _store.LoadManifest();
        _ = _store.LoadFrames(PetAction.Walk);
        Assert.False(_store.Fingerprint().Changed(since: before));
    }

    [Fact]
    public void MissingManifestIsStableAndDiffersFromASavedOne()
    {
        var empty = _store.Fingerprint();
        Assert.False(_store.Fingerprint().Changed(since: empty));
        SaveWalk();
        Assert.True(_store.Fingerprint().Changed(since: empty));
    }

    // Every write path changes it

    [Fact]
    public void SavingAnotherActionChangesIt()
    {
        SaveWalk();
        var before = _store.Fingerprint();
        _store.SaveAction(PetAction.Sleep, Frames(1)[0], Frames(3), excluded: [], scale: 0.8, frameCountHint: null);
        Assert.True(_store.Fingerprint().Changed(since: before));
    }

    /// <summary>Swift relies on the inode (<c>fileNumber</c>) here; this port has no file number, so the store
    /// guarantees the intent instead: every manifest rewrite gets a modification time later than the file it
    /// replaces (bumped when the clock or the file system's precision would repeat it).</summary>
    [Fact]
    public void ResavingWithAnIdenticalManifestStillChangesIt()
    {
        // Same frame count, exclusions and scale: the manifest bytes match, but the frames are new.
        SaveWalk(marker: 100);
        var before = _store.Fingerprint();
        SaveWalk(marker: 50);
        var after = _store.Fingerprint();
        Assert.Equal(before.Manifest, after.Manifest);
        Assert.True(after.Changed(since: before));
    }

    [Fact]
    public void ChangingExclusionsChangesIt()
    {
        SaveWalk();
        var before = _store.Fingerprint();
        SaveWalk(excluded: [1]);
        Assert.True(_store.Fingerprint().Changed(since: before));
    }

    [Fact]
    public void SettingAScaleChangesIt()
    {
        SaveWalk();
        _store.SaveAction(PetAction.Sleep, Frames(1)[0], Frames(3), excluded: [], scale: 0.8, frameCountHint: null);
        var before = _store.Fingerprint();
        _store.SetScale(0.6, PetAction.Sleep);
        Assert.True(_store.Fingerprint().Changed(since: before));
    }

    [Fact]
    public void RemovingAnActionChangesIt()
    {
        SaveWalk();
        _store.SaveAction(PetAction.Sleep, Frames(1)[0], Frames(3), excluded: [], scale: 0.8, frameCountHint: null);
        var before = _store.Fingerprint();
        _store.RemoveAction(PetAction.Sleep);
        Assert.True(_store.Fingerprint().Changed(since: before));
    }

    [Fact]
    public void RepairingACorruptManifestChangesIt()
    {
        Directory.CreateDirectory(_root.Path);
        File.WriteAllText(Path.Combine(_root.Path, "pet.json"), "{ not json");
        var broken = _store.Fingerprint();
        Assert.False(_store.Fingerprint().Changed(since: broken));
        SaveWalk();
        Assert.True(_store.Fingerprint().Changed(since: broken));
    }

    // Port-only: the byte-identical rewrite must change the fingerprint however fast it happens.

    [Fact]
    public void ARewriteIsDatedAfterTheFileItReplacesEvenWhenTheClockIsBehind()
    {
        // A replaced file dated in the future stands in for a coarse clock (NTFS stamps tick every ~1-16 ms) or a
        // clock set back: the store must still give the new manifest a later time.
        SaveWalk();
        var manifest = Path.Combine(_root.Path, "pet.json");
        var future = DateTime.UtcNow + TimeSpan.FromHours(1);
        File.SetLastWriteTimeUtc(manifest, future);
        var before = _store.Fingerprint();

        _store.SetScale(1.0, PetAction.Walk);

        var after = _store.Fingerprint();
        Assert.Equal(before.Manifest, after.Manifest);
        Assert.True(after.Modified > future, $"{after.Modified:O} is not after {future:O}");
        Assert.True(after.Changed(since: before));
    }

    [Fact]
    public void BackToBackIdenticalManifestRewritesAlwaysChangeIt()
    {
        SaveWalk();
        _store.SaveAction(PetAction.Sleep, Frames(1)[0], Frames(3), excluded: [], scale: 0.8, frameCountHint: null);
        var previous = _store.Fingerprint();
        for (var i = 0; i < 20; i++)
        {
            _store.SetScale(0.8, PetAction.Sleep);
            var now = _store.Fingerprint();
            Assert.Equal(previous.Manifest, now.Manifest);
            Assert.True(now.Changed(since: previous), $"rewrite {i}");
            previous = now;
        }
    }
}

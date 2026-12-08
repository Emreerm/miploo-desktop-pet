using System.Globalization;

namespace Miploo.Core;

public enum PetStoreErrorKind
{
    CorruptManifest,
    MissingFrame,
    TooFewFrames,
}

/// <summary>Swift <c>PetStoreError</c>. <see cref="Detail"/> is the <c>missingFrame</c> payload
/// (<c>"&lt;action&gt;/&lt;file&gt;"</c>), empty otherwise. Value equality, like the Swift enum.</summary>
public sealed record PetStoreError
{
    private PetStoreError(PetStoreErrorKind kind, string detail)
    {
        Kind = kind;
        Detail = detail;
    }

    public PetStoreErrorKind Kind { get; }

    public string Detail { get; }

    public static PetStoreError CorruptManifest { get; } = new(PetStoreErrorKind.CorruptManifest, "");

    /// <summary>Fewer than <see cref="PetStore.MinimumKeptFrames"/> frames would stay visible.</summary>
    public static PetStoreError TooFewFrames { get; } = new(PetStoreErrorKind.TooFewFrames, "");

    public static PetStoreError MissingFrame(string file) => new(PetStoreErrorKind.MissingFrame, file);

    public override string ToString() =>
        Kind == PetStoreErrorKind.MissingFrame ? $"missingFrame({Detail})" : Kind.ToString();
}

public sealed class PetStoreException : Exception
{
    public PetStoreException(PetStoreError error, Exception? innerException = null)
        : base($"Pet store error: {error}", innerException)
    {
        Error = error;
    }

    public PetStoreError Error { get; }
}

/// <summary>Tells other parts of the app (and other processes) that a pet changed on disk. Swift posts the
/// distributed notification <c>com.emreerim.ScreenPet.petChanged</c>; the Windows app supplies its own.</summary>
public interface IChangeSignal
{
    void Post();
}

/// <summary>The steps of a write where a test can inject a failure or a crash.</summary>
internal enum PetStoreStep
{
    /// <summary>Before the PNGs are written into the staging folder.</summary>
    WriteFiles,

    /// <summary>After the staging folder is complete, before the new manifest temp file is written.</summary>
    WriteManifest,

    /// <summary>Before the current action folder is moved aside (also before <c>RemoveAction</c>'s rename).</summary>
    MoveAside,

    /// <summary>Before the staging folder is moved in as the action folder.</summary>
    MoveIn,

    /// <summary>Before the new manifest replaces <c>pet.json</c>.</summary>
    ReplaceManifest,

    /// <summary>After <c>pet.json</c> is replaced, before the set-aside folder is retired.</summary>
    RetireOld,
}

/// <summary>Test hook: throws from <see cref="Before"/> to make a write fail at that step, on any platform.
/// An exception for which <see cref="IsCrash"/> is true propagates without any clean-up, like a process that
/// died at that step (claims are still released, as the process's memory would be).</summary>
internal interface IPetStoreFaults
{
    void Before(PetStoreStep step);

    bool IsCrash(Exception error);
}

public sealed class PetStore
{
    /// <summary>Every stored action keeps at least this many visible frames; one frame is not an animation.</summary>
    public const int MinimumKeptFrames = 2;

    internal const string ManifestName = "pet.json";
    private const string SourceName = "source.png";

    /// <summary>How long a reader waits for a save in this process to move an action folder back in.</summary>
    private static readonly TimeSpan SwapWait = TimeSpan.FromSeconds(2);

    private readonly IChangeSignal _changeSignal;
    private readonly IPetStoreFaults _faults;
    private readonly LibraryLockHold? _lockHold;

    public PetStore(string root, IChangeSignal? changeSignal = null)
        : this(root, changeSignal, faults: null)
    {
    }

    internal PetStore(string root, IChangeSignal? changeSignal, IPetStoreFaults? faults)
        : this(root, changeSignal, faults, lockHold: null)
    {
    }

    /// <summary>A store whose writes run under the library lock while <paramref name="lockHold"/> is held
    /// (<see cref="PetLibrary.Writing{T}"/>). While it is, its writers treat every unclaimed leftover of a save as
    /// dead, whatever its date (<see cref="PetRecovery.Recover"/>).</summary>
    internal PetStore(string root, IChangeSignal? changeSignal, IPetStoreFaults? faults, LibraryLockHold? lockHold)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        Root = root;
        _changeSignal = changeSignal ?? NoChangeSignal.Instance;
        _faults = faults ?? NoFaults.Instance;
        _lockHold = lockHold;
    }

    public string Root { get; }

    private string ManifestPath => Path.Combine(Root, ManifestName);

    /// <summary>True when <paramref name="frameCount"/> frames minus <paramref name="excluded"/> leaves at least
    /// <see cref="MinimumKeptFrames"/>. Indices outside <c>0..&lt;frameCount</c> hide nothing.</summary>
    public static bool KeepsEnoughFrames(int frameCount, IReadOnlyCollection<int> excluded)
    {
        ArgumentNullException.ThrowIfNull(excluded);
        var hidden = excluded.Distinct().Count(index => index >= 0 && index < frameCount);
        return frameCount - hidden >= MinimumKeptFrames;
    }

    /// <summary>Returns an empty manifest when <c>pet.json</c> does not exist yet.</summary>
    /// <exception cref="PetStoreException"><c>CorruptManifest</c> when it cannot be read or decoded.</exception>
    public PetManifest LoadManifest()
    {
        Recover();
        return ReadManifest();
    }

    /// <summary>Writes the action into a hidden staging folder and swaps it in, so a failed save leaves the
    /// previous version of the action intact. A corrupt <c>pet.json</c> is replaced by a fresh manifest, so saving
    /// again repairs the store. Throws <c>TooFewFrames</c> before writing anything when fewer than
    /// <see cref="MinimumKeptFrames"/> stay visible. Walk's scale is always stored as 1.0, fps as the action's
    /// default. The caller's images are only read.</summary>
    public void SaveAction(PetAction action, RgbaImage source, IReadOnlyList<RgbaImage> frames,
                           IReadOnlyCollection<int> excluded, double scale, int? frameCountHint)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(frames);
        Save(action, frames.Count, excluded, scale, frameCountHint, staging =>
        {
            WritePng(source, Path.Combine(staging, SourceName));
            for (var index = 0; index < frames.Count; index++)
            {
                WritePng(frames[index], Path.Combine(staging, FrameName(index)));
            }
        });
    }

    /// <summary>PNG bytes of one action, encoded ahead of a save so the slow part can run before a lock is taken.</summary>
    public sealed class EncodedFrames
    {
        internal EncodedFrames(byte[] source, IReadOnlyList<byte[]> frames)
        {
            Source = source;
            Frames = frames.Select(frame => (ReadOnlyMemory<byte>)frame).ToArray();
        }

        public ReadOnlyMemory<byte> Source { get; }

        public IReadOnlyList<ReadOnlyMemory<byte>> Frames { get; }

        public int FrameCount => Frames.Count;
    }

    /// <summary>Encodes the source and every frame as PNG. Slow; run it before taking any lock.</summary>
    /// <exception cref="ImageError">An image cannot be encoded (for example an empty one).</exception>
    public static EncodedFrames Encode(RgbaImage source, IReadOnlyList<RgbaImage> frames)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(frames);
        return new EncodedFrames(source.PngData(), frames.Select(frame => frame.PngData()).ToArray());
    }

    /// <summary><see cref="SaveAction(PetAction, RgbaImage, IReadOnlyList{RgbaImage}, IReadOnlyCollection{int}, double, int?)"/>
    /// with frames already encoded: writes the bytes, swaps the folder in and updates the manifest.</summary>
    public void SaveAction(PetAction action, EncodedFrames encoded, IReadOnlyCollection<int> excluded, double scale,
                           int? frameCountHint)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        Save(action, encoded.FrameCount, excluded, scale, frameCountHint, staging =>
        {
            PetFolder.WriteDurably(Path.Combine(staging, SourceName), encoded.Source.Span);
            for (var index = 0; index < encoded.Frames.Count; index++)
            {
                PetFolder.WriteDurably(Path.Combine(staging, FrameName(index)), encoded.Frames[index].Span);
            }
        });
    }

    /// <summary>Rewrites only the stored scale of <paramref name="action"/> (walk stays 1.0); does nothing when it
    /// was never saved. A scale that is not finite or not positive is stored as 1.0 (<see cref="StoredScale"/>).</summary>
    public void SetScale(double scale, PetAction action)
    {
        var manifest = LoadManifestForWrite();
        if (!manifest.Actions.TryGetValue(action.RawValue, out var entry))
        {
            return;
        }
        var updated = entry with { Scale = StoredScale(action, scale) };
        WriteManifest(manifest.SettingAction(action.RawValue, updated));
    }

    /// <summary>Rewrites only which frames of <paramref name="action"/> are left out; its frames, scale and hint
    /// stay. Throws <c>TooFewFrames</c> before writing when fewer than <see cref="MinimumKeptFrames"/> would stay
    /// visible; does nothing when it was never saved.</summary>
    public void SetExcludedFrames(IReadOnlyCollection<int> excluded, PetAction action)
    {
        ArgumentNullException.ThrowIfNull(excluded);
        var manifest = LoadManifestForWrite();
        if (!manifest.Actions.TryGetValue(action.RawValue, out var entry))
        {
            return;
        }
        if (!KeepsEnoughFrames(entry.FrameCount, excluded))
        {
            throw new PetStoreException(PetStoreError.TooFewFrames);
        }
        var kept = excluded.Where(index => index >= 0 && index < entry.FrameCount).Distinct().Order().ToArray();
        WriteManifest(manifest.SettingAction(action.RawValue, entry with { ExcludedFrames = kept }));
    }

    /// <summary>Frames for playback, with excluded frames removed. Empty when the action was never saved.</summary>
    public IReadOnlyList<RgbaImage> LoadFrames(PetAction action)
    {
        if (!LoadManifest().Actions.TryGetValue(action.RawValue, out var entry))
        {
            return [];
        }
        var excluded = entry.ExcludedFrames.ToHashSet();
        return FrameIndices(entry).Where(index => !excluded.Contains(index))
            .Select(index => LoadImage(action, FrameName(index))).ToList();
    }

    /// <summary>The first frame played (excluded frames skipped), for a thumbnail; null when the action was never
    /// saved. Reads one image, not the whole animation.</summary>
    public RgbaImage? LoadFirstFrame(PetAction action)
    {
        if (!LoadManifest().Actions.TryGetValue(action.RawValue, out var entry))
        {
            return null;
        }
        var excluded = entry.ExcludedFrames.ToHashSet();
        var first = FrameIndices(entry).Where(index => !excluded.Contains(index)).Select(index => (int?)index)
            .FirstOrDefault();
        return first is { } index ? LoadImage(action, FrameName(index)) : null;
    }

    /// <summary>Every saved frame, including excluded ones. Empty when the action was never saved.</summary>
    public IReadOnlyList<RgbaImage> LoadAllFrames(PetAction action)
    {
        if (!LoadManifest().Actions.TryGetValue(action.RawValue, out var entry))
        {
            return [];
        }
        return FrameIndices(entry).Select(index => LoadImage(action, FrameName(index))).ToList();
    }

    public RgbaImage LoadSource(PetAction action)
    {
        Recover();
        return LoadImage(action, SourceName);
    }

    /// <summary>Reads the manifest first, so a corrupt manifest throws before anything is deleted. The folder is
    /// renamed aside in one step and then deleted, so a file held open on Windows cannot leave half an action.
    /// Set-aside <c>-old-</c> folders of this action are retired too, so none can be restored afterwards.</summary>
    public void RemoveAction(PetAction action)
    {
        var operationStart = DateTime.UtcNow;
        var manifest = LoadManifestForWrite(operationStart);
        foreach (var old in PetRecovery.OldFolders(Root, action, operationStart, WriterHoldsLock))
        {
            PetFolder.TryRetire(Root, action, old, retry: true);
        }
        var folder = Folder(action);
        if (Directory.Exists(folder))
        {
            var removed = PetFolder.RemovedPath(Root, action);
            using (PetFolder.Claim(removed))
            {
                _faults.Before(PetStoreStep.MoveAside);
                IoErrors.Retrying(() => Directory.Move(folder, removed));
                PetFolder.TryDeleteDirectory(removed, retry: true);
            }
        }
        if (!manifest.Actions.ContainsKey(action.RawValue))
        {
            return;
        }
        WriteManifest(manifest.RemovingAction(action.RawValue));
    }

    /// <summary>The current state of <c>pet.json</c>; see <see cref="PetFingerprint"/>. Never throws and never
    /// changes the folder: a missing or unreadable manifest has its own stable fingerprint.</summary>
    public PetFingerprint Fingerprint()
    {
        DateTime? modified = null;
        byte[]? manifest = null;
        try
        {
            var info = new FileInfo(ManifestPath);
            modified = info.Exists ? info.LastWriteTimeUtc : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // No date: the fingerprint of an unreadable manifest.
        }
        try
        {
            manifest = PetFolder.ReadShared(ManifestPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // No bytes: missing or unreadable.
        }
        return new PetFingerprint(manifest, modified, fileNumber: null);
    }

    /// <summary>Tells everyone else that this pet changed (the injected <see cref="IChangeSignal"/>).
    /// Saves never post on their own: the caller posts once after a batch of writes.</summary>
    public void PostChanged() => _changeSignal.Post();

    private static string FrameName(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"frame-{index:00}.png");

    private static IEnumerable<int> FrameIndices(ActionManifest entry) => Enumerable.Range(0, Math.Max(0, entry.FrameCount));

    private string Folder(PetAction action) => Path.Combine(Root, action.RawValue);

    private void Recover() => PetRecovery.Recover(Root, DateTime.UtcNow);

    /// <summary>True while this store's caller holds the library lock (see the constructor).</summary>
    private bool WriterHoldsLock => _lockHold is { IsHeld: true };

    /// <summary>Recovery before a write: the manifest, read after it. Refuses to write over a save that recovery
    /// could not resolve (for example a file still held open), so that save can never be rolled forward over
    /// this one later. Under the library lock every unclaimed save counts, also one dated in the future (a clock
    /// set back after a crash), which would otherwise be rolled forward over this write once its date passed.</summary>
    /// <exception cref="IOException">An interrupted save is still unresolved.</exception>
    private PetManifest LoadManifestForWrite(DateTime? operationStart = null)
    {
        if (!PetRecovery.Recover(Root, operationStart ?? DateTime.UtcNow, WriterHoldsLock))
        {
            throw new IOException($"An interrupted save in {Root} could not be repaired yet; try again.");
        }
        return ReadManifest();
    }

    /// <summary>The scale written for <paramref name="action"/>: walk is 1.0; a requested scale that is not finite
    /// or not positive becomes 1.0, the value the Mac app's loader falls back to (and JSON cannot hold NaN or
    /// infinity anyway).</summary>
    private static double StoredScale(PetAction action, double requested) =>
        ScaleEstimator.EffectiveScale(action, double.IsFinite(requested) && requested > 0 ? requested : 1.0);

    /// <summary>Writes one PNG into a staging folder, flushed to disk before the swap can delete the old version.</summary>
    private static void WritePng(RgbaImage image, string path)
    {
        byte[] png;
        try
        {
            png = image.PngData();
        }
        catch (ImageError error)
        {
            throw ImageError.Unwritable(path, error);
        }
        PetFolder.WriteDurably(path, png);
    }

    private PetManifest ReadManifest()
    {
        if (!File.Exists(ManifestPath))
        {
            return new PetManifest();
        }
        byte[] data;
        try
        {
            data = PetFolder.ReadShared(ManifestPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new PetStoreException(PetStoreError.CorruptManifest, error);
        }
        return PetManifestJson.Decode(data);
    }

    /// <summary>The shared save (protocol in the class remarks): <paramref name="writeFiles"/> fills the staging
    /// folder, then the new manifest temp is written, the folders are swapped and the manifest replaced. A failure
    /// undoes what was done (<see cref="Undo"/>); a crash is repaired by <see cref="PetRecovery"/>.</summary>
    private void Save(PetAction action, int frameCount, IReadOnlyCollection<int> excluded, double scale,
                      int? frameCountHint, Action<string> writeFiles)
    {
        ArgumentNullException.ThrowIfNull(excluded);
        if (!KeepsEnoughFrames(frameCount, excluded))
        {
            throw new PetStoreException(PetStoreError.TooFewFrames);
        }
        PetManifest manifest;
        try
        {
            manifest = LoadManifestForWrite();
        }
        catch (PetStoreException error) when (error.Error == PetStoreError.CorruptManifest)
        {
            manifest = new PetManifest();
        }
        var entry = new ActionManifest(
            frameCount: frameCount,
            excludedFrames: excluded.Distinct().Order().ToArray(),
            scale: StoredScale(action, scale),
            fps: action.DefaultFps,
            frameCountHint: frameCountHint);
        var manifestBytes = PetManifestJson.Encode(manifest.SettingAction(action.RawValue, entry));
        Directory.CreateDirectory(Root);

        var swap = new Swap(Root, action, Guid.NewGuid());
        using var claimStaging = PetFolder.Claim(swap.Staging);
        using var claimTemp = PetFolder.Claim(swap.Temp);
        using var claimOld = PetFolder.Claim(swap.Old);
        var stage = SwapStage.Staging;
        try
        {
            Directory.CreateDirectory(swap.Staging);
            _faults.Before(PetStoreStep.WriteFiles);
            writeFiles(swap.Staging);

            _faults.Before(PetStoreStep.WriteManifest);
            stage = SwapStage.ManifestWritten;
            PetFolder.WriteDurably(swap.Temp, manifestBytes);
            PetFolder.MakeLaterThanCurrent(swap.Temp, ManifestPath);

            using (PetFolder.MarkSwapping(swap.Folder))
            {
                if (Directory.Exists(swap.Folder))
                {
                    _faults.Before(PetStoreStep.MoveAside);
                    IoErrors.Retrying(() => Directory.Move(swap.Folder, swap.Old));
                    stage = SwapStage.OldAside;
                }
                _faults.Before(PetStoreStep.MoveIn);
                IoErrors.Retrying(() => Directory.Move(swap.Staging, swap.Folder));
            }
            stage = SwapStage.NewIn;

            _faults.Before(PetStoreStep.ReplaceManifest);
            IoErrors.Retrying(() => File.Move(swap.Temp, ManifestPath, overwrite: true));
            stage = SwapStage.Committed;
        }
        catch (Exception error) when (!_faults.IsCrash(error))
        {
            Undo(swap, stage);
            throw;
        }

        if (Directory.Exists(swap.Old))
        {
            try
            {
                _faults.Before(PetStoreStep.RetireOld);
                PetFolder.TryRetire(Root, action, swap.Old, retry: true);
            }
            catch (IOException error) when (!_faults.IsCrash(error))
            {
                // Best effort: an -old- folder whose temp is gone is retired by a later recovery, never restored.
            }
        }
    }

    /// <summary>Puts the previous version back after a failed save. When an undo step fails, the save's hidden
    /// entries are left exactly as they are, which is a state <see cref="PetRecovery"/> resolves (back, or forward
    /// once the new folder is in) on the next load or save.</summary>
    private void Undo(Swap swap, SwapStage stage)
    {
        using var swapping = PetFolder.MarkSwapping(swap.Folder);
        if (stage == SwapStage.NewIn && !PetFolder.TryMoveDirectory(swap.Folder, swap.Staging, retry: true))
        {
            return;
        }
        if (stage is SwapStage.OldAside or SwapStage.NewIn && Directory.Exists(swap.Old)
            && !PetFolder.TryMoveDirectory(swap.Old, swap.Folder, retry: true))
        {
            return;
        }
        if (File.Exists(swap.Temp) && !PetFolder.TryDeleteFile(swap.Temp, retry: true))
        {
            return;
        }
        PetFolder.TryDeleteDirectory(swap.Staging, retry: true);
    }

    /// <summary>How far a save got; decides what <see cref="Undo"/> has to put back.</summary>
    private enum SwapStage
    {
        Staging,
        ManifestWritten,
        OldAside,
        NewIn,
        Committed,
    }

    /// <summary>The hidden paths of one save, tied together by one GUID.</summary>
    private sealed class Swap(string root, PetAction action, Guid id)
    {
        public string Folder { get; } = Path.Combine(root, action.RawValue);

        public string Staging { get; } = PetFolder.StagingPath(root, action, id);

        public string Old { get; } = PetFolder.OldPath(root, action, id);

        public string Temp { get; } = PetFolder.SwapTempPath(root, action, id);
    }

    private RgbaImage LoadImage(PetAction action, string name)
    {
        var path = Path.Combine(Folder(action), name);
        if (!File.Exists(path))
        {
            // A save in this process may be between moving the old folder aside and moving the new one in.
            PetFolder.WaitWhileSwapping(Folder(action), SwapWait);
        }
        if (!File.Exists(path))
        {
            throw new PetStoreException(PetStoreError.MissingFrame($"{action.RawValue}/{name}"));
        }
        return RgbaImage.Load(path);
    }

    private void WriteManifest(PetManifest manifest) =>
        PetFolder.WriteAtomically(ManifestPath, PetManifestJson.Encode(manifest),
                                  () => _faults.Before(PetStoreStep.ReplaceManifest));

    private sealed class NoChangeSignal : IChangeSignal
    {
        public static readonly NoChangeSignal Instance = new();

        public void Post()
        {
        }
    }

    private sealed class NoFaults : IPetStoreFaults
    {
        public static readonly NoFaults Instance = new();

        public void Before(PetStoreStep step)
        {
        }

        public bool IsCrash(Exception error) => false;
    }
}

/// <summary>Marks a store handed out under the library lock as a lock holder until disposed (when the lock is
/// released), so a store kept past <see cref="PetLibrary.Writing{T}"/> no longer counts as one.</summary>
internal sealed class LibraryLockHold : IDisposable
{
    private volatile bool _held = true;

    public bool IsHeld => _held;

    public void Dispose() => _held = false;
}

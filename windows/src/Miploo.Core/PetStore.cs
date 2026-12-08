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
/// <remarks>Swift's <c>notify</c> cannot fail. Here <see cref="Post"/> runs after a change is durably written, so the
/// core never lets an exception from it turn that committed change into a failure: <see cref="PetLibrary"/> and
/// <see cref="PetStore"/> catch it and hand it to their <c>signalFailed</c> diagnostic hook (if any) instead.</remarks>
public interface IChangeSignal
{
    void Post();
}

/// <summary>Who may write through a <see cref="PetStore"/>.</summary>
internal enum PetStoreAccess
{
    /// <summary><see cref="PetStore.WithCallerLocking"/>: the caller excludes every other writer of the folder itself.</summary>
    CallerLocking,

    /// <summary>Handed out inside <see cref="PetLibrary.Writing{T}"/> or <see cref="PetLibrary.AddPetIfEmpty"/>:
    /// writes only while that call holds the library lock.</summary>
    LibraryLock,

    /// <summary><see cref="PetLibrary.Store"/>: reads only.</summary>
    ReadOnly,
}

/// <summary>Posts a change signal without ever throwing (see <see cref="IChangeSignal"/>).</summary>
internal static class ChangeSignals
{
    public static void PostSafely(IChangeSignal signal, Action<Exception>? signalFailed)
    {
        try
        {
            signal.Post();
        }
        catch (Exception error)
        {
            try
            {
                signalFailed?.Invoke(error);
            }
            catch (Exception)
            {
                // A failing diagnostic hook must not fail the committed change either.
            }
        }
    }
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

/// <summary>One pet's folder: <c>pet.json</c> and one folder of frames per action.</summary>
/// <remarks>Writes must not race other writers of the same folder (crash recovery under the library lock treats every
/// unclaimed leftover of a save as dead). A store therefore says who may write through it:
/// <list type="bullet">
/// <item><see cref="PetLibrary.Store"/> hands out a read-only store; its write methods throw
/// <see cref="InvalidOperationException"/>.</item>
/// <item><see cref="PetLibrary.Writing{T}"/> and <see cref="PetLibrary.AddPetIfEmpty"/> hand out a store that writes
/// while that call holds the library lock, and throws <see cref="InvalidOperationException"/> when kept and used
/// after it returned.</item>
/// <item><see cref="WithCallerLocking"/> is the explicit opt-in for a folder outside any library, or a caller that
/// excludes every other writer itself.</item>
/// </list>
/// <para>One process per pet folder. Every load runs crash recovery (<see cref="PetRecovery"/>) without any lock,
/// and recovery tells a save in progress from a dead one only by the claims this process keeps in memory. A load in a
/// second process can therefore roll this process's save back or forward in the middle of its folder swap, and a
/// write there treats it as dead. Only one process may use a library root (or a caller-locked folder) at a time;
/// the Windows app enforces that with a named mutex keyed by the root (see the <see cref="PetLibrary"/>
/// remarks).</para>
/// <para>Threads. A store holds no mutable state of its own, and its in-process claims are thread-safe: loads may run
/// on any thread, at the same time as each other and as a save in this process. Writes run one at a time per pet
/// folder: a library store writes on the thread running the <see cref="PetLibrary.Writing{T}"/> or
/// <see cref="PetLibrary.AddPetIfEmpty"/> body, not on another thread it hands the store to. Every load and write
/// blocks on disk; a load can also wait up to 2 s for a save in this process to move an action folder back in, and a
/// write up to 1.91 s per file operation on the Windows retry pauses. Keep them off the UI thread.
/// <see cref="Fingerprint"/> only reads <c>pet.json</c>; <see cref="PostChanged"/> runs the signal on the calling
/// thread.</para>
/// <para>Errors. File-system errors from writes come through unwrapped: <see cref="IOException"/> and
/// <see cref="UnauthorizedAccessException"/> (which is not an <see cref="IOException"/>). Loads wrap them: a manifest
/// that cannot be read is <see cref="PetStoreErrorKind.CorruptManifest"/>, an image that cannot be read is
/// <see cref="ImageErrorKind.Unreadable"/>. No <c>JsonException</c> escapes (it becomes
/// <see cref="PetStoreErrorKind.CorruptManifest"/>). Callers should catch <see cref="Exception"/>.</para></remarks>
public sealed class PetStore
{
    /// <summary>Every stored action keeps at least this many visible frames; one frame is not an animation.</summary>
    public const int MinimumKeptFrames = 2;

    internal const string ManifestName = "pet.json";
    private const string SourceName = "source.png";

    /// <summary>How long a reader waits for a save in this process to move an action folder back in.</summary>
    private static readonly TimeSpan SwapWait = TimeSpan.FromSeconds(2);

    private readonly IChangeSignal _changeSignal;
    private readonly Action<Exception>? _signalFailed;
    private readonly IPetStoreFaults _faults;
    private readonly PetStoreAccess _access;
    private readonly LibraryLockHold? _lockHold;

    /// <summary>The store for <paramref name="access"/>. With <see cref="PetStoreAccess.LibraryLock"/>, writes run
    /// only while <paramref name="lockHold"/> is held (<see cref="PetLibrary.Writing{T}"/>); while it is, its writers
    /// treat every unclaimed leftover of a save as dead, whatever its date (<see cref="PetRecovery.Recover"/>).</summary>
    internal PetStore(string root, PetStoreAccess access, IChangeSignal? changeSignal,
                      IPetStoreFaults? faults = null, LibraryLockHold? lockHold = null,
                      Action<Exception>? signalFailed = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        if (access == PetStoreAccess.LibraryLock && lockHold is null)
        {
            throw new ArgumentNullException(nameof(lockHold), "A library-lock store needs the lock hold.");
        }
        Root = root;
        _access = access;
        _changeSignal = changeSignal ?? NoChangeSignal.Instance;
        _signalFailed = signalFailed;
        _faults = faults ?? NoFaults.Instance;
        _lockHold = lockHold;
    }

    /// <summary>A store that writes without the library lock: only for a folder outside any <see cref="PetLibrary"/>,
    /// or a caller that excludes every other writer of the folder itself. Pets of a library are written through
    /// <see cref="PetLibrary.Writing{T}"/> instead.</summary>
    /// <param name="root">The pet folder.</param>
    /// <param name="changeSignal">Posted by <see cref="PostChanged"/>; null posts nothing.</param>
    /// <param name="signalFailed">Receives an exception thrown by <paramref name="changeSignal"/>, which
    /// <see cref="PostChanged"/> never rethrows; null ignores it.</param>
    /// <exception cref="ArgumentException"><paramref name="root"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is null.</exception>
    public static PetStore WithCallerLocking(string root, IChangeSignal? changeSignal = null,
                                             Action<Exception>? signalFailed = null) =>
        new(root, PetStoreAccess.CallerLocking, changeSignal, signalFailed: signalFailed);

    /// <summary><see cref="WithCallerLocking(string, IChangeSignal?, Action{Exception}?)"/> with injected faults (tests).</summary>
    internal static PetStore WithCallerLocking(string root, IChangeSignal? changeSignal, IPetStoreFaults? faults) =>
        new(root, PetStoreAccess.CallerLocking, changeSignal, faults);

    public string Root { get; }

    /// <summary>True for a store from <see cref="PetLibrary.Store"/>, and for one from
    /// <see cref="PetLibrary.Writing{T}"/> or <see cref="PetLibrary.AddPetIfEmpty"/> once that call returned: its
    /// write methods throw <see cref="InvalidOperationException"/>.</summary>
    public bool IsReadOnly => _access switch
    {
        PetStoreAccess.ReadOnly => true,
        PetStoreAccess.LibraryLock => !WriterHoldsLock,
        _ => false,
    };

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
    /// <exception cref="PetStoreException"><c>CorruptManifest</c> when it cannot be read (the file-system error is the
    /// inner exception) or decoded.</exception>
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
    /// <exception cref="PetStoreException"><c>TooFewFrames</c>, before anything is written.</exception>
    /// <exception cref="ImageError"><c>Unwritable</c>: an image cannot be encoded as PNG.</exception>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">The store is read-only (<see cref="IsReadOnly"/>).</exception>
    /// <exception cref="IOException">An interrupted earlier save could not be repaired yet ("try again"), or a file
    /// write, flush, move or delete failed (disk full, a sharing violation that outlasted the retries).</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the folder or a file in it was denied (also a
    /// read-only <c>pet.json</c>).</exception>
    public void SaveAction(PetAction action, RgbaImage source, IReadOnlyList<RgbaImage> frames,
                           IReadOnlyCollection<int> excluded, double scale, int? frameCountHint)
    {
        EnsureWritable();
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
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static EncodedFrames Encode(RgbaImage source, IReadOnlyList<RgbaImage> frames)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(frames);
        return new EncodedFrames(source.PngData(), frames.Select(frame => frame.PngData()).ToArray());
    }

    /// <summary><see cref="SaveAction(PetAction, RgbaImage, IReadOnlyList{RgbaImage}, IReadOnlyCollection{int}, double, int?)"/>
    /// with frames already encoded: writes the bytes, swaps the folder in and updates the manifest.</summary>
    /// <exception cref="PetStoreException"><c>TooFewFrames</c>, before anything is written.</exception>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">The store is read-only (<see cref="IsReadOnly"/>).</exception>
    /// <exception cref="IOException">An interrupted earlier save could not be repaired yet ("try again"), or a file
    /// write, flush, move or delete failed (disk full, a sharing violation that outlasted the retries).</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the folder or a file in it was denied (also a
    /// read-only <c>pet.json</c>).</exception>
    public void SaveAction(PetAction action, EncodedFrames encoded, IReadOnlyCollection<int> excluded, double scale,
                           int? frameCountHint)
    {
        EnsureWritable();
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
    /// <exception cref="PetStoreException"><c>CorruptManifest</c>: <c>pet.json</c> cannot be read or decoded.</exception>
    /// <exception cref="InvalidOperationException">The store is read-only (<see cref="IsReadOnly"/>).</exception>
    /// <exception cref="IOException">An interrupted earlier save could not be repaired yet ("try again"), or a file
    /// write, flush, move or delete failed (disk full, a sharing violation that outlasted the retries).</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the folder or a file in it was denied (also a
    /// read-only <c>pet.json</c>).</exception>
    public void SetScale(double scale, PetAction action)
    {
        EnsureWritable();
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
    /// <exception cref="PetStoreException"><c>TooFewFrames</c>, before anything is written; <c>CorruptManifest</c>:
    /// <c>pet.json</c> cannot be read or decoded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="excluded"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The store is read-only (<see cref="IsReadOnly"/>).</exception>
    /// <exception cref="IOException">An interrupted earlier save could not be repaired yet ("try again"), or a file
    /// write, flush, move or delete failed (disk full, a sharing violation that outlasted the retries).</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the folder or a file in it was denied (also a
    /// read-only <c>pet.json</c>).</exception>
    public void SetExcludedFrames(IReadOnlyCollection<int> excluded, PetAction action)
    {
        EnsureWritable();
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
    /// <exception cref="PetStoreException"><c>CorruptManifest</c>: <c>pet.json</c> cannot be read or decoded;
    /// <c>MissingFrame</c>: the manifest lists a frame whose file is gone.</exception>
    /// <exception cref="ImageError"><c>Unreadable</c>: a frame file cannot be read (the file-system error is the
    /// inner exception) or decoded.</exception>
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
    /// <exception cref="PetStoreException"><c>CorruptManifest</c>: <c>pet.json</c> cannot be read or decoded;
    /// <c>MissingFrame</c>: the manifest lists a frame whose file is gone.</exception>
    /// <exception cref="ImageError"><c>Unreadable</c>: a frame file cannot be read (the file-system error is the
    /// inner exception) or decoded.</exception>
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
    /// <exception cref="PetStoreException"><c>CorruptManifest</c>: <c>pet.json</c> cannot be read or decoded;
    /// <c>MissingFrame</c>: the manifest lists a frame whose file is gone.</exception>
    /// <exception cref="ImageError"><c>Unreadable</c>: a frame file cannot be read (the file-system error is the
    /// inner exception) or decoded.</exception>
    public IReadOnlyList<RgbaImage> LoadAllFrames(PetAction action)
    {
        if (!LoadManifest().Actions.TryGetValue(action.RawValue, out var entry))
        {
            return [];
        }
        return FrameIndices(entry).Select(index => LoadImage(action, FrameName(index))).ToList();
    }

    /// <summary>The row crop or sheet the action was cut from (<c>source.png</c>).</summary>
    /// <exception cref="PetStoreException"><c>MissingFrame</c>: <c>source.png</c> is missing (also for an action that
    /// was never saved).</exception>
    /// <exception cref="ImageError"><c>Unreadable</c>: it cannot be read or decoded.</exception>
    public RgbaImage LoadSource(PetAction action)
    {
        Recover();
        return LoadImage(action, SourceName);
    }

    /// <summary>Reads the manifest first, so a corrupt manifest throws before anything is deleted. The folder is
    /// renamed aside in one step and then deleted, so a file held open on Windows cannot leave half an action.
    /// Set-aside <c>-old-</c> folders of this action are retired too, so none can be restored afterwards.</summary>
    /// <exception cref="PetStoreException"><c>CorruptManifest</c>: <c>pet.json</c> cannot be read or decoded
    /// (nothing is deleted).</exception>
    /// <exception cref="InvalidOperationException">The store is read-only (<see cref="IsReadOnly"/>).</exception>
    /// <exception cref="IOException">An interrupted earlier save could not be repaired yet ("try again"), or a file
    /// write, flush, move or delete failed (disk full, a sharing violation that outlasted the retries).</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the folder or a file in it was denied (also a
    /// read-only <c>pet.json</c>).</exception>
    public void RemoveAction(PetAction action)
    {
        EnsureWritable();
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
    /// Saves never post on their own: the caller posts once after a batch of writes. Never throws: the writes are
    /// already on disk, so an exception from the signal goes to the <c>signalFailed</c> hook instead.</summary>
    public void PostChanged() => ChangeSignals.PostSafely(_changeSignal, _signalFailed);

    private static string FrameName(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"frame-{index:00}.png");

    private static IEnumerable<int> FrameIndices(ActionManifest entry) => Enumerable.Range(0, Math.Max(0, entry.FrameCount));

    private string Folder(PetAction action) => Path.Combine(Root, action.RawValue);

    private void Recover() => PetRecovery.Recover(Root, DateTime.UtcNow);

    /// <summary>True while this store's caller holds the library lock (see the constructor).</summary>
    private bool WriterHoldsLock => _lockHold is { IsHeld: true };

    /// <summary>Refuses a write that would not hold the library lock (see the class remarks).</summary>
    /// <exception cref="InvalidOperationException">A read-only store, or a library store kept past its call.</exception>
    private void EnsureWritable()
    {
        switch (_access)
        {
            case PetStoreAccess.ReadOnly:
                throw new InvalidOperationException(
                    $"The pet store for {Root} came from PetLibrary.Store and is read-only; write through PetLibrary.Writing so the write holds the library lock.");
            case PetStoreAccess.LibraryLock when !WriterHoldsLock:
                throw new InvalidOperationException(
                    $"The pet store for {Root} came from PetLibrary.Writing or AddPetIfEmpty and was used after that call returned, without the library lock; write inside the call.");
        }
    }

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

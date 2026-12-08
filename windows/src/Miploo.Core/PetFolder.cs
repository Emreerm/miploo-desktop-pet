using System.Collections.Concurrent;

namespace Miploo.Core;

/// <summary>The file mechanics of a pet folder that Swift gets from Foundation: hidden names, durable and atomic
/// writes, claims on paths in use, and small best-effort move/delete helpers. The save protocol is in
/// <see cref="PetStore"/>, its crash recovery in <see cref="PetRecovery"/>.</summary>
/// <remarks>One save uses one GUID <c>g</c> for all its hidden entries, which is what ties them together:
/// staging <c>.&lt;action&gt;-g</c>, the new manifest <c>.pet.json-&lt;action&gt;-g.tmp</c> and the set-aside
/// <c>.&lt;action&gt;-old-g</c>. A folder is only ever deleted under a <c>.&lt;action&gt;-removed-&lt;guid&gt;</c>
/// name it was first renamed to in one step, so a folder that cannot be deleted completely never keeps a name
/// recovery would restore.</remarks>
internal static class PetFolder
{
    internal const string OldMarker = "old-";
    internal const string RemovedMarker = "removed-";
    internal const string TempSuffix = ".tmp";
    internal const string TempPrefix = "." + PetStore.ManifestName + "-";

    /// <summary>Hidden folders and temp files that an operation of this process is using right now; recovery
    /// never touches them. Full paths.</summary>
    private static readonly ConcurrentDictionary<string, byte> InFlight = new(PathComparer);

    /// <summary>Action folders (full paths) between "moved aside" and "new one moved in" in this process.</summary>
    private static readonly ConcurrentDictionary<string, byte> Swapping = new(PathComparer);

    /// <summary>Later and later offsets tried when the file system would give a rewritten manifest the same
    /// time as the one it replaces: 100 ns (NTFS, APFS), 1 µs, 1 ms, 1 s, 2 s (FAT).</summary>
    private static readonly TimeSpan[] TimeBumps =
    [
        TimeSpan.FromTicks(1), TimeSpan.FromMicroseconds(1), TimeSpan.FromMilliseconds(1),
        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2),
    ];

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal static string StagingPath(string root, PetAction action, Guid swap) =>
        Path.Combine(root, $".{action.RawValue}-{swap:D}");

    internal static string OldPath(string root, PetAction action, Guid swap) =>
        Path.Combine(root, $".{action.RawValue}-{OldMarker}{swap:D}");

    internal static string SwapTempPath(string root, PetAction action, Guid swap) =>
        Path.Combine(root, $"{TempPrefix}{action.RawValue}-{swap:D}{TempSuffix}");

    internal static string RemovedPath(string root, PetAction action) =>
        Path.Combine(root, $".{action.RawValue}-{RemovedMarker}{Guid.NewGuid():D}");

    /// <summary>Marks <paramref name="path"/> as in use by this process until the result is disposed.</summary>
    internal static IDisposable Claim(string path) => Register(InFlight, path);

    internal static bool IsClaimed(string path) => InFlight.ContainsKey(Path.GetFullPath(path));

    /// <summary>Marks the action folder as briefly missing because this process is swapping it.</summary>
    internal static IDisposable MarkSwapping(string actionFolder) => Register(Swapping, actionFolder);

    /// <summary>Waits (polling) while this process is swapping <paramref name="actionFolder"/>, at most
    /// <paramref name="timeout"/>. True when a swap was waited for.</summary>
    internal static bool WaitWhileSwapping(string actionFolder, TimeSpan timeout)
    {
        var full = Path.GetFullPath(actionFolder);
        if (!Swapping.ContainsKey(full))
        {
            return false;
        }
        var deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (Swapping.ContainsKey(full) && Environment.TickCount64 < deadline)
        {
            Thread.Sleep(5);
        }
        return true;
    }

    /// <summary>Creates <paramref name="path"/> (it must not exist), writes it and flushes it to disk before
    /// closing it.</summary>
    internal static void WriteDurably(string path, ReadOnlySpan<byte> bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>Durable atomic replace of <paramref name="path"/>: a new temp file in the same folder, written,
    /// flushed and closed, dated after the replaced file (<see cref="MakeLaterThanCurrent"/>), then moved over the
    /// target. On failure the temp file is removed and the target is untouched.</summary>
    internal static void WriteAtomically(string path, ReadOnlySpan<byte> bytes, Action beforeReplace)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? throw new ArgumentException("no folder", nameof(path));
        var temp = Path.Combine(folder, $".{Path.GetFileName(path)}-{Guid.NewGuid():D}{TempSuffix}");
        using var claim = Claim(temp);
        try
        {
            WriteDurably(temp, bytes);
            MakeLaterThanCurrent(temp, path);
            beforeReplace();
            IoErrors.Retrying(() => File.Move(temp, path, overwrite: true));
        }
        catch
        {
            TryDeleteFile(temp, retry: true);
            throw;
        }
    }

    /// <summary>Gives <paramref name="temp"/> a modification time later than <paramref name="target"/>'s (when the
    /// target exists), so replacing the target always changes <see cref="PetFingerprint"/>.</summary>
    /// <exception cref="IOException">No later time could be set: the rewrite would be invisible to fingerprints.</exception>
    internal static void MakeLaterThanCurrent(string temp, string target)
    {
        if (File.Exists(target))
        {
            MakeLaterThan(temp, File.GetLastWriteTimeUtc(target), File.SetLastWriteTimeUtc);
        }
    }

    /// <summary><see cref="MakeLaterThanCurrent"/> with the time setter injectable (tests).</summary>
    internal static void MakeLaterThan(string path, DateTime replaced, Action<string, DateTime> setTime)
    {
        if (File.GetLastWriteTimeUtc(path) > replaced)
        {
            return;
        }
        foreach (var bump in TimeBumps)
        {
            setTime(path, replaced + bump);
            if (File.GetLastWriteTimeUtc(path) > replaced)
            {
                return;
            }
        }
        throw new IOException($"could not date {path} after the file it replaces ({replaced:O})");
    }

    /// <summary>All bytes of a file, opened so that a writer can still replace or delete it meanwhile.</summary>
    internal static byte[] ReadShared(string path)
    {
        using var stream = OpenShared(path);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>Opens a file for reading with every sharing flag a writer needs: on Windows a file open without
    /// <see cref="FileShare.Delete"/> blocks renaming or deleting it, and also renaming its folder, so a read made
    /// this way never makes a save's folder swap fail (final review M5). Every read of a pet's manifest, index or
    /// image goes through here.</summary>
    internal static FileStream OpenShared(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>Renames a folder that is no longer wanted to a <c>-removed-</c> name, then deletes it. Best effort:
    /// false when even the rename failed (the folder keeps its name). A failed delete leaves a <c>-removed-</c>
    /// folder, which is only ever deleted later.</summary>
    internal static bool TryRetire(string root, PetAction action, string folder, bool retry)
    {
        var removed = RemovedPath(root, action);
        using var claim = Claim(removed);
        if (!TryMoveDirectory(folder, removed, retry))
        {
            return false;
        }
        TryDeleteDirectory(removed, retry);
        return true;
    }

    internal static bool TryMoveDirectory(string source, string destination, bool retry) =>
        Try(() => Directory.Move(source, destination), retry);

    internal static bool TryMoveFile(string source, string destination, bool retry) =>
        Try(() => File.Move(source, destination, overwrite: true), retry);

    internal static bool TryDeleteDirectory(string path, bool retry) =>
        Try(() =>
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }, retry);

    internal static bool TryDeleteFile(string path, bool retry) => Try(() => File.Delete(path), retry);

    private static bool Try(Action operation, bool retry)
    {
        try
        {
            if (retry)
            {
                IoErrors.Retrying(operation);
            }
            else
            {
                operation();
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static IDisposable Register(ConcurrentDictionary<string, byte> set, string path)
    {
        var full = Path.GetFullPath(path);
        set[full] = 0;
        return new Release(set, full);
    }

    private sealed class Release(ConcurrentDictionary<string, byte> set, string path) : IDisposable
    {
        public void Dispose() => set.TryRemove(path, out _);
    }
}

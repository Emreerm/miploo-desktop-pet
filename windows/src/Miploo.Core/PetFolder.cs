using System.Collections.Concurrent;

namespace Miploo.Core;

/// <summary>The file mechanics of a pet folder that Swift gets from Foundation: the atomic manifest write, the
/// hidden names of staging and set-aside folders, and the recovery of a folder swap that a crash interrupted.
/// Windows has no atomic directory replace, so a save moves the current action folder aside, moves the staging
/// folder in and deletes the old one; <see cref="Recover"/> repairs whatever a crash left between those steps.</summary>
internal static class PetFolder
{
    private const string OldMarker = "old-";
    private const string RemovedMarker = "removed-";
    private const string TempSuffix = ".tmp";

    /// <summary>Hidden folders and temp files that an operation of this process is using right now; recovery
    /// never touches them. Paths are full paths.</summary>
    private static readonly ConcurrentDictionary<string, byte> InFlight = new(
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    /// <summary>Later and later offsets tried when the file system would give a rewritten manifest the same
    /// time as the one it replaces: 100 ns (NTFS, APFS), 1 µs, 1 ms, 1 s, 2 s (FAT).</summary>
    private static readonly TimeSpan[] TimeBumps =
    [
        TimeSpan.FromTicks(1), TimeSpan.FromMicroseconds(1), TimeSpan.FromMilliseconds(1),
        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2),
    ];

    private enum LeftoverKind
    {
        Staging,
        Old,
        Removed,
        TempFile,
    }

    /// <summary><c>.&lt;action&gt;-&lt;guid&gt;</c>: a save writes the new frames here before swapping them in.</summary>
    internal static string StagingName(PetAction action) => $".{action.RawValue}-{Guid.NewGuid():D}";

    /// <summary><c>.&lt;action&gt;-old-&lt;guid&gt;</c>: the previous action folder while the new one moves in.</summary>
    internal static string OldName(PetAction action) => $".{action.RawValue}-{OldMarker}{Guid.NewGuid():D}";

    /// <summary><c>.&lt;action&gt;-removed-&lt;guid&gt;</c>: a removed action folder, renamed in one step and then
    /// deleted, so a file held open on Windows never leaves a half-deleted action behind.</summary>
    internal static string RemovedName(PetAction action) => $".{action.RawValue}-{RemovedMarker}{Guid.NewGuid():D}";

    /// <summary>Marks <paramref name="path"/> as in use by this process until the result is disposed.</summary>
    internal static IDisposable Claim(string path)
    {
        var full = Path.GetFullPath(path);
        InFlight[full] = 0;
        return new Release(full);
    }

    /// <summary>Repairs an interrupted save in <paramref name="root"/>. Only hidden entries this code names are
    /// considered, and only those not in use by this process and last written before
    /// <paramref name="operationStart"/>:
    /// <list type="number">
    /// <item>an action folder that is missing while exactly one <c>.&lt;action&gt;-old-*</c> folder exists (and it
    /// is stale) gets that folder back: the crash came between moving the old one aside and moving the new one in,
    /// and the manifest still describes the old one;</item>
    /// <item>stale <c>-old-</c> folders of an action whose folder exists are deleted (the swap had finished);</item>
    /// <item>stale staging folders, <c>-removed-</c> folders and manifest temp files are deleted.</item>
    /// </list>
    /// Best effort: never throws; whatever cannot be moved or deleted now is tried again next time.</summary>
    internal static void Recover(string root, DateTime operationStart)
    {
        List<(FileSystemInfo Entry, LeftoverKind Kind, PetAction Action, bool Stale)> leftovers;
        try
        {
            var directory = new DirectoryInfo(root);
            if (!directory.Exists)
            {
                return;
            }
            // No search pattern: Windows wildcard matching has legacy quirks; Classify checks every name exactly.
            leftovers = directory.EnumerateFileSystemInfos()
                .Select(entry => (Entry: entry, Parsed: Classify(entry)))
                .Where(item => item.Parsed is not null)
                .Select(item => (item.Entry, item.Parsed!.Value.Kind, item.Parsed!.Value.Action,
                                 Stale: !InFlight.ContainsKey(item.Entry.FullName)
                                        && item.Entry.LastWriteTimeUtc < operationStart))
                .ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var action in PetAction.AllCases)
        {
            var olds = leftovers.Where(item => item.Kind == LeftoverKind.Old && item.Action == action).ToList();
            var folder = Path.Combine(root, action.RawValue);
            if (olds.Count == 1 && olds[0].Stale && !Path.Exists(folder))
            {
                TryMoveDirectory(olds[0].Entry.FullName, folder);
                continue;
            }
            if (Directory.Exists(folder))
            {
                foreach (var old in olds.Where(item => item.Stale))
                {
                    TryDeleteDirectory(old.Entry.FullName);
                }
            }
        }
        foreach (var item in leftovers.Where(item => item.Stale && item.Kind is LeftoverKind.Staging or LeftoverKind.Removed))
        {
            TryDeleteDirectory(item.Entry.FullName);
        }
        foreach (var item in leftovers.Where(item => item.Stale && item.Kind == LeftoverKind.TempFile))
        {
            TryDeleteFile(item.Entry.FullName);
        }
    }

    /// <summary>Durable atomic replace of <paramref name="path"/>: a new temp file in the same folder, written,
    /// flushed to disk and closed, then moved over the target. The new file's modification time is made later
    /// than the replaced file's (see <see cref="PetFingerprint"/>). On failure the temp file is removed and the
    /// target is untouched.</summary>
    internal static void WriteAtomically(string path, ReadOnlySpan<byte> bytes, Action beforeReplace)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? throw new ArgumentException("no folder", nameof(path));
        var temp = Path.Combine(folder, $".{Path.GetFileName(path)}-{Guid.NewGuid():D}{TempSuffix}");
        using var claim = Claim(temp);
        var previous = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : (DateTime?)null;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (previous is { } replaced)
            {
                MakeLaterThan(temp, replaced);
            }
            beforeReplace();
            IoErrors.Retrying(() => File.Move(temp, path, overwrite: true));
        }
        catch
        {
            TryDeleteFile(temp);
            throw;
        }
    }

    /// <summary>All bytes of a file, opened so that a writer can still replace or delete it meanwhile.</summary>
    internal static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    internal static bool TryMoveDirectory(string source, string destination) =>
        Try(() => IoErrors.Retrying(() => Directory.Move(source, destination)));

    internal static bool TryDeleteDirectory(string path) =>
        Try(() => IoErrors.Retrying(() =>
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }));

    private static bool TryDeleteFile(string path) => Try(() => IoErrors.Retrying(() => File.Delete(path)));

    private static bool Try(Action operation)
    {
        try
        {
            operation();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void MakeLaterThan(string path, DateTime replaced)
    {
        if (File.GetLastWriteTimeUtc(path) > replaced)
        {
            return;
        }
        foreach (var bump in TimeBumps)
        {
            File.SetLastWriteTimeUtc(path, replaced + bump);
            if (File.GetLastWriteTimeUtc(path) > replaced)
            {
                return;
            }
        }
    }

    /// <summary>Which of this code's hidden names <paramref name="entry"/> has, if any. Folders only, except the
    /// manifest temp file (<c>.pet.json-&lt;guid&gt;.tmp</c>).</summary>
    private static (LeftoverKind Kind, PetAction Action)? Classify(FileSystemInfo entry)
    {
        var name = entry.Name;
        if (entry is FileInfo)
        {
            const string tempPrefix = "." + PetStore.ManifestName + "-";
            return name.StartsWith(tempPrefix, StringComparison.Ordinal)
                   && name.EndsWith(TempSuffix, StringComparison.Ordinal)
                   && IsGuid(name[tempPrefix.Length..^TempSuffix.Length])
                ? (LeftoverKind.TempFile, PetAction.Walk)
                : null;
        }
        foreach (var action in PetAction.AllCases)
        {
            var prefix = $".{action.RawValue}-";
            if (!name.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }
            var rest = name[prefix.Length..];
            if (IsGuid(rest))
            {
                return (LeftoverKind.Staging, action);
            }
            if (rest.StartsWith(OldMarker, StringComparison.Ordinal) && IsGuid(rest[OldMarker.Length..]))
            {
                return (LeftoverKind.Old, action);
            }
            if (rest.StartsWith(RemovedMarker, StringComparison.Ordinal) && IsGuid(rest[RemovedMarker.Length..]))
            {
                return (LeftoverKind.Removed, action);
            }
        }
        return null;
    }

    /// <summary>A GUID in the hyphenated form, either case (Swift writes upper case, .NET lower case).</summary>
    private static bool IsGuid(string text) => Guid.TryParseExact(text, "D", out _);

    private sealed class Release(string path) : IDisposable
    {
        public void Dispose() => InFlight.TryRemove(path, out _);
    }
}

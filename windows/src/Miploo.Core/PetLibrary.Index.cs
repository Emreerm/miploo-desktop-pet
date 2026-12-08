namespace Miploo.Core;

/// <summary>The index file, its repair, and the locked update every change goes through.</summary>
public sealed partial class PetLibrary
{
    private enum IndexState
    {
        Missing,
        Valid,

        /// <summary>Decoded, but entries with an unsafe or repeated id were dropped; the original bytes must be kept.</summary>
        Cleaned,

        /// <summary>Read, but does not decode as an index.</summary>
        Corrupt,
    }

    private sealed record IndexRead(IndexState State, List<PetRecord> Records, byte[]? Original = null);

    /// <summary>Runs <paramref name="body"/> on the repaired index under the lock and writes the index when anything
    /// changed. Signals after the lock is released when the index was written, even if <paramref name="body"/> threw
    /// afterwards; a throwing signal is reported to <see cref="SignalFailed"/>, never to the caller.</summary>
    /// <exception cref="InvalidOperationException">This thread already holds the lock (see the class remarks).</exception>
    internal (T Value, IReadOnlyList<PetRecord> Records) WithLockedIndex<T>(Func<List<PetRecord>, T> body)
    {
        var held = t_heldLocks ??= new HashSet<string>(PathComparer);
        if (!held.Add(LockPath))
        {
            throw new InvalidOperationException(
                $"This thread already holds the pet library lock ({LockPath}); a locked call inside another would wait for itself.");
        }
        var wrote = false;
        try
        {
            Directory.CreateDirectory(Root);
            return FileLock.WithExclusiveLock(LockPath, _lockTimeout, () =>
            {
                var records = RepairedIndex(ref wrote);
                var before = records.ToArray();
                var value = body(records);
                if (!records.SequenceEqual(before))
                {
                    WriteIndex(records);
                    wrote = true;
                }
                return (value, (IReadOnlyList<PetRecord>)records.ToArray());
            });
        }
        finally
        {
            held.Remove(LockPath);
            if (wrote)
            {
                PostSignal();
            }
        }
    }

    /// <summary>Posts the change signal; never throws (see <see cref="SignalFailed"/>).</summary>
    private void PostSignal() => ChangeSignals.PostSafely(_signal, SignalFailed);

    /// <summary>The signal given to the stores this library hands out: posts through <see cref="PostSignal"/>, so a
    /// store's <see cref="PetStore.PostChanged"/> reports to <see cref="SignalFailed"/> too.</summary>
    private sealed class GuardedSignal(PetLibrary library) : IChangeSignal
    {
        public void Post() => library.PostSignal();
    }

    /// <summary>Read errors propagate: only bytes that were read and fail to decode count as corrupt. A newer
    /// <c>version</c> throws <c>UnsupportedVersion</c> before anything else looks at the file.</summary>
    private IndexRead ReadIndex()
    {
        if (!Path.Exists(IndexPath))
        {
            return new IndexRead(IndexState.Missing, []);
        }
        byte[] data;
        try
        {
            _faults?.Before(PetLibraryStep.ReadIndex);
            data = PetFolder.ReadShared(IndexPath);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return new IndexRead(IndexState.Missing, []);
        }
        if (PetIndexJson.ProbeVersion(data) is int version && version > CurrentVersion)
        {
            throw new PetLibraryException(PetLibraryError.UnsupportedVersion(version));
        }
        if (PetIndexJson.DecodeRecords(data) is not { } records)
        {
            return new IndexRead(IndexState.Corrupt, []);
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var kept = records.Where(record => IsValidId(record.Id) && seen.Add(record.Id)).ToList();
        return kept.Count == records.Count
            ? new IndexRead(IndexState.Valid, kept)
            : new IndexRead(IndexState.Cleaned, kept, data);
    }

    /// <summary>Durable atomic replace: a new temp file beside the index, written and flushed, then moved over
    /// <c>pets.json</c>. On failure the temp file is removed and the index is untouched.</summary>
    private void WriteIndex(IReadOnlyList<PetRecord> records)
    {
        var data = PetIndexJson.Encode(records, CurrentVersion);
        var temp = Path.Combine(Root, $"{IndexTempPrefix}{Guid.NewGuid():D}");
        try
        {
            PetFolder.WriteDurably(temp, data);
            _faults?.Before(PetLibraryStep.ReplaceIndex);
            IoErrors.Retrying(() => File.Move(temp, IndexPath, overwrite: true));
        }
        catch
        {
            PetFolder.TryDeleteFile(temp, retry: true);
            throw;
        }
    }

    /// <summary>Folders under <c>pets/</c> with a safe id and a manifest, sorted by name. The id is checked before
    /// any path is built from the name.</summary>
    private List<string> FolderIdsWithManifest()
    {
        if (!Directory.Exists(PetsFolder))
        {
            return [];
        }
        return Directory.EnumerateDirectories(PetsFolder).Select(Path.GetFileName)
            .Where(name => IsValidId(name) && HasManifest(FolderOf(name!)))
            .Select(name => name!)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private bool NeedsRepair(IReadOnlyCollection<PetRecord> records)
    {
        var indexed = records.Select(record => record.Id).ToHashSet(StringComparer.Ordinal);
        return FolderIdsWithManifest().Any(id => !indexed.Contains(id));
    }

    /// <summary>Re-reads the index, sets a corrupt one aside and adopts unindexed folders; writes the index when any
    /// of that changed it. Call only under the lock.</summary>
    private List<PetRecord> RepairedIndex(ref bool wrote)
    {
        var index = ReadIndex();
        var records = index.Records;
        var changed = false;
        switch (index.State)
        {
            case IndexState.Cleaned:
                // Copy, then replace: a valid pets.json exists at every moment, and the kept names are on disk
                // before any later step (adoption) can throw.
                KeepCorruptCopy(index.Original!);
                WriteIndex(records);
                wrote = true;
                break;
            case IndexState.Corrupt:
                SetAsideCorruptIndex();
                changed = true;
                break;
        }

        RemoveLeftoversOfDeadWrites();

        var indexed = records.Select(record => record.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in FolderIdsWithManifest().Where(id => !indexed.Contains(id)))
        {
            records.Add(new PetRecord(id, PetName.FirstFree(records.Select(record => record.Name).ToList()), Hidden: false));
            changed = true;
        }

        if (changed)
        {
            WriteIndex(records);
            wrote = true;
        }
        return records;
    }

    /// <summary>Moves an undecodable index aside; it holds no names worth keeping in place.</summary>
    private void SetAsideCorruptIndex()
    {
        var destination = FreeCorruptPath();
        IoErrors.Retrying(() => File.Move(IndexPath, destination, overwrite: false));
    }

    /// <summary>Writes the original index bytes to a new <c>pets.json.corrupt-&lt;ms&gt;</c>, leaving <c>pets.json</c>
    /// in place.</summary>
    private void KeepCorruptCopy(byte[] original) => PetFolder.WriteDurably(FreeCorruptPath(), original);

    /// <summary>A <c>pets.json.corrupt-&lt;epoch ms&gt;[-N]</c> path that does not exist yet. Exclusive create/move
    /// guards the rest.</summary>
    private string FreeCorruptPath()
    {
        var stamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var destination = Path.Combine(Root, $"{CorruptPrefix}{stamp}");
        for (var attempt = 1; Path.Exists(destination); attempt++)
        {
            destination = Path.Combine(Root, $"{CorruptPrefix}{stamp}-{attempt}");
        }
        return destination;
    }

    /// <summary>Port addition. Under the lock no library write is in progress, so every index temp
    /// <c>.pets.json-&lt;guid&gt;</c> and every <c>.adding-&lt;guid&gt;</c> staging folder is what a write that died left
    /// behind; they are deleted (best effort, tried again by the next change). Nothing else is touched.</summary>
    private void RemoveLeftoversOfDeadWrites()
    {
        IEnumerable<FileSystemInfo> entries;
        try
        {
            entries = new DirectoryInfo(Root).EnumerateFileSystemInfos().ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }
        foreach (var entry in entries)
        {
            if (entry is FileInfo && IsGuidAfter(entry.Name, IndexTempPrefix))
            {
                PetFolder.TryDeleteFile(entry.FullName, retry: false);
            }
            else if (entry is DirectoryInfo && IsGuidAfter(entry.Name, AddingPrefix))
            {
                PetFolder.TryDeleteDirectory(entry.FullName, retry: false);
            }
        }
    }

    private static bool IsGuidAfter(string name, string prefix) =>
        name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(name[prefix.Length..], "D", out _);
}

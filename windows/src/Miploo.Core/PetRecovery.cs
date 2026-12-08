namespace Miploo.Core;

/// <summary>Repairs what an interrupted save left in a pet folder (Windows has no atomic directory replace; see
/// <see cref="PetStore"/> for the save protocol).</summary>
/// <remarks>
/// <para>An entry is considered only when it carries one of the hidden names <see cref="PetFolder"/> makes (a known
/// action and a GUID), this process holds no claim on it, and it was created or last written no later than the
/// start of the current operation ("stale"). Within one process the claims make this exact. Across processes it is
/// not: recovery runs on every read without the lock, so it relies on one process per library root, which the app
/// enforces (see the <see cref="PetLibrary"/> remarks).</para>
/// <para>A writer that holds the library lock (<c>unclaimedAreDead</c>) drops the time test: no other save can be
/// in progress, so every unclaimed entry belongs to a save that died. Otherwise a save dated in the future (the clock
/// was set back after the crash) would not stop the writer, and would be rolled forward over its work once the clock
/// passed that date (Task 5 review, N1). Readers keep the time test.</para>
/// <para>A save is tied together by its GUID <c>g</c>. For each stale new-manifest temp
/// <c>.pet.json-&lt;action&gt;-g.tmp</c>:</para>
/// <list type="bullet">
/// <item>its staging folder <c>.&lt;action&gt;-g</c> still exists, or the action folder is missing: the new folder
/// never moved in, so roll BACK: move <c>.&lt;action&gt;-old-g</c> back if the action folder is missing, then
/// delete the temp, then the staging folder (and retire the old folder if it is still there);</item>
/// <item>otherwise the new folder is in place: roll FORWARD: move the temp over <c>pet.json</c>, then retire
/// <c>.&lt;action&gt;-old-g</c>.</item>
/// </list>
/// <para>Then, leaving alone everything of a save that is still unresolved: stale <c>-old-</c> folders whose action
/// folder exists are retired (renamed to <c>-removed-</c>, then deleted); an <c>-old-</c> folder without its temp is
/// never moved back, whatever else exists; stale staging folders, <c>-removed-</c> folders and plain manifest temps
/// are deleted.</para>
/// <para>Each step is tried once, without the Windows retry pauses (recovery also runs on every read). Nothing
/// throws; what fails now is tried again next time.</para>
/// </remarks>
internal static class PetRecovery
{
    private enum Kind
    {
        Staging,
        Old,
        Removed,
        SwapTemp,
        PlainTemp,
    }

    private sealed record Leftover(string Path, Kind Kind, PetAction Action, Guid Swap, bool Stale);

    /// <summary>Runs recovery in <paramref name="root"/>. True when no stale save is left unresolved; a writer must
    /// not go on otherwise, or a later recovery could roll an old save forward over its work.
    /// <paramref name="unclaimedAreDead"/>: the caller holds the library lock, so every unclaimed entry is stale
    /// whatever its date.</summary>
    internal static bool Recover(string root, DateTime operationStart, bool unclaimedAreDead = false)
    {
        var leftovers = Scan(root, operationStart, unclaimedAreDead);
        if (leftovers.Count == 0)
        {
            return true;
        }
        foreach (var temp in leftovers.Where(item => item.Kind == Kind.SwapTemp && item.Stale))
        {
            ResolveSwap(root, temp);
        }

        leftovers = Scan(root, operationStart, unclaimedAreDead);
        var openSwaps = leftovers.Where(item => item.Kind == Kind.SwapTemp).Select(item => item.Swap).ToHashSet();
        foreach (var item in leftovers.Where(item => item.Stale && !openSwaps.Contains(item.Swap)))
        {
            switch (item.Kind)
            {
                case Kind.Old when Directory.Exists(System.IO.Path.Combine(root, item.Action.RawValue)):
                    PetFolder.TryRetire(root, item.Action, item.Path, retry: false);
                    break;
                case Kind.Staging or Kind.Removed:
                    PetFolder.TryDeleteDirectory(item.Path, retry: false);
                    break;
                case Kind.PlainTemp:
                    PetFolder.TryDeleteFile(item.Path, retry: false);
                    break;
            }
        }
        return !leftovers.Any(item => item.Kind == Kind.SwapTemp && item.Stale);
    }

    /// <summary>The stale <c>-old-</c> folders of <paramref name="action"/>, for <c>RemoveAction</c> to retire.</summary>
    internal static IReadOnlyList<string> OldFolders(string root, PetAction action, DateTime operationStart,
                                                     bool unclaimedAreDead = false) =>
        Scan(root, operationStart, unclaimedAreDead).Where(item => item.Kind == Kind.Old && item.Action == action && item.Stale)
            .Select(item => item.Path).ToList();

    private static void ResolveSwap(string root, Leftover temp)
    {
        var staging = PetFolder.StagingPath(root, temp.Action, temp.Swap);
        var old = PetFolder.OldPath(root, temp.Action, temp.Swap);
        var folder = System.IO.Path.Combine(root, temp.Action.RawValue);
        if (PetFolder.IsClaimed(staging) || PetFolder.IsClaimed(old))
        {
            return;
        }
        if (Directory.Exists(staging) || !Directory.Exists(folder))
        {
            if (!Path.Exists(folder) && Directory.Exists(old) && !PetFolder.TryMoveDirectory(old, folder, retry: false))
            {
                return;
            }
            if (!PetFolder.TryDeleteFile(temp.Path, retry: false))
            {
                return;
            }
            PetFolder.TryDeleteDirectory(staging, retry: false);
        }
        else if (!PetFolder.TryMoveFile(temp.Path, System.IO.Path.Combine(root, PetStore.ManifestName), retry: false))
        {
            return;
        }
        if (Directory.Exists(old))
        {
            PetFolder.TryRetire(root, temp.Action, old, retry: false);
        }
    }

    private static List<Leftover> Scan(string root, DateTime operationStart, bool unclaimedAreDead)
    {
        try
        {
            var directory = new DirectoryInfo(root);
            if (!directory.Exists)
            {
                return [];
            }
            // No search pattern: Windows wildcard matching has legacy quirks; Classify checks every name exactly.
            return directory.EnumerateFileSystemInfos()
                .Select(entry => Classify(entry, operationStart, unclaimedAreDead))
                .OfType<Leftover>()
                .ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static Leftover? Classify(FileSystemInfo entry, DateTime operationStart, bool unclaimedAreDead)
    {
        if (ParseName(entry) is not { } parsed)
        {
            return null;
        }
        var touched = entry.CreationTimeUtc < entry.LastWriteTimeUtc ? entry.CreationTimeUtc : entry.LastWriteTimeUtc;
        var stale = !PetFolder.IsClaimed(entry.FullName) && (unclaimedAreDead || touched <= operationStart);
        return new Leftover(entry.FullName, parsed.Kind, parsed.Action, parsed.Swap, stale);
    }

    /// <summary>Which of the hidden names <paramref name="entry"/> has, if any. Folders, except the manifest temps
    /// (<c>.pet.json-&lt;guid&gt;.tmp</c> and <c>.pet.json-&lt;action&gt;-&lt;guid&gt;.tmp</c>).
    /// A plain temp and a <c>-removed-</c> folder get a fresh GUID so they never match a save.</summary>
    private static (Kind Kind, PetAction Action, Guid Swap)? ParseName(FileSystemInfo entry)
    {
        var name = entry.Name;
        if (entry is FileInfo)
        {
            if (!name.StartsWith(PetFolder.TempPrefix, StringComparison.Ordinal)
                || !name.EndsWith(PetFolder.TempSuffix, StringComparison.Ordinal))
            {
                return null;
            }
            var middle = name[PetFolder.TempPrefix.Length..^PetFolder.TempSuffix.Length];
            if (Guid.TryParseExact(middle, "D", out _))
            {
                return (Kind.PlainTemp, PetAction.Walk, Guid.NewGuid());
            }
            foreach (var action in PetAction.AllCases)
            {
                var prefix = action.RawValue + "-";
                if (middle.StartsWith(prefix, StringComparison.Ordinal)
                    && Guid.TryParseExact(middle[prefix.Length..], "D", out var swap))
                {
                    return (Kind.SwapTemp, action, swap);
                }
            }
            return null;
        }
        foreach (var action in PetAction.AllCases)
        {
            var prefix = $".{action.RawValue}-";
            if (!name.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }
            var rest = name[prefix.Length..];
            if (Guid.TryParseExact(rest, "D", out var staging))
            {
                return (Kind.Staging, action, staging);
            }
            if (rest.StartsWith(PetFolder.OldMarker, StringComparison.Ordinal)
                && Guid.TryParseExact(rest[PetFolder.OldMarker.Length..], "D", out var old))
            {
                return (Kind.Old, action, old);
            }
            if (rest.StartsWith(PetFolder.RemovedMarker, StringComparison.Ordinal)
                && Guid.TryParseExact(rest[PetFolder.RemovedMarker.Length..], "D", out _))
            {
                return (Kind.Removed, action, Guid.NewGuid());
            }
        }
        return null;
    }
}

using Miploo.Core;

namespace Miploo.App.Platform;

/// <summary>Where a removed pet's folder goes where there is no Recycle Bin (the development run on the Mac):
/// <c>&lt;data root&gt;/.trash/&lt;name&gt;-&lt;n&gt;</c>, with the first free <c>n</c> from 1. A move within the data root,
/// never a delete; a folder that cannot be moved stays where it was and the move throws (the core then reports
/// <c>TrashFailed</c> and keeps the pet). The library is outside <c>pets/</c>, so the watcher and the library never
/// see it.</summary>
public sealed class TrashFolderRecycleBin : IRecycleBin
{
    public const string FolderName = ".trash";

    /// <summary>More numbers than one data root will ever use; past it the move fails rather than looping.</summary>
    private const int MaximumNumber = 10_000;

    private readonly string _trash;

    public TrashFolderRecycleBin(string dataRoot)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataRoot);
        _trash = Path.Combine(dataRoot, FolderName);
    }

    /// <exception cref="DirectoryNotFoundException"><paramref name="folderPath"/> does not exist.</exception>
    /// <exception cref="IOException">The trash folder cannot be made, or the move failed.</exception>
    /// <exception cref="UnauthorizedAccessException">Access was denied.</exception>
    public void MoveToRecycleBin(string folderPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(folderPath);
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folderPath));
        if (!Directory.Exists(folder))
        {
            // The folder's name only: the full path holds the user name and may reach the log (review p5 I-1).
            throw new DirectoryNotFoundException($"No folder to move to the trash: {Path.GetFileName(folder)}");
        }
        Directory.CreateDirectory(_trash);
        var name = Path.GetFileName(folder);
        for (var number = 1; number <= MaximumNumber; number++)
        {
            var destination = Path.Combine(_trash, $"{name}-{number}");
            if (Path.Exists(destination))
            {
                continue;
            }
            // A move never replaces: one made by someone else in between fails here and the pet stays.
            Directory.Move(folder, destination);
            return;
        }
        throw new IOException($"The trash folder has no free name for {name}.");
    }
}

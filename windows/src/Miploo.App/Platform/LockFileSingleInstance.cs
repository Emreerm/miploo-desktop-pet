namespace Miploo.App.Platform;

/// <summary>The fallback single-instance claim: <c>&lt;root&gt;/.instance.lock</c> opened exclusively and deleted
/// when closed. The operating system releases it when the process ends, crash included. It is a different file
/// from the core's <c>pets.lock</c>, so it never blocks library writes.</summary>
public sealed class LockFileSingleInstance : ISingleInstance
{
    public const string FileName = ".instance.lock";

    public IDisposable? TryAcquire(string dataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataRoot));
        Directory.CreateDirectory(root);
        try
        {
            return new FileStream(Path.Combine(root, FileName), new FileStreamOptions
            {
                Mode = FileMode.OpenOrCreate,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                Options = FileOptions.DeleteOnClose,
            });
        }
        catch (IOException)
        {
            // Sharing violation (Windows) or a held lock (Unix flock): another copy owns this root.
            return null;
        }
    }
}

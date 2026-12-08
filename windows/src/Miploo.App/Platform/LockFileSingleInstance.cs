namespace Miploo.App.Platform;

/// <summary>Claims a library root with <c>&lt;root&gt;/.instance.lock</c> opened exclusively (FileShare.None) and
/// deleted when closed. The lock is on the file itself, so every spelling of the folder (symlink, junction, subst
/// drive, 8.3 name, UNC path) and every logon session meets the same lock, and the operating system drops it when
/// the process ends, crash included. A leftover file from a crash is simply opened again. It is a different file
/// from the core's <c>pets.lock</c>, so it never blocks library writes.</summary>
public sealed class LockFileSingleInstance : ISingleInstance
{
    public const string FileName = ".instance.lock";

    // Windows: ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION (low word of the HRESULT).
    private const int SharingViolation = 32;
    private const int LockViolation = 33;

    // Unix: .NET emulates FileShare.None with flock(LOCK_EX | LOCK_NB) and reports EWOULDBLOCK as the HResult.
    private const int WouldBlockLinux = 11;
    private const int WouldBlockBsd = 35;

    /// <exception cref="IOException">Any failure other than "another holder has the file" (for example the root
    /// is a file, or the disk is full) surfaces instead of being taken for a running copy.</exception>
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
        catch (UnauthorizedAccessException)
        {
            // Windows answers ACCESS_DENIED for a file whose holder is closing it (delete pending).
            return null;
        }
        catch (IOException error) when (IsHeldByAnother(error))
        {
            return null;
        }
    }

    internal static bool IsHeldByAnother(IOException error)
    {
        if (OperatingSystem.IsWindows())
        {
            var code = error.HResult & 0xFFFF;
            return code is SharingViolation or LockViolation;
        }
        return error.HResult == (OperatingSystem.IsLinux() ? WouldBlockLinux : WouldBlockBsd);
    }
}

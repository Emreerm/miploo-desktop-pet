namespace Miploo.Core;

/// <summary>Classifies file errors and retries the short-lived ones Windows produces when an antivirus scanner,
/// the search indexer or another reader briefly holds a file or folder.</summary>
internal static class IoErrors
{
    /// <summary>HRESULT_FROM_WIN32(ERROR_SHARING_VIOLATION).</summary>
    private const int WindowsSharingViolation = unchecked((int)0x80070020);

    /// <summary>HRESULT_FROM_WIN32(ERROR_LOCK_VIOLATION).</summary>
    private const int WindowsLockViolation = unchecked((int)0x80070021);

    /// <summary>On macOS/Linux .NET reports a failed <c>flock(LOCK_NB)</c> with the raw errno as HResult:
    /// EWOULDBLOCK is 35 on Apple/BSD and 11 on Linux.</summary>
    private static readonly int UnixWouldBlock = OperatingSystem.IsLinux() || OperatingSystem.IsAndroid() ? 11 : 35;

    /// <summary>Pauses between attempts of <see cref="Retrying"/>: 5 attempts, about 0.3 s in all.</summary>
    private static readonly int[] RetryDelaysMs = [10, 20, 40, 80, 160];

    /// <summary>True when the file is held open by someone else (a sharing or lock violation): a transient state.</summary>
    internal static bool IsSharingViolation(IOException error)
    {
        if (error is FileNotFoundException or DirectoryNotFoundException or PathTooLongException)
        {
            return false;
        }
        return OperatingSystem.IsWindows()
            ? error.HResult is WindowsSharingViolation or WindowsLockViolation
            : error.HResult == UnixWouldBlock;
    }

    /// <summary>Runs <paramref name="operation"/> (a move or delete) and, on Windows only, retries it a few
    /// times with short pauses while it fails because something holds the file or folder open (sharing
    /// violation, or access denied, which Windows also reports for a folder in use or a delete still pending).
    /// Any other failure, and the last one, propagates.</summary>
    internal static void Retrying(Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                operation();
                return;
            }
            catch (Exception error) when (attempt < RetryDelaysMs.Length && IsTransientOnWindows(error))
            {
                Thread.Sleep(RetryDelaysMs[attempt]);
            }
        }
    }

    private static bool IsTransientOnWindows(Exception error) =>
        OperatingSystem.IsWindows()
        && (error is UnauthorizedAccessException || (error is IOException io && IsSharingViolation(io)));
}

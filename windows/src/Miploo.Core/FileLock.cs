using System.Diagnostics;

namespace Miploo.Core;

/// <summary>Swift <c>FileLockError</c> without the errno payloads (see <see cref="FileLockException.Code"/>).</summary>
public enum FileLockError
{
    /// <summary>The lock file could not be opened or created (missing folder, no permission, a folder in its place).</summary>
    OpenFailed,

    /// <summary>Kept for parity with Swift's <c>lockFailed(errno)</c>. Opening and locking are one call in .NET, so
    /// every failure other than "held by someone else" is reported as <see cref="OpenFailed"/>.</summary>
    LockFailed,

    /// <summary>Another holder kept the lock for longer than the caller was willing to wait.</summary>
    TimedOut,
}

/// <summary>The library's lock file could not be opened or locked; <see cref="Kind"/> says why.</summary>
public sealed class FileLockException : Exception
{
    public FileLockException(FileLockError kind, string path, Exception? innerException = null)
        : base($"File lock {kind}: {path}", innerException)
    {
        Kind = kind;
        Path = path;
    }

    public FileLockError Kind { get; }

    public string Path { get; }

    /// <summary>The OS error behind an <see cref="FileLockError.OpenFailed"/> (the inner exception's HResult), 0 otherwise.</summary>
    public int Code => InnerException?.HResult ?? 0;
}

/// <summary>An exclusive lock on a lock file, shared by every process and thread that opens it.
/// The lock is an open handle that shares nothing (<see cref="FileShare.None"/>): on Windows a sharing-mode lock,
/// on macOS/Linux .NET takes a <c>flock(LOCK_EX)</c> for it. Each call opens its own handle, so two threads of one
/// process also exclude each other.</summary>
internal static class FileLock
{
    /// <summary>How long a caller waits for another holder before giving up with <see cref="FileLockError.TimedOut"/>.</summary>
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Pause between two non-blocking attempts.</summary>
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(20);

    /// <summary>Creates the lock file (not its folder) when missing and holds it exclusively while
    /// <paramref name="body"/> runs; released when the body returns or throws. Never blocks in the kernel: it
    /// tries every 20 ms (measured on a monotonic clock) and throws <see cref="FileLockError.TimedOut"/> once
    /// <paramref name="timeout"/> (default 5 s) has passed without getting the lock; <paramref name="body"/> then
    /// does not run.</summary>
    /// <exception cref="FileLockException">Opening failed or the wait timed out.</exception>
    internal static T WithExclusiveLock<T>(string path, TimeSpan? timeout, Func<T> body)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(body);
        using var handle = Acquire(path, timeout ?? DefaultTimeout);
        return body();
    }

    internal static T WithExclusiveLock<T>(string path, Func<T> body) => WithExclusiveLock(path, null, body);

    internal static void WithExclusiveLock(string path, TimeSpan? timeout, Action body)
    {
        ArgumentNullException.ThrowIfNull(body);
        WithExclusiveLock(path, timeout, () =>
        {
            body();
            return true;
        });
    }

    internal static void WithExclusiveLock(string path, Action body) => WithExclusiveLock(path, null, body);

    private static FileStream Acquire(string path, TimeSpan timeout)
    {
        var limit = timeout > TimeSpan.Zero ? timeout : TimeSpan.Zero;
        var clock = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                                      bufferSize: 1, FileOptions.None);
            }
            catch (IOException error) when (IoErrors.IsSharingViolation(error))
            {
                // Held by someone else: wait and try again.
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException
                                              or NotSupportedException or ArgumentException
                                              or System.Security.SecurityException)
            {
                throw new FileLockException(FileLockError.OpenFailed, path, error);
            }
            var remaining = limit - clock.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new FileLockException(FileLockError.TimedOut, path);
            }
            Thread.Sleep(remaining < RetryInterval ? remaining : RetryInterval);
        }
    }
}

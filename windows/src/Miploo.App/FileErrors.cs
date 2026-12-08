using System.Security;

namespace Miploo.App;

/// <summary>Which exceptions mean "the file system said no" for a file operation on a path the app built itself.</summary>
/// <remarks>The operating system picks the type: the same blocked write is an <see cref="IOException"/> on macOS
/// and an <see cref="UnauthorizedAccessException"/> on Windows (access denied: a folder where a file should be, a
/// read-only file, a file pending deletion, antivirus). <see cref="SecurityException"/> and
/// <see cref="NotSupportedException"/> come from paths the process may not use or cannot express. Programming errors
/// (<see cref="ArgumentException"/>, <see cref="InvalidOperationException"/>) are deliberately not included.</remarks>
public static class FileErrors
{
    public static bool IsFileSystem(Exception error) =>
        error is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException;
}

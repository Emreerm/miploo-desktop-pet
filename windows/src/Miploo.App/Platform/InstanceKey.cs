using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Miploo.App.Platform;

/// <summary>The name one library root is claimed under, so every spelling of a folder gives the same name.</summary>
public static class InstanceKey
{
    public const string MutexPrefix = @"Local\Miploo-";
    private const int DigestLength = 16;

    /// <summary>The full path without trailing separators (a filesystem root keeps its own), upper-cased with
    /// the invariant culture on Windows, where paths are case-insensitive.</summary>
    public static string Normalise(string dataRoot, bool isWindows)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataRoot));
        return isWindows ? full.ToUpper(CultureInfo.InvariantCulture) : full;
    }

    /// <summary><c>Local\Miploo-</c> + the first 16 lowercase hex digits of the SHA-256 of the normalised path
    /// (UTF-8). <c>Local\</c> keeps the name inside the user's logon session.</summary>
    public static string MutexName(string dataRoot, bool isWindows) => MutexNameForNormalised(Normalise(dataRoot, isWindows));

    public static string MutexNameForNormalised(string normalisedRoot)
    {
        ArgumentNullException.ThrowIfNull(normalisedRoot);
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(normalisedRoot));
        return MutexPrefix + Convert.ToHexStringLower(digest)[..DigestLength];
    }
}

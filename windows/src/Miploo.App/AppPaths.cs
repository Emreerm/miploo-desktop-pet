namespace Miploo.App;

/// <summary>Where the app keeps its library and settings.</summary>
public static class AppPaths
{
    public const string FolderName = "Miploo";

    /// <summary>The folder used on systems other than Windows (development only) when no <c>--root</c> is given:
    /// a folder under the system temp directory, never the Mac app's library.</summary>
    public const string DevelopmentFolderName = "Miploo-dev";

    /// <summary>The data root, as a full path: <c>--root</c> when given; on Windows otherwise
    /// <c>%LOCALAPPDATA%\Miploo</c>; elsewhere a folder under the temp directory.</summary>
    /// <param name="environment">Environment variable lookup; the process environment when <c>null</c>.</param>
    /// <exception cref="InvalidOperationException">On Windows without <c>--root</c>, when <c>LOCALAPPDATA</c> is
    /// missing or not an absolute path (the app must not fall back to the working directory).</exception>
    public static string DataRoot(LaunchOptions options, bool isWindows, Func<string, string?>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!string.IsNullOrEmpty(options.Root))
        {
            return Path.GetFullPath(options.Root);
        }
        if (!isWindows)
        {
            return Path.Combine(Path.GetTempPath(), DevelopmentFolderName);
        }
        var localAppData = (environment ?? Environment.GetEnvironmentVariable)("LOCALAPPDATA");
        if (string.IsNullOrEmpty(localAppData) || !Path.IsPathFullyQualified(localAppData))
        {
            throw new InvalidOperationException("LOCALAPPDATA is not set to an absolute path; cannot place the Miploo library.");
        }
        return Path.Combine(localAppData, FolderName);
    }
}

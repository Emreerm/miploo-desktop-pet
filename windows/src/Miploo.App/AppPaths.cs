namespace Miploo.App;

/// <summary>Where the app keeps its library and settings.</summary>
public static class AppPaths
{
    public const string FolderName = "Miploo";

    /// <summary>The folder used on systems other than Windows (development only) when no <c>--root</c> is given:
    /// a folder under the system temp directory, never the Mac app's library.</summary>
    public const string DevelopmentFolderName = "Miploo-dev";

    /// <summary>The packaged copy's data root is <c>%LOCALAPPDATA%\Packages\&lt;family&gt;\LocalState</c>.</summary>
    public const string PackagesFolderName = "Packages";
    public const string LocalStateFolderName = "LocalState";

    /// <summary>The data root, as a full path: <c>--root</c> when given; on Windows otherwise
    /// <c>%LOCALAPPDATA%\Miploo</c>, or for the copy installed from its MSIX package (the Store copy) the package's
    /// own <c>%LOCALAPPDATA%\Packages\&lt;family name&gt;\LocalState</c> (<c>ApplicationData.LocalFolder</c>): a real
    /// folder Explorer shows, kept across updates, removed on uninstall. The plain AppData path is not used there:
    /// Windows 10 1903 and later send a package's new files under AppData to a private copy Explorer does not show,
    /// while its edits to existing files reach the real folder, so a zip copy's library would be half shared. The
    /// zip copy's pets therefore do not appear in the Store copy. Elsewhere a folder under the temp
    /// directory.</summary>
    /// <param name="environment">Environment variable lookup; the process environment when <c>null</c>.</param>
    /// <exception cref="InvalidOperationException">On Windows without <c>--root</c>, when <c>LOCALAPPDATA</c> is
    /// missing or not an absolute path (the app must not fall back to the working directory).</exception>
    /// <param name="package">Whether the app runs from its MSIX package; not packaged when <c>null</c>.</param>
    public static string DataRoot(LaunchOptions options, bool isWindows, Func<string, string?>? environment = null,
                                  Platform.IPackageInfo? package = null)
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
        var localAppData = LocalAppData(environment);
        if (package is { IsPackaged: true, FamilyName: { } family } && IsPlainName(family))
        {
            return Path.Combine(localAppData, PackagesFolderName, family, LocalStateFolderName);
        }
        return Path.Combine(localAppData, FolderName);
    }

    /// <summary>A family name is one folder name: letters, digits, '.', '-' and '_' (the package naming rules); anything
    /// else (an empty name, a separator, "..") is not used as a path.</summary>
    private static bool IsPlainName(string name) =>
        name.Length > 0 && name.Trim('.').Length > 0
        && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    /// <summary>The root the single-instance claim is named after (<see cref="Platform.ISingleInstance"/>): the
    /// <c>--root</c> folder when given, otherwise the unpackaged copy's data root whether this copy is packaged or
    /// not, so the Store copy and a zip copy of the same user never run together.</summary>
    public static string InstanceRoot(LaunchOptions options, bool isWindows, Func<string, string?>? environment = null,
                                      Platform.IPackageInfo? package = null) =>
        DataRoot(options, isWindows, environment, package: null);

    private static string LocalAppData(Func<string, string?>? environment)
    {
        var localAppData = (environment ?? Environment.GetEnvironmentVariable)("LOCALAPPDATA");
        if (string.IsNullOrEmpty(localAppData) || !Path.IsPathFullyQualified(localAppData))
        {
            throw new InvalidOperationException("LOCALAPPDATA is not set to an absolute path; cannot place the Miploo library.");
        }
        return localAppData;
    }
}

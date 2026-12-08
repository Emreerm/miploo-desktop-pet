namespace Miploo.App.Platform;

public static class PlatformFactory
{
    /// <summary>The Windows platform on Windows, the fallback elsewhere.</summary>
    /// <param name="windowMode">Click-through mode for pet windows (Windows only).</param>
    /// <param name="log">Diagnostic log for platform facts found while running.</param>
    public static IPlatform Create(WindowMode windowMode, AppLog log) =>
        OperatingSystem.IsWindows() ? new Windows.WindowsPlatform(windowMode, log) : new FallbackPlatform(log);
}

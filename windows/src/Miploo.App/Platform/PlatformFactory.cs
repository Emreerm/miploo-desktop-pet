namespace Miploo.App.Platform;

public static class PlatformFactory
{
    /// <summary>The Windows platform on Windows, the fallback elsewhere.</summary>
    public static IPlatform Create() =>
        OperatingSystem.IsWindows() ? new Windows.WindowsPlatform() : new FallbackPlatform();
}

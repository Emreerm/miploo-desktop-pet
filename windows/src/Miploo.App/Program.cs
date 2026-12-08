using Avalonia;
using Avalonia.Controls;
using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App;

public static class Program
{
    /// <summary>Exit code when the data root cannot be determined.</summary>
    private const int NoDataRoot = 1;

    [STAThread]
    public static int Main(string[] args)
    {
        var options = LaunchOptions.Parse(args);
        var platform = PlatformFactory.Create();

        L10n.SetSystemLanguages(platform.PreferredUiLanguages);
        if (options.Language is { } language)
        {
            L10n.SetLanguage(language);
        }

        string dataRoot;
        try
        {
            dataRoot = AppPaths.DataRoot(options, OperatingSystem.IsWindows());
        }
        catch (InvalidOperationException)
        {
            return NoDataRoot;
        }

        // One process per library, claimed before anything touches the library. A second copy quits at once.
        using var claim = platform.SingleInstance.TryAcquire(dataRoot);
        if (claim is null)
        {
            return 0;
        }

        var context = new LaunchContext(options, dataRoot, platform);
        return BuildAvaloniaApp(context).StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    /// <summary>The Avalonia setup. The parameterless overload exists for the designer.</summary>
    public static AppBuilder BuildAvaloniaApp(LaunchContext context) =>
        AppBuilder.Configure(() => new App(context))
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { ShowInDock = false });

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { ShowInDock = false });
}

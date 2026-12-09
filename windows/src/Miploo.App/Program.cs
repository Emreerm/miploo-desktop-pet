using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App;

public static class Program
{
    /// <summary>Exit code when the data root cannot be determined.</summary>
    private const int NoDataRoot = 1;

    /// <summary>Exit code when the data root cannot be claimed for a reason other than another running copy.</summary>
    private const int ClaimFailed = 2;

    /// <summary>Pinned rendering order (the Avalonia 12.2.1 default, written out so an Avalonia update cannot change
    /// it unnoticed): GPU through ANGLE/Direct3D 11, else software.</summary>
    public static readonly IReadOnlyList<Win32RenderingMode> RenderingModes =
        [Win32RenderingMode.AngleEgl, Win32RenderingMode.Software];

    /// <summary>Pinned composition order (also the 12.2.1 default): WinUI composition, then DirectComposition (both
    /// give per-pixel transparency without a redirection bitmap), then the redirection surface (blur-behind
    /// transparency; also what software rendering uses).</summary>
    public static readonly IReadOnlyList<Win32CompositionMode> CompositionModes =
        [Win32CompositionMode.WinUIComposition, Win32CompositionMode.DirectComposition, Win32CompositionMode.RedirectionSurface];

    [STAThread]
    public static int Main(string[] args)
    {
        var options = LaunchOptions.Parse(args);
        if (Shell.BubbleDump.Run(options, Console.Out, Console.Error) is { } dumped)
        {
            // Development: no window, no library, no single-instance claim; a malformed dump never starts the app.
            return dumped;
        }
        if (options.UsageError is { } usage)
        {
            Console.Error.WriteLine(usage);
            return LaunchOptions.UsageExitCode;
        }
        var log = new AppLog();
        var platform = PlatformFactory.Create(options.WindowMode ?? WindowMode.Auto, log);

        L10n.SetSystemLanguages(platform.PreferredUiLanguages);
        if (options.Language is { } language)
        {
            L10n.SetLanguage(language);
        }

        string dataRoot;
        string instanceRoot;
        try
        {
            dataRoot = AppPaths.DataRoot(options, OperatingSystem.IsWindows(), package: platform.Package);
            instanceRoot = AppPaths.InstanceRoot(options, OperatingSystem.IsWindows(), package: platform.Package);
        }
        catch (InvalidOperationException)
        {
            return NoDataRoot;
        }

        // One process per library, claimed before anything touches the library, and one per user for the packaged
        // and the unpackaged copy together (the shared instance root). A second copy quits at once.
        // Released by this `using` on this thread when the app ends.
        IDisposable? claim;
        try
        {
            claim = platform.SingleInstance.TryAcquire(dataRoot, instanceRoot);
        }
        catch (Exception error) when (FileErrors.IsFileSystem(error))
        {
            return ClaimFailed;
        }
        using (claim)
        {
            if (claim is null)
            {
                return 0;
            }

            log.Start(dataRoot);
            log.Write(string.Create(CultureInfo.InvariantCulture,
                $"start: Miploo {typeof(Program).Assembly.GetName().Version}; .NET {Environment.Version}; " +
                $"os={System.Runtime.InteropServices.RuntimeInformation.OSDescription}; root={dataRoot}; " +
                $"window mode={options.WindowMode ?? WindowMode.Auto}"));

            var context = new LaunchContext(options, dataRoot, platform, log);
            var exitCode = BuildAvaloniaApp(context).StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
            log.Write(string.Create(CultureInfo.InvariantCulture, $"exit: code {exitCode}"));
            return exitCode;
        }
    }

    /// <summary>The Avalonia setup. The parameterless overload exists for the designer.</summary>
    public static AppBuilder BuildAvaloniaApp(LaunchContext context) => Configure(AppBuilder.Configure(() => new App(context)));

    public static AppBuilder BuildAvaloniaApp() => Configure(AppBuilder.Configure<App>());

    private static AppBuilder Configure(AppBuilder builder) =>
        builder
            .UsePlatformDetect()
            .With(new Win32PlatformOptions { RenderingMode = RenderingModes, CompositionMode = CompositionModes })
            .With(new MacOSPlatformOptions { ShowInDock = false });
}

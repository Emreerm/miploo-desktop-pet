using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.App.Views;
using Miploo.Core;

namespace Miploo.App;

/// <summary>The app has no main window: it lives in the tray until "Quit Miploo".</summary>
public sealed class App : Application
{
    private readonly LaunchContext? _context;

    /// <summary>For the XAML loader and designer only; the running app passes its context.</summary>
    public App()
    {
    }

    public App(LaunchContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        TrayView? trayView = null;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var tray = CreateTrayIcon();
            TrayIcon.SetIcons(this, [tray]);
            trayView = new TrayView(tray, escapeAccessKeys: !OperatingSystem.IsMacOS());
            // Until the pets' runtime has the settings open: Quit only. The full menu then replaces it.
            trayView.Show([TrayMenuItem.Item(L10n.String(L10n.Key.Quit), TrayCommand.Quit.Instance)], _ => desktop.Shutdown());
        }
        if (_context is { } context && context.Platform.DescribeGraphics() is { Length: > 0 } graphics)
        {
            context.Log.Write("graphics: " + graphics);
        }
        if (_context is { } running && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            // The library is opened only here, after Program claimed the data root.
            Views.PetRuntime.Start(running, lifetime, trayView);
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>The paw by the clock. A right click opens the menu; Avalonia 12 gives a left click no way to open it
    /// (see <see cref="TrayView"/>).</summary>
    private static TrayIcon CreateTrayIcon()
    {
        var tray = new TrayIcon
        {
            Icon = PawIcon.Create(),
            ToolTipText = "Miploo",
            Menu = new NativeMenu(),
            IsVisible = true,
        };
        // macOS menu bar: draw the paw from its alpha only, in the menu bar's own colour.
        MacOSProperties.SetIsTemplateIcon(tray, true);
        return tray;
    }

    /// <summary>The data root and platform the app was started with. The library itself is opened by later
    /// parts of the app, always after the single-instance claim on <see cref="DataRoot"/>.</summary>
    public string? DataRoot => _context?.DataRoot;

    public IPlatform? Platform => _context?.Platform;
}

/// <summary>What <see cref="Program"/> decided before Avalonia started.</summary>
public sealed record LaunchContext(LaunchOptions Options, string DataRoot, IPlatform Platform, AppLog Log);

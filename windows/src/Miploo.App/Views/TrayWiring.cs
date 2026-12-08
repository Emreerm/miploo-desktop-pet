using Avalonia.Threading;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Views;

/// <summary>The running app's tray menu: the commands, the menu built from the real state, and what rebuilds it
/// (a settings change, a library change seen by its own <see cref="LibraryWatcher"/>, a start-entry or pet toggle).
/// Created on the UI thread once the settings store is open; disposed when the app stops.</summary>
internal sealed class TrayWiring : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly TrayCommands _commands;
    private readonly TrayMenuRefresh _refresh;
    private readonly LibraryWatcher? _watcher;

    private TrayWiring(LaunchContext context, PetLibrary library, SettingsStore settings, TrayView view, Action quit)
    {
        _settings = settings;
        var ui = new DispatcherUiThread();
        var platform = context.Platform;
        void Warn(string line) => context.Log.Write(line);
        var feedback = new CopyFeedback(new DispatcherScheduler(), view.ShowCheck);
        _commands = new TrayCommands(settings, library, platform.StartWithWindows, platform.Clipboard, feedback.Copied,
            ThreadPoolWork.Instance, ui, new TrayHooks(quit), Warn);
        var source = new TrayMenuSource(library, settings, platform.StartWithWindows, platform.PreferredUiLanguages,
            tourRunning: () => false, TrayMenuFeatures.None, Warn);
        var dump = context.Options.DumpMenu;
        _refresh = new TrayMenuRefresh(source.Build, items =>
        {
            view.Show(items, _commands.Run);
            if (dump)
            {
                dump = false;
                DumpMenu(context.Log, items);
            }
        }, ThreadPoolWork.Instance, ui, Warn);
        _settings.Changed += _refresh.Request;
        _commands.Changed += _refresh.Request;
        try
        {
            _watcher = new LibraryWatcher(context.DataRoot, LibraryWatcher.DefaultSettle, _refresh.Request, Warn);
        }
        catch (Exception error) when (error is ArgumentException || FileErrors.IsFileSystem(error))
        {
            Warn($"menu: the library is not watched ({error.GetType().Name}: {error.Message}); the menu follows the settings only");
        }
        _refresh.Request();
    }

    /// <summary>Call on the UI thread after the settings store is open.</summary>
    public static TrayWiring Start(LaunchContext context, PetLibrary library, SettingsStore settings, TrayView view,
                                   Action quit)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(quit);
        return new TrayWiring(context, library, settings, view, quit);
    }

    /// <summary>The hook for a library change seen elsewhere (the coordinator's reload, the import window): builds
    /// the menu again. Any thread.</summary>
    public void Refresh() => _refresh.Request();

    public void Dispose()
    {
        _settings.Changed -= _refresh.Request;
        _commands.Changed -= _refresh.Request;
        _watcher?.Dispose();
    }

    /// <summary><c>--dump-menu</c>: the menu as first built, one log line per item.</summary>
    internal static void DumpMenu(AppLog log, IReadOnlyList<TrayMenuItem> items)
    {
        log.Write("menu (--dump-menu):");
        foreach (var line in TrayMenu.Render(items).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            log.Write("menu: " + line);
        }
    }

    private sealed class DispatcherUiThread : IUiThread
    {
        public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();

        public void Post(Action action) => Dispatcher.UIThread.Post(action);
    }

    /// <summary>One-shot timers on the UI thread (the copy feedback).</summary>
    private sealed class DispatcherScheduler : ISettleScheduler
    {
        public IDisposable Schedule(TimeSpan delay, Action action) => DispatcherTimer.RunOnce(action, delay);
    }
}

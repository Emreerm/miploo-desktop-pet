using Avalonia.Threading;
using Miploo.App.Shell;
using Miploo.App.Shell.Tour;
using Miploo.Core;

namespace Miploo.App.Views;

/// <summary>The running app's tray menu: the commands, the menu built from the real state, and what rebuilds it
/// (a settings change, a library reload applied by the coordinator, through <see cref="Refresh"/>, a start-entry or pet toggle).
/// Created on the UI thread once the settings store is open; disposed when the app stops.</summary>
internal sealed class TrayWiring : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly TrayCommands _commands;
    private readonly TrayMenuRefresh _refresh;
    private readonly TrayView _view;
    private readonly TrayPopup _popup;
    private readonly TourLaunch? _tour;

    private TrayWiring(LaunchContext context, PetLibrary library, SettingsStore settings, TrayView view, Action quit,
                       Action? openImport, TourLaunch? tour)
    {
        _settings = settings;
        _view = view;
        _tour = tour;
        var ui = new DispatcherUiThread();
        var platform = context.Platform;
        void Warn(string line) => context.Log.Write(line);
        var feedback = new CopyFeedback(new DispatcherScheduler(), view.ShowCheck);
        var hooks = new TrayHooks(quit, OpenImport: openImport, ShowTour: tour is null ? null : tour.Tour.ShowFromMenu,
            SkipTour: tour is null ? null : tour.Tour.SkipFromMenu);
        _commands = new TrayCommands(settings, library, platform.StartWithWindows, platform.Clipboard, feedback.Copied,
            ThreadPoolWork.Instance, ui, hooks, Warn);
        var source = new TrayMenuSource(library, settings, platform.StartWithWindows, platform.PreferredUiLanguages,
            tourRunning: () => tour?.IsRunning ?? false, hooks.Features, Warn);
        _popup = new TrayPopup(platform.Pointer, platform.Clock);
        var dump = context.Options.DumpMenu;
        _refresh = new TrayMenuRefresh(source.Build, items =>
        {
            view.Show(items, _commands.Run);
            _popup.Show(items, _commands.Run);
            if (dump)
            {
                dump = false;
                DumpMenu(context.Log, items);
            }
        }, ThreadPoolWork.Instance, ui, Warn);
        _settings.Changed += _refresh.Request;
        _commands.Changed += _refresh.Request;
        // The setting tourSeen raises no settings change: the tour says when Show Tour and Skip Tour swap.
        if (_tour is not null)
        {
            _tour.Changed += _refresh.Request;
        }
        // No event tells the app that Task Manager or the registry changed the start entry, and no opening event is
        // raised for the menu: a click on the icon reads the state again (review p4-4 I-1).
        _view.Clicked += OnClicked;
        _refresh.Request();
    }

    /// <summary>Call on the UI thread after the settings store is open.</summary>
    /// <param name="openImport">Opens the import window; the Import item is disabled without it.</param>
    /// <param name="tour">The tour: Show Tour or Skip Tour in the menu; neither without it.</param>
    public static TrayWiring Start(LaunchContext context, PetLibrary library, SettingsStore settings, TrayView view,
                                   Action quit, Action? openImport = null, TourLaunch? tour = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(quit);
        return new TrayWiring(context, library, settings, view, quit, openImport, tour);
    }

    /// <summary>The hook for a library change seen elsewhere (the coordinator's reload, the import window): builds
    /// the menu again. Any thread.</summary>
    public void Refresh() => _refresh.Request();

    public void Dispose()
    {
        _settings.Changed -= _refresh.Request;
        _commands.Changed -= _refresh.Request;
        if (_tour is not null)
        {
            _tour.Changed -= _refresh.Request;
        }
        _view.Clicked -= OnClicked;
        _popup.Dispose();
    }

    /// <summary>A left click: the menu state is read again, and the popup opens with the menu as last built (a
    /// rebuild that differs updates it while open) or closes.</summary>
    private void OnClicked(object? sender, EventArgs e)
    {
        _refresh.Request();
        // On macOS a click on the status item already opens the native menu.
        if (!OperatingSystem.IsMacOS())
        {
            _popup.Click();
        }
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

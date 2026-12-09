namespace Miploo.App.Shell.Tour;

/// <summary>The app's side of the tour (Swift <c>AppDelegate.applicationDidFinishLaunching</c> and <c>makeTour</c>,
/// AppDelegate.swift:28-63): starts it once the coordinator's first reload is applied, ends it before the menu's
/// Import opens the import window, and tells the menu whether it runs.</summary>
/// <remarks>
/// <para>At launch, as on the Mac: <c>--open-import</c> starts no tour; else <c>--demo-tour</c> starts it as Show Tour
/// does (and the controller is made with <see cref="Persists"/> false); else the first-launch check. Windows waits for
/// the first applied reload (the Mac's <c>coordinator.start()</c> reloads at once, before the check), so the check
/// reads the migrated and repaired index.</para>
/// <para>Windows difference: the menu is built off the UI thread, so it reads <see cref="IsRunning"/>, kept from
/// <see cref="TourController.StateChanged"/>, and does not pump the tour as the Mac's menu does when it opens; the
/// coordinator pumps it after every tick and reload.</para>
/// <para>UI thread, except <see cref="IsRunning"/> (any thread).</para>
/// </remarks>
public sealed class TourLaunch : IDisposable
{
    private readonly TourController _tour;
    private readonly LaunchOptions _options;
    private volatile bool _running;
    private bool _launched;
    private bool _disposed;

    public TourLaunch(TourController tour, LaunchOptions options)
    {
        _tour = tour ?? throw new ArgumentNullException(nameof(tour));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _running = tour.IsRunning;
        _tour.StateChanged += OnStateChanged;
    }

    /// <summary><see cref="IsRunning"/> changed (raised on the UI thread): the menu builds again.</summary>
    public event Action? Changed;

    /// <summary>The tour, for the menu's Show Tour and Skip Tour.</summary>
    public TourController Tour => _tour;

    /// <summary>Whether a tour is starting or running, as last told; any thread.</summary>
    public bool IsRunning => _running;

    /// <summary>The tour writes its settings, except under <c>--demo-tour</c> (Swift
    /// <c>persists: !launchOptions.demoTour</c>).</summary>
    public static bool Persists(LaunchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return !options.DemoTour;
    }

    /// <summary>The coordinator applied a reload: the first one takes the launch's decision; later ones do nothing.
    /// </summary>
    public void FirstReloadApplied()
    {
        if (_launched || _disposed)
        {
            return;
        }
        _launched = true;
        if (_options.OpenImport)
        {
            return;
        }
        if (_options.DemoTour)
        {
            _tour.Start(fromMenu: true);
        }
        else
        {
            _tour.StartIfFirstLaunch();
        }
    }

    /// <summary>The menu's Import: a running tour ends first, as the card's Import does (Swift StatusMenu's import
    /// hook, AppDelegate.swift:29-32).</summary>
    public void OpenImportFromMenu(Action open)
    {
        ArgumentNullException.ThrowIfNull(open);
        _tour.Skip();
        open();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _tour.StateChanged -= OnStateChanged;
    }

    private void OnStateChanged()
    {
        _running = _tour.IsRunning;
        Changed?.Invoke();
    }
}

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.App.Shell.Import;
using Miploo.App.Shell.Tour;
using Miploo.App.Views.Import;
using Miploo.App.Views.Tour;
using Miploo.Core;

namespace Miploo.App.Views;

/// <summary>The running app's pets (Swift <c>AppDelegate.applicationDidFinishLaunching</c> → <c>PetCoordinator.start</c>):
/// opens the library and the settings at the data root and loads the shown pets off the UI thread, then starts the
/// coordinator and the tour on the UI thread. The sample pet comes with the first-run tour, after the coordinator's first
/// reload (Swift <c>tour.startIfFirstLaunch()</c>; only <c>--demo-pets</c> still installs pets at launch). Created
/// after the single-instance claim.</summary>
internal sealed class PetRuntime
{
    /// <summary>How long a library call waits for another holder of its lock (the core's default).</summary>
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(5);

    /// <summary>The Mac app's default Pet Size (<c>petSize</c> = <c>medium</c>); <c>--size</c> overrides it. The stored
    /// size replaces it when the coordinator follows the settings, before the pets start.</summary>
    private const PetSize DefaultSize = PetSize.Medium;

    private static readonly TimeSpan DumpDelay = TimeSpan.FromSeconds(2);

    private readonly LaunchContext _context;
    private readonly IClassicDesktopStyleApplicationLifetime _desktop;
    private readonly PetLibrary _library;
    private readonly AvaloniaScreens _screens;
    private readonly PetCoordinator _coordinator;
    private readonly BubbleResources _bubbles;
    /// <summary>Read off the UI thread before the pets start (published by the dispatcher post); null until then.
    /// Launch options override its values for this run.</summary>
    private SettingsStore? _settings;
    private TrayView? _trayView;
    private TrayWiring? _trayWiring;
    private ImportWindowController? _import;
    private TourCardWindow? _card;
    private TourLaunch? _tour;
    private LibraryWatcher? _libraryWatcher;
    private bool _stopped;

    private PetRuntime(LaunchContext context, IClassicDesktopStyleApplicationLifetime desktop)
    {
        _context = context;
        _desktop = desktop;
        _library = new PetLibrary(context.DataRoot, context.Platform.RecycleBin(context.DataRoot), new NoChangeSignal(), LockTimeout);
        _screens = new AvaloniaScreens();
        _bubbles = BubbleResources.Bundled(line => context.Log.Write(line));
        var speech = new SpeechWiring(
            new BubbleWindowFactory(context.Platform, context.Log),
            _bubbles,
            BubblesOn: () => _settings?.SpeechBubbles ?? context.Options.SpeechBubbles ?? true,
            Language: () => L10n.CurrentLanguage,
            DemoSpeech: context.Options.DemoSpeech);
        _coordinator = new PetCoordinator(_library, context.Platform, context.Options.Size ?? DefaultSize,
            new DispatcherTickSource(), new PetWindowFactory(context.Platform, context.Log), _screens, context.Log,
            speech: speech,
            encounters: new EncounterWiring(new SystemRandomSource(), context.Options.DemoMeet),
            presence: new PresenceWiring(new SystemWallClock(), context.Options.PresenceDemo),
            demoFullScreen: context.Options.DemoFullScreen);
    }

    /// <summary>Starts loading; the pets appear once loaded. Call on the UI thread.</summary>
    /// <param name="tray">The tray icon's view; it gets the full menu once the settings are open (null: none).</param>
    public static PetRuntime Start(LaunchContext context, IClassicDesktopStyleApplicationLifetime desktop,
                                   TrayView? tray = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(desktop);
        var runtime = new PetRuntime(context, desktop);
        runtime._trayView = tray;
        desktop.Exit += (_, _) => runtime.Stop();
        _ = Task.Run(runtime.LoadInBackground);
        return runtime;
    }

    public void Stop()
    {
        if (_stopped)
        {
            return;
        }
        _stopped = true;
        _libraryWatcher?.Dispose();
        _coordinator.Stop();
        _trayWiring?.Dispose();
        _tour?.Dispose();
        _screens.Changed -= OnScreensChanged;
        _card?.Close();
        // A menu choice made just before quitting is written before the process ends (review p4-2 I-3).
        _settings?.FlushAtExit();
        // After every pet's speech has ended (Stop closes the bubbles).
        _bubbles.Dispose();
        _screens.Dispose();
    }

    /// <summary>Off the UI thread: the settings, then every shown pet. Never throws.</summary>
    private void LoadInBackground()
    {
        IReadOnlyList<LoadedPet> pets = [];
        try
        {
            OpenSettings();
            pets = _coordinator.LoadShown();
        }
        catch (Exception error)
        {
            Write($"library: could not be read ({error.GetType().Name}: {error.Message}); no pet is shown");
        }
        Dispatcher.UIThread.Post(() => ShowPets(pets));
    }

    /// <summary>The tray's Import item and <c>--open-import [path]</c>: opens the import window or brings it forward;
    /// a path is loaded as if dropped. Needs the settings (the selected pet is kept there).</summary>
    private void OpenImport(string? path)
    {
        if (_stopped || _settings is not { } settings)
        {
            return;
        }
        try
        {
            _import ??= new ImportWindowController(_library, settings, new SkiaImageFile(),
                new BackgroundImportWork(new DispatcherUiThread()),
                actions => new ImportWindow(actions, StorageImageFilePicker.Instance, () => L10n.CurrentLanguage,
                    line => Write($"{line}"), _context.Platform.Pointer),
                line => Write($"{line}"));
            _import.Open(path);
        }
        catch (Exception error)
        {
            Write($"import: window not opened ({error.GetType().Name}: {error.Message})");
        }
    }

    /// <summary>The menu's Import: a running tour ends first (Swift AppDelegate.swift:29-32).</summary>
    private void OpenImportFromMenu()
    {
        if (_tour is { } tour)
        {
            tour.OpenImportFromMenu(() => OpenImport(null));
        }
        else
        {
            OpenImport(null);
        }
    }

    /// <summary>Opens the settings; under <c>--demo-pets</c> also installs that many sample pets into an empty
    /// library (otherwise the first-run tour installs the sample pet).</summary>
    private void OpenSettings()
    {
        SettingsStore settings;
        try
        {
            // The store hands the language to L10n at once and before each Changed (review p4-3 I1).
            settings = SettingsStore.Open(_context.DataRoot, _context.Options, line => Write($"{line}"),
                L10n.SetLanguage);
            _settings = settings;
        }
        catch (Exception error)
        {
            Write($"settings: could not be opened ({error.GetType().Name}: {error.Message})");
            return;
        }
        if (_context.Options.DemoPets is not { } count)
        {
            return;
        }
        try
        {
            var outcome = SamplePet.InstallOnce(_library, settings, count);
            var demo = $" (--demo-pets {count})";
            switch (outcome)
            {
                case SamplePet.Outcome.Installed:
                    Write($"sample pet: installed {string.Join(", ", SamplePet.DemoNames.Take(count))}{demo}");
                    break;
                case SamplePet.Outcome.InstalledBefore:
                    Write($"sample pet: installed before ({SettingsStore.SamplePetInstalledKey}), not installed again{demo}");
                    break;
                default:
                    Write($"sample pet: the library has pets, --demo-pets {count} changes nothing (use it with --root <new folder>)");
                    break;
            }
        }
        catch (Exception error)
        {
            Write($"sample pet: install failed ({error.GetType().Name}: {error.Message})");
        }
    }

    private void ShowPets(IReadOnlyList<LoadedPet> pets)
    {
        if (_stopped)
        {
            return;
        }
        var bubblesOn = _settings?.SpeechBubbles ?? _context.Options.SpeechBubbles ?? true;
        var forced = _settings?.IsOverridden(SettingsStore.SpeechBubblesKey) ?? _context.Options.SpeechBubbles is not null;
        Write($"speech bubbles: {(bubblesOn ? "on" : "off")}{(forced ? " (launch option)" : "")}");
        if (_settings is { } settings)
        {
            try
            {
                // Before Start: the stored size, language and Hide Pets are in force when the pets appear (launch
                // options win: the store answers with them). From now on every change applies at once.
                _coordinator.Follow(settings, new DispatcherUiThread());
            }
            catch (Exception error)
            {
                Write($"settings: not followed ({error.GetType().Name}: {error.Message})");
            }
        }
        if (_settings is { } tourSettings)
        {
            StartTour(tourSettings);
        }
        if (_settings is { } store && _trayView is { } trayView)
        {
            try
            {
                // Quit asks first when the import window holds unsaved work (Swift applicationShouldTerminate).
                _trayWiring = TrayWiring.Start(_context, _library, store, trayView,
                    ImportWindowController.QuitHook(() => _import, () => _desktop.Shutdown()),
                    openImport: OpenImportFromMenu, tour: _tour);
            }
            catch (Exception error)
            {
                Write($"menu: not started ({error.GetType().Name}: {error.Message})");
            }
        }
        if (_settings is { } languageSource)
        {
            // The import window draws itself again when a setting changes (the language, every pet hidden).
            languageSource.Changed += () => Dispatcher.UIThread.Post(() => _import?.SettingsChanged());
        }
        if (_context.Options.OpenImport)
        {
            OpenImport(_context.Options.OpenImportPath);
        }
        try
        {
            _coordinator.Start(pets);
        }
        catch (Exception error)
        {
            Write($"pets: could not start ({error.GetType().Name}: {error.Message})");
        }
        try
        {
            // Every change to the library from now on (Explorer, the Recycle Bin, the menu's own writes) is read off
            // the UI thread and applied on it (Task 3).
            _coordinator.FollowLibrary(new DispatcherUiThread(), work => Task.Run(work));
            _libraryWatcher = new LibraryWatcher(_context.DataRoot, LibraryWatcher.DefaultSettle,
                _coordinator.RequestReload, line => Write($"{line}"));
            // The tray menu rebuilds after each applied reload (one watcher for the pets and the menu).
            if (_trayWiring is { } tray)
            {
                _coordinator.LibraryChanged += tray.Refresh;
            }
            // The open import window's strip follows changes made elsewhere (Explorer, the tray, another save).
            _coordinator.LibraryChanged += ImportWindowController.LibraryHook(() => _import);
            // The launch's tour decision reads the index the first reload migrated and repaired.
            if (_tour is { } tour)
            {
                _coordinator.LibraryChanged += tour.FirstReloadApplied;
            }
            // A change made while the pets loaded, before the watch began (only fingerprints are read for it).
            _coordinator.RequestReload();
        }
        catch (Exception error)
        {
            Write($"library: not watched ({error.GetType().Name}: {error.Message}); changes are seen at the next launch");
            // No reload will come: the launch decides on the index as loaded.
            _tour?.FirstReloadApplied();
        }
        if (_context.Options.DumpFrame is { } path)
        {
            DispatcherTimer.RunOnce(() => DumpFrame(path), DumpDelay);
        }
    }

    /// <summary><c>--dump-frame</c>: the first pet's current frame, drawn by a <see cref="PetView"/> at the pet
    /// window's pixel size and scale, written as PNG; then the app quits.</summary>
    private void DumpFrame(string path)
    {
        try
        {
            if (_coordinator.Controllers.FirstOrDefault() is not { } controller)
            {
                Write($"dump-frame: no pet is shown");
                return;
            }
            var frame = controller.Frame;
            var pixels = controller.Window.PixelSize;
            var scale = controller.Space.Scale;
            using var bitmaps = new PetBitmaps(controller.Pet);
            using var target = PetView.RenderOffscreen(
                bitmaps.Get(frame.Action, frame.FrameIndex, frame.FacingLeft, pixels), pixels, scale);
            target.Save(path, PngBitmapEncoderOptions.Default);
            var drawn = controller.Pet.Actions[frame.Action];
            Write($"dump-frame: {frame.Action.RawValue} frame {frame.FrameIndex} facing {(frame.FacingLeft ? "left" : "right")}; canvas {drawn.PixelWidth}x{drawn.PixelHeight} px drawn at {pixels.Width}x{pixels.Height} px, scale {scale}; feet inset {controller.Window.FeetInsetPixels} px; window at {frame.WindowPosition.X},{frame.WindowPosition.Y}");
        }
        catch (Exception error)
        {
            Write($"dump-frame: failed ({error.GetType().Name}: {error.Message})");
        }
        finally
        {
            _desktop.Shutdown();
        }
    }

    /// <summary>The tour, its card by the tray icon and its hooks (Swift <c>makeTour</c>, AppDelegate.swift:47-63).
    /// UI thread, before the tray menu (which shows Show Tour or Skip Tour) and before the pets start.</summary>
    private void StartTour(SettingsStore settings)
    {
        try
        {
            var ui = new DispatcherUiThread();
            var card = new TourCardWindow(_context.Platform, _context.Platform.TrayIcon, screen: null,
                () => L10n.CurrentLanguage, () => _bubbles.Raster?.Font, new DispatcherScheduler(),
                line => Write($"{line}"));
            var controller = new TourController(new PetLibraryTourLibrary(_library), _coordinator, card, settings,
                new BackgroundImportWork(ui), ui, _context.Platform.Clipboard, () => OpenImport(null),
                new SystemRandomSource(), TourLaunch.Persists(_context.Options), line => Write($"{line}"));
            _card = card;
            _tour = new TourLaunch(controller, _context.Options);
            _coordinator.Tour = controller;
            // The card follows the language and the screens while it shows.
            settings.Changed += () => Dispatcher.UIThread.Post(() => _card?.LanguageMayHaveChanged());
            _screens.Changed += OnScreensChanged;
        }
        catch (Exception error)
        {
            Write($"tour: not started ({error.GetType().Name}: {error.Message}); no first-run tour");
        }
    }

    private void OnScreensChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => _card?.ScreensChanged());

    private void Write(FormattableString message) => _context.Log.Write(FormattableString.Invariant(message));

    /// <summary>Avalonia's dispatcher: settings changes raised off the UI thread are posted to it.</summary>
    private sealed class DispatcherUiThread : IUiThread
    {
        public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();

        public void Post(Action action) => Dispatcher.UIThread.Post(action);
    }

    /// <summary>One-shot timers on the UI thread (the card's "Copied").</summary>
    private sealed class DispatcherScheduler : ISettleScheduler
    {
        public IDisposable Schedule(TimeSpan delay, Action action) => DispatcherTimer.RunOnce(action, delay);
    }

    /// <summary>No signal of its own: the library watcher sees every write, the app's own included.</summary>
    private sealed class NoChangeSignal : IChangeSignal
    {
        public void Post()
        {
        }
    }
}

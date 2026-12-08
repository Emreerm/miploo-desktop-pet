using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>The menu as it should be now, read from the real state (Swift <c>StatusMenu.rebuild</c>,
/// StatusMenu.swift:63-75): the pet list (unreadable gives the notice), the default pet's imported actions, the
/// settings in force, the start-with-Windows entry, the tour. Reads the disk and the registry: call
/// <see cref="Build"/> off the UI thread (<see cref="TrayMenuRefresh"/> does).</summary>
public sealed class TrayMenuSource
{
    private readonly PetLibrary _library;
    private readonly SettingsStore _settings;
    private readonly IStartWithWindows _start;
    private readonly Func<IReadOnlyList<string>> _systemLanguages;
    private readonly Func<bool> _tourRunning;
    private readonly TrayMenuFeatures _features;
    private readonly Action<string> _warn;
    private readonly Lock _lock = new();
    private string? _lastReadFailure;

    /// <param name="systemLanguages">The user's UI languages, for the System choice (thread-safe).</param>
    /// <param name="tourRunning">Whether the tour is showing (thread-safe); false until part 5.</param>
    /// <param name="warn">Gets a line when the pet list cannot be read (once until it can again).</param>
    public TrayMenuSource(PetLibrary library, SettingsStore settings, IStartWithWindows start,
                          Func<IReadOnlyList<string>> systemLanguages, Func<bool> tourRunning, TrayMenuFeatures features,
                          Action<string> warn)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(systemLanguages);
        ArgumentNullException.ThrowIfNull(tourRunning);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(warn);
        _library = library;
        _settings = settings;
        _start = start;
        _systemLanguages = systemLanguages;
        _tourRunning = tourRunning;
        _features = features;
        _warn = warn;
    }

    /// <summary>The state as it is now.</summary>
    public TrayMenuState ReadState()
    {
        var pets = ReadPets();
        var actions = TrayMenuState.ReadDefaultPetActions(_library, pets);
        return TrayMenuState.From(_settings, pets, actions, _start.State, _tourRunning(), _features);
    }

    /// <summary>The menu as it is now, in the language in force.</summary>
    public IReadOnlyList<TrayMenuItem> Build() =>
        TrayMenu.Build(ReadState(), _settings.EffectiveLanguage(_systemLanguages()));

    /// <summary>A library that throws its documented failures reads as unreadable (StatusMenu.swift:66-72).</summary>
    private TrayMenuPets ReadPets()
    {
        try
        {
            var records = _library.Pets();
            lock (_lock)
            {
                _lastReadFailure = null;
            }
            return new TrayMenuPets.Readable(records);
        }
        catch (Exception error) when (error is PetLibraryException or FileLockException || FileErrors.IsFileSystem(error))
        {
            var line = $"menu: the pet list could not be read ({error.GetType().Name}: {error.Message})";
            bool fresh;
            lock (_lock)
            {
                fresh = line != _lastReadFailure;
                _lastReadFailure = line;
            }
            if (fresh)
            {
                _warn(line);
            }
            return TrayMenuPets.Unreadable.Instance;
        }
    }
}

/// <summary>Builds the menu again when asked, off the UI thread, and hands the result to the UI thread. Requests
/// while a build runs are folded into one more build, so a burst of changes costs at most two builds; a result equal
/// to the one shown is not applied again.</summary>
public sealed class TrayMenuRefresh
{
    private readonly Func<IReadOnlyList<TrayMenuItem>> _build;
    private readonly Action<IReadOnlyList<TrayMenuItem>> _apply;
    private readonly IBackgroundWork _background;
    private readonly IUiThread _ui;
    private readonly Action<string> _warn;
    private readonly Lock _lock = new();
    private bool _running;
    private bool _again;
    /// <summary>The items last applied; UI thread only.</summary>
    private IReadOnlyList<TrayMenuItem>? _shown;

    /// <param name="build">Builds the items (any thread; reads the disk).</param>
    /// <param name="apply">Shows them (UI thread).</param>
    public TrayMenuRefresh(Func<IReadOnlyList<TrayMenuItem>> build, Action<IReadOnlyList<TrayMenuItem>> apply,
                           IBackgroundWork background, IUiThread ui, Action<string> warn)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(apply);
        ArgumentNullException.ThrowIfNull(background);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(warn);
        _build = build;
        _apply = apply;
        _background = background;
        _ui = ui;
        _warn = warn;
    }

    /// <summary>Asks for a build (any thread).</summary>
    public void Request()
    {
        lock (_lock)
        {
            if (_running)
            {
                _again = true;
                return;
            }
            _running = true;
        }
        _background.Run(Loop);
    }

    private void Loop()
    {
        while (true)
        {
            try
            {
                var items = _build();
                _ui.Post(() => Apply(items));
            }
#pragma warning disable CA1031 // A bug in one build must not stop the menu from following later changes.
            catch (Exception error)
#pragma warning restore CA1031
            {
                _warn($"menu: could not be built ({error.GetType().Name}: {error.Message})");
            }
            lock (_lock)
            {
                if (!_again)
                {
                    _running = false;
                    return;
                }
                _again = false;
            }
        }
    }

    private void Apply(IReadOnlyList<TrayMenuItem> items)
    {
        if (_shown is not null && _shown.SequenceEqual(items))
        {
            return;
        }
        _shown = items;
        _apply(items);
    }
}

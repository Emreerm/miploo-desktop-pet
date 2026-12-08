using Avalonia.Input;
using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

// Settings followed live (SettingsStore.Changed); see the class remarks.
public sealed partial class PetCoordinator
{
    /// <summary>The settings followed (<see cref="Follow"/>); null before.</summary>
    private SettingsStore? _settings;
    private IUiThread? _ui;

    /// <summary>Follows <paramref name="settings"/> from now on (Swift: the coordinator's and every controller's
    /// <c>Settings.changedNotification</c> observers, PetCoordinator.swift:293-300, PetController.swift:278-296) and
    /// applies its values now: call it once, on the UI thread, before <see cref="Start"/> so the stored size, language
    /// and Hide Pets are in force when the pets appear (Settings.swift:107-110 <c>applyLanguage</c> at launch).
    /// <see cref="SettingsStore.Changed"/> raised on the UI thread applies in the handler; raised on any other thread it
    /// is posted to <paramref name="ui"/> (marshalled, never acted on off the UI thread). The store itself hands the
    /// language to <c>L10n</c>, at open and before each <see cref="SettingsStore.Changed"/> (p4-3 review I1).</summary>
    public void Follow(SettingsStore settings, IUiThread ui)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(ui);
        if (_settings is not null || _stopped)
        {
            throw new InvalidOperationException("The coordinator already follows settings, or was stopped.");
        }
        _settings = settings;
        _ui = ui;
        settings.Changed += OnSettingsChanged;
        ApplySettings();
    }

    /// <summary><see cref="SettingsStore.Changed"/>: on the setter's thread.</summary>
    private void OnSettingsChanged()
    {
        if (_ui is not { } ui)
        {
            return;
        }
        if (ui.CheckAccess())
        {
            ApplySettings();
        }
        else
        {
            ui.Post(ApplySettings);
        }
    }

    /// <summary>Brings the pets in line with every setting the store holds now (each change of one notification is
    /// applied; an unchanged value does nothing). UI thread only. Never throws (Task 2 review M3: the inline path
    /// returns to the menu's setter, the posted one to the dispatcher).</summary>
    private void ApplySettings()
    {
        if (_stopped || _settings is not { } settings)
        {
            return;
        }
        try
        {
            ApplySettings(settings);
        }
        catch (Exception error)
        {
            _errors.Report($"settings|{error.GetType().Name}",
                FormattableString.Invariant($"settings: could not be applied ({error.GetType().Name}: {error.Message})"));
        }
    }

    private void ApplySettings(SettingsStore settings)
    {
        var now = _platform.Clock.Seconds;
        // L10n already has a new language (the store applies it before Changed, Settings.swift:82). Read again now,
        // so a menu choice (or a bubbles change, which may start a line) uses it at once. A source that
        // throws is read again at the next use.
        try
        {
            ReadLanguage(now);
        }
        catch (Exception error)
        {
            _errors.Report($"language|{error.GetType().Name}",
                FormattableString.Invariant($"language: could not be read ({error.GetType().Name}: {error.Message})"));
        }
        ApplyHidden(settings.IsHidden, now);
        ApplySize(settings.PetSize, now);
        // Swift settingsChanged → update(dt: 0) → updateSpeech (PetController.swift:293-296,
        // PetController+Speech.swift:45-70): bubbles off end the line and free the floor now; a size change moves the
        // bubble with its pet. Hidden pets have no line to step.
        if (!_visibility.IsHidden)
        {
            var petNow = PetNow(now);
            foreach (var entry in _entries.ToArray())
            {
                StepSpeech(entry, petNow);
            }
        }
    }

    /// <summary>Hide Pets / Show Pets (Swift PetCoordinator.swift:296-297 reloads when <c>isHidden</c> changed): the
    /// cover's hide and show, as the user's own reason.</summary>
    private void ApplyHidden(bool hidden, double now)
    {
        if (hidden == _visibility.HiddenByUser)
        {
            return;
        }
        if (hidden)
        {
            // Mac: hiding stops the pets, so a welcome owed or waiting for the floor is never said.
            DropWelcome();
        }
        var change = _visibility.SetHiddenByUser(hidden);
        if (change is { IsHidden: true })
        {
            HidePets(now, "settings: pets hidden (Hide Pets); paused where they are");
            // The greeting in progress ends now, not at the next tick.
            StepEncounters(now);
        }
        else if (change is { IsHidden: false })
        {
            ShowPets(now, "settings: pets shown again after {0:0.0} s (Show Pets)");
        }
        else
        {
            Write($"settings: {(hidden ? "Hide Pets" : "Show Pets")}; a full-screen app still hides the pets");
        }
    }

    /// <summary>Pet Size (Swift PetController.swift:293-296: <c>lastTickTime = nil; update(dt: 0)</c>, the size read
    /// in <c>pointsPerPixel</c>): every pet is laid out again at once where it stands, its window clamped to the work
    /// area. A hidden pet's window gets the frame too and shows with it.</summary>
    private void ApplySize(PetSize size, double now)
    {
        if (size == Size)
        {
            return;
        }
        Size = size;
        Write($"settings: pet size {size.RawValue}");
        foreach (var entry in _entries.ToArray())
        {
            try
            {
                entry.Window?.Apply(entry.Controller.SetSize(size));
            }
            catch (Exception error)
            {
                Failed(entry, error);
            }
        }
    }
}

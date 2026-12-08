using Avalonia.Input;
using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

// Out of the way of full-screen apps and of the user's Hide Pets, and the screen the pets walk on.
public sealed partial class PetCoordinator
{
    /// <summary>The newest primary screen seen while the pets were hidden; applied when they show (p3-6 review I5).
    /// </summary>
    private ScreenSpace? _hiddenSpace;
    /// <summary>Monotonic seconds the pets spent hidden by earlier covers.</summary>
    private double _pausedFor;
    /// <summary>When the hide in progress began (monotonic seconds); null while shown.</summary>
    private double? _coveredSince;

    /// <summary>Samples <see cref="Visibility"/> (at most once a second) and hides or shows the pets on a change.
    /// Never throws.</summary>
    private void SampleVisibility(double now, bool force = false)
    {
        if (_visibility.Sample(now, force) is not { } change)
        {
            return;
        }
        if (change.IsHidden)
        {
            // p3-6 review I4: the snapshot that decided, so a wrong hide can be diagnosed from the log (no window title).
            var why = change.Detail is null ? change.Reason.LogName() : $"{change.Reason.LogName()}: {change.Detail}";
            HidePets(now, $"full screen: pets hidden ({why}); paused where they are");
        }
        else
        {
            ShowPets(now, "full screen: pets shown again after {0:0.0} s (nothing covers the primary monitor)");
        }
    }

    /// <summary>Out of the way: pet time stops; a held pet is released as a lost release would; every window hides;
    /// every line ends (the speech's own hidden-pet rule: the pet is no longer shown) and frees the floor. The greeting
    /// in progress ends in this tick's encounter step, which sees no pet shown.</summary>
    private void HidePets(double now, string message)
    {
        _coveredSince = now;
        _log?.Write(message);
        var petNow = PetNow(now);
        foreach (var entry in _entries.ToArray())
        {
            try
            {
                if (entry.Controller.IsPressed || entry.Controller.IsDragging)
                {
                    entry.Window?.Apply(entry.Controller.ReleaseHeld());
                }
                entry.Window?.HidePet();
            }
            catch (Exception error)
            {
                // Task 2 review M4: a pet that cannot be hidden must not stay on screen, frozen; it fails (closed).
                Fail(entry, error);
            }
            StepSpeech(entry, petNow);
        }
    }

    /// <summary>Back where they were: pet time runs again from where it stopped, every window shows with the frame it
    /// hid with, and the next tick only lays out (no catch-up, no jump). <paramref name="message"/> is logged with the
    /// seconds hidden as <c>{0}</c>.</summary>
    private void ShowPets(double now, string message)
    {
        var hidden = _coveredSince is { } since ? now - since : 0;
        _pausedFor += hidden;
        _coveredSince = null;
        _log?.Write(string.Format(System.Globalization.CultureInfo.InvariantCulture, message, hidden));
        // p3-6 review I5: a screen that changed while hidden is applied now, once (usually the mode is back by now).
        if (_hiddenSpace is { } newest)
        {
            _hiddenSpace = null;
            ApplySpace(newest);
        }
        foreach (var entry in _entries.ToArray())
        {
            try
            {
                entry.Controller.ResetClock();
                entry.Window?.ShowPet();
            }
            catch (Exception error)
            {
                // p3 final review M1: as at start (StartPet), a window that cannot show fails its pet; otherwise it
                // would stay an invisible pet that still talks and greets.
                Fail(entry, error);
            }
        }
    }

    private void OnScreensChanged(object? sender, EventArgs e)
    {
        if (_stopped)
        {
            return;
        }
        if (_screens.Primary is not { } space)
        {
            // No usable screen for now (for example while displays reconfigure): keep the last layout.
            return;
        }
        if (_space is not null && _visibility.IsHidden)
        {
            // p3-6 review I5: a display-mode change during an exclusive full-screen game must not re-lay out the
            // hidden pets; the newest space is applied when they show, if it differs from the one in use.
            _hiddenSpace = space;
            return;
        }
        ApplySpace(space);
    }

    /// <summary>Lays every pet out in <paramref name="space"/> unless it is the one in use (the existing
    /// <see cref="PetController.SetSpace"/> rule), then starts the pets that waited for a screen.</summary>
    private void ApplySpace(ScreenSpace space)
    {
        if (_space is { } previous && previous.WorkArea == space.WorkArea && previous.Scale.Equals(space.Scale))
        {
            return;
        }
        _space = space;
        LogSpace();
        foreach (var entry in _entries.ToArray())
        {
            try
            {
                entry.Window?.Apply(entry.Controller.SetSpace(space));
            }
            catch (Exception error)
            {
                Failed(entry, error);
            }
        }
        StartPending();
    }
}

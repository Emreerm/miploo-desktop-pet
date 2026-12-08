using Avalonia.Input;
using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

// Presence, the time of day and the welcome.
public sealed partial class PetCoordinator
{
    /// <summary>The welcome still to be said after the user came back (Swift <c>pendingWelcome</c>).
    /// <c>Until</c> is pet time (<see cref="PetNow"/>); <c>Pet</c> is null when the user came back while the pets were
    /// hidden: the welcomer is chosen when they show.</summary>
    private (string? Pet, double Until)? _pendingWelcome;
    /// <summary>The visibility sample count when an owed welcome began waiting on a pending cover (p3-6 re-review P2).
    /// </summary>
    private long? _pendingHoldFrom;
    /// <summary>When (UTC) a morning welcome was last said, so it comes once per local day (Swift
    /// <c>lastMorningWelcome</c>, in memory only).</summary>
    private DateTime? _lastMorningWelcome;

    /// <summary>The presence monitor; null without <see cref="PresenceWiring"/>.</summary>
    public PresenceMonitor? Presence => _presence;

    /// <summary>Swift <c>samplePresence(now:force:)</c> (:168-181): samples at most once a second (or now, when
    /// <paramref name="force"/>) and pushes the reading into every pet. Coming back picks the pet that welcomes; going
    /// away drops a welcome not yet said. Never throws.</summary>
    private void SamplePresence(double now, bool force)
    {
        if (_presence?.Sample(now, force) is not { } reading)
        {
            return;
        }
        foreach (var entry in _entries.ToArray())
        {
            try
            {
                entry.Controller.SetPresence(reading.Hour, reading.IsAway);
            }
            catch (Exception error)
            {
                Failed(entry, error);
            }
        }
        switch (reading.Change)
        {
            case PresenceRules.Change.CameBack:
                // p3-6 re-review P1: the two samplers run on their own one-second phases; a fresh visibility sample
                // makes the decision below see a full-screen app that appeared since the last one (unlocking into a
                // game).
                SampleVisibility(now, force: true);
                if (_visibility.HiddenByUser)
                {
                    // Mac: the pets the user hid are stopped, so none is there to welcome (PetCoordinator.swift:114-118,
                    // :184-192), and showing them later starts nothing owed.
                    DropWelcome();
                    Write($"presence: the user is back; no welcome, the pets are hidden (Hide Pets)");
                    break;
                }
                if (_visibility.IsHidden || _visibility.CoverPending)
                {
                    // No pet is shown to choose (or a full-screen app is about to hide them: unlocking into a game):
                    // the welcome is owed until they show; the welcomer and the floor wait come then, in pet time.
                    DropWelcome();
                    _pendingWelcome = (null, double.PositiveInfinity);
                    Write($"presence: the user is back; welcome when the pets show");
                    break;
                }
                var welcomer = Welcomer();
                DropWelcome();
                if (welcomer is not null)
                {
                    _pendingWelcome = (welcomer, PetNow(now) + EncounterSession.FloorWait);
                }
                Write($"presence: the user is back; welcome by {welcomer ?? "no pet"}");
                break;
            case PresenceRules.Change.WentAway:
                DropWelcome();
                Write($"presence: the user is away");
                break;
        }
    }

    /// <summary>Swift <c>welcomer()</c> (:184-197): the shown pet whose window's centre is nearest the pointer; the
    /// first in library order on a tie. Distances in core points (<see cref="ScreenSpace.CursorPoint"/> and the window
    /// frame).</summary>
    private string? Welcomer()
    {
        // p3 final review M2: a pet whose speech was turned off after an error cannot say it (Windows only).
        // Swift :187: the tour's guide never welcomes.
        var guide = TourGuide;
        var candidates = _entries.Where(entry => IsShown(entry) && entry.Speech is not null && entry.Id != guide)
            .ToArray();
        if (candidates.Length == 0)
        {
            return null;
        }
        // Windows: an unknown pointer (the secure desktop), or one that cannot be read (p3-5 m3), cannot decide; the
        // first in library order, as on a tie.
        if (_space is not { } space || PointerPosition() is not { } position)
        {
            return candidates[0].Id;
        }
        var pointer = space.CursorPoint(position);
        return Nearest(candidates.Select(entry => (entry.Id, entry.Controller.Window.Frame)).ToArray(), pointer);
    }

    /// <summary>The pointer, or null when it cannot be read (logged through the throttle).</summary>
    private Avalonia.PixelPoint? PointerPosition()
    {
        try
        {
            return _platform.Pointer.Position;
        }
        catch (Exception error)
        {
            _errors.Report($"pointer|{error.GetType().Name}",
                FormattableString.Invariant($"presence: the pointer could not be read ({error.GetType().Name}: {error.Message}); the first pet welcomes"));
            return null;
        }
    }

    /// <summary>The id whose frame's centre is nearest <paramref name="pointer"/> (Swift <c>hypot</c> to
    /// <c>frame.midX/midY</c>); the first in order on a tie, as Swift <c>min</c> keeps the first of equal elements.
    /// Null for none.</summary>
    internal static string? Nearest(IReadOnlyList<(string Id, RectD Frame)> candidates, PointD pointer)
    {
        string? nearest = null;
        var best = double.PositiveInfinity;
        foreach (var (id, frame) in candidates)
        {
            var distance = Math.Sqrt(Math.Pow(pointer.X - frame.MidX, 2) + Math.Pow(pointer.Y - frame.MidY, 2));
            if (nearest is null || distance < best)
            {
                nearest = id;
                best = distance;
            }
        }
        return nearest;
    }

    /// <summary>Swift <c>sayPendingWelcome(now:)</c> (:202-215): the welcome waits up to
    /// <see cref="EncounterSession.FloorWait"/> for the pet's own bubble to close and the floor to be free; after that,
    /// with the pet gone or the user away again, it is dropped. Only the chosen pet says it, once. It is the morning
    /// welcome until one has actually been said that local day ("today" on the wall clock, in its current zone; the
    /// morning from the pet's hour). Never throws.</summary>
    private void SayPendingWelcome(double now)
    {
        if (_pendingWelcome is not { } welcome || _presence is not { } presence || _presenceWiring is not { } wiring)
        {
            return;
        }
        var petNow = PetNow(now);
        if (!(petNow <= welcome.Until) || presence.Current.IsAway)
        {
            DropWelcome();
            return;
        }
        // While hidden no pet time passes: the welcome waits for the pets. An owed welcome also waits while a
        // full-screen app is about to hide them. A welcome whose pet was chosen before the cover keeps that pet and
        // the rest of its floor wait (the lead's ruling is about returns during a cover; not re-chosen on show).
        if (_visibility.IsHidden)
        {
            _pendingHoldFrom = null;
            return;
        }
        // p3-6 re-review P2: a pending cover that never decides (two covering windows alternating) holds an owed
        // welcome for at most as many samples as a cover needs to hide; then it goes on as if uncovered.
        if (welcome.Pet is null && _visibility.CoverPending)
        {
            _pendingHoldFrom ??= _visibility.Samples;
            if (_visibility.Samples - _pendingHoldFrom < Visibility.HideAfterSameWindow)
            {
                return;
            }
        }
        _pendingHoldFrom = null;
        if (welcome.Pet is null)
        {
            // The pets show: the welcomer is chosen now and the floor wait starts now, in pet time.
            var chosen = Welcomer();
            var until = petNow + EncounterSession.FloorWait;
            if (chosen is null)
            {
                DropWelcome();
            }
            else
            {
                _pendingWelcome = (chosen, until);
            }
            Write($"presence: welcome by {chosen ?? "no pet"} now that the pets show");
            if (chosen is null)
            {
                return;
            }
            welcome = (chosen, until);
        }
        var entry = _entries.FirstOrDefault(candidate => candidate.Id == welcome.Pet && !candidate.Failed);
        if (entry is null)
        {
            DropWelcome();
            return;
        }
        try
        {
            var today = wiring.WallClock.UtcNow;
            var morningSaidToday = _lastMorningWelcome is { } last && wiring.WallClock.IsSameLocalDay(last, today);
            if (Say(entry.Id, SpeechEvent.WelcomedBack, isFirstReturnToday: !morningSaidToday) is null)
            {
                return;
            }
            DropWelcome();
            if (DayPart.FromHour(entry.Controller.Hour) == DayPart.Morning && !morningSaidToday)
            {
                _lastMorningWelcome = today;
            }
        }
        catch (Exception error)
        {
            DropWelcome();
            var what = $"{error.GetType().Name}: {error.Message}";
            _errors.Report($"welcome|{error.GetType().Name}", FormattableString.Invariant($"presence: welcome dropped after an error ({what})"));
        }
    }

    /// <summary>Forgets the welcome still to be said, and with it its hold on a pending cover (p3-6 approval minor).
    /// </summary>
    private void DropWelcome()
    {
        _pendingWelcome = null;
        _pendingHoldFrom = null;
    }
}

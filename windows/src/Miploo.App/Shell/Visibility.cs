using Miploo.App.Platform;

namespace Miploo.App.Shell;

/// <summary>A change of the pets' visibility: hidden (with the reason of the sample that hid them) or shown again
/// (<see cref="FullScreenCover.None"/>), with the deciding sample's log detail when hidden. <paramref name="ByUser"/>:
/// the user's Hide/Show Pets made the change, not a sample.</summary>
public readonly record struct VisibilityChange(bool IsHidden, FullScreenCover Reason, string? Detail = null,
                                               bool ByUser = false);

/// <summary>Whether the pets step out of the way of a full-screen app on the primary monitor (the Mac's panels never
/// show over one, Swift PetWindow.swift:3-4, :16-17). Pure: the watch and the time come in.</summary>
/// <remarks>
/// <para>Sampled at most once a second (<see cref="Interval"/>, as the presence monitor is). The debounce is
/// asymmetric: the pets hide at the first covered sample of the shell's states, and at the
/// <see cref="HideAfterSameWindow"/>th sample in a row of the same foreground window covering the monitor (p3-6 review
/// I3: Alt-Tab and other full-monitor overlays change window every moment, so they never hide the pets), so they are
/// over a video or a game for one to two seconds; they come back only after <see cref="ShowAfter"/> uncovered samples in a row, so a one-sample gap (a game
/// switching display modes, a notification or a launcher taking the foreground for a moment) does not flash them over
/// the full-screen app. The cost is that they return one to two seconds after it ends.</para>
/// <para>A watch that throws is "not covered" (a Windows rule: a failing query must never hide the pets for good),
/// and the error goes to the caller, which logs it once.</para>
/// <para>The user's Hide Pets (the <c>isHidden</c> setting, <see cref="SetHiddenByUser"/>) is a second, separate
/// reason: the pets are hidden while either applies and shown only when neither does. A sample keeps counting while
/// the user has them hidden, so the cover's own state is always current; only the combined state is reported.</para>
/// <para>Not thread-safe: the UI thread only.</para>
/// </remarks>
public sealed class Visibility
{
    /// <summary>Least time between two samples, in seconds.</summary>
    public const double Interval = 1;

    /// <summary>Uncovered samples in a row that bring the pets back.</summary>
    public const int ShowAfter = 2;

    /// <summary>Samples in a row of the same foreground window covering the monitor that hide the pets.</summary>
    public const int HideAfterSameWindow = 2;

    private readonly Func<FullScreenReading> _watch;
    private readonly Action<Exception>? _onError;
    private readonly Func<bool>? _locked;
    private readonly Func<FullScreenReading, string?>? _describe;
    private double? _lastSample;
    private int _uncovered;
    /// <summary>The foreground window that covered at the last sample, how many samples in a row it did, and when it
    /// was last counted.</summary>
    private (long? Window, int Count, double CountedAt)? _covering;
    private long _samples;

    /// <param name="watch">Reads the cover now; may throw.</param>
    /// <param name="onError">Hears a watch (or a lock or describe source) that threw.</param>
    /// <param name="locked">The session is locked; read only when the foreground is unknown. None: never.</param>
    /// <param name="describe">The log detail of the reading that hides the pets (the Windows watch reads the exe
    /// name then); none: the reading's own detail.</param>
    public Visibility(Func<FullScreenReading> watch, Action<Exception>? onError = null, Func<bool>? locked = null,
                      Func<FullScreenReading, string?>? describe = null)
    {
        ArgumentNullException.ThrowIfNull(watch);
        _watch = watch;
        _onError = onError;
        _locked = locked;
        _describe = describe;
    }

    /// <summary>The pets are out of the way: covered, or hidden by the user.</summary>
    public bool IsHidden => Covered || HiddenByUser;

    /// <summary>A full-screen app covers the primary monitor (the samples' own state).</summary>
    public bool Covered { get; private set; }

    /// <summary>The user hid the pets (Hide Pets / Hide All Pets).</summary>
    public bool HiddenByUser { get; private set; }

    /// <summary>The user hid (<paramref name="hidden"/>) or showed the pets. Returns the change of
    /// <see cref="IsHidden"/>, or null when the other reason keeps it as it was.</summary>
    public VisibilityChange? SetHiddenByUser(bool hidden)
    {
        if (hidden == HiddenByUser)
        {
            return null;
        }
        var was = IsHidden;
        HiddenByUser = hidden;
        return IsHidden == was ? null : new VisibilityChange(IsHidden, FullScreenCover.None, ByUser: true);
    }

    /// <summary>Shown, but the last sample was a foreground window covering the monitor that has not covered long
    /// enough to hide: the pets probably hide at the next sample. The held welcome waits on it.</summary>
    public bool CoverPending => !IsHidden && _covering is { Count: > 0 };

    /// <summary>Samples read so far (the throttled ones not counted), to count samples across calls.</summary>
    public long Samples => _samples;

    /// <summary>Why the cover hid them; <see cref="FullScreenCover.None"/> while not covered.</summary>
    public FullScreenCover Reason { get; private set; }

    /// <summary>Reads the watch unless it was read less than <see cref="Interval"/> ago (a clock that went back reads
    /// at once; <paramref name="force"/> always reads). Returns the change, or null for none.</summary>
    public VisibilityChange? Sample(double now, bool force = false)
    {
        if (!force && _lastSample is { } last && now - last < Interval && now >= last)
        {
            return null;
        }
        _lastSample = now;
        var reading = Read();
        // p3-6 re-review R1: a sample that cannot see (the lock) is no information: the state, the uncovered count
        // and the same-window count all stay as they are, so a lock during a cover neither shows the pets nor starts
        // the cover over; after the unlock the full-screen app's next sample continues the count.
        _samples++;
        if (reading.Cover == FullScreenCover.None && reading.SeesNothing(ReadLocked()))
        {
            return null;
        }
        var cover = reading.Cover;
        // The same window counts again only a full interval after it was last counted, so a forced sample right after
        // a sample (the return's fresh look) cannot confirm a passing window such as Alt-Tab.
        _covering = cover != FullScreenCover.ForegroundCoversMonitor
            ? null
            : _covering is not { } previous || previous.Window != reading.Window
                ? (reading.Window, 1, now)
                : now - previous.CountedAt >= Interval || now < previous.CountedAt
                    ? (reading.Window, previous.Count + 1, now)
                    : previous;
        if (cover != FullScreenCover.None)
        {
            _uncovered = 0;
            if (Covered || _covering is { Count: < HideAfterSameWindow })
            {
                return null;
            }
            Covered = true;
            Reason = cover;
            // Already hidden by the user: no change to report (and no detail to ask for).
            return HiddenByUser ? null : new VisibilityChange(true, cover, Describe(reading));
        }
        if (!Covered)
        {
            return null;
        }
        _uncovered++;
        if (_uncovered < ShowAfter)
        {
            return null;
        }
        _uncovered = 0;
        Covered = false;
        Reason = FullScreenCover.None;
        return HiddenByUser ? null : new VisibilityChange(false, FullScreenCover.None);
    }

    private bool ReadLocked()
    {
        try
        {
            return _locked?.Invoke() ?? false;
        }
        catch (Exception error)
        {
            _onError?.Invoke(error);
            return false;
        }
    }

    private string? Describe(FullScreenReading reading)
    {
        if (_describe is null)
        {
            return reading.Detail;
        }
        try
        {
            return _describe(reading);
        }
        catch (Exception error)
        {
            _onError?.Invoke(error);
            return reading.Detail;
        }
    }

    private FullScreenReading Read()
    {
        try
        {
            return _watch();
        }
        catch (Exception error)
        {
            _onError?.Invoke(error);
            return FullScreenReading.Of(FullScreenCover.None);
        }
    }
}

/// <summary><c>--demo-fullscreen &lt;s&gt;</c> (a Windows option, no Mac counterpart): the primary monitor counts as
/// covered from that many seconds after launch for <see cref="Duration"/> seconds, so the hiding can be checked
/// without a full-screen app.</summary>
public static class FullScreenDemo
{
    /// <summary>How long the demo covers, in seconds.</summary>
    public const double Duration = 5;

    /// <summary>The watch the coordinator reads: <see cref="FullScreenCover.Demo"/> while the demo covers, the real
    /// watch otherwise (and always without a demo).</summary>
    public static Func<FullScreenReading> Watch(IFullScreenWatch real, double? at, double launchTime, Func<double> clock)
    {
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(clock);
        if (at is not { } start)
        {
            return real.Read;
        }
        return () =>
        {
            var since = clock() - launchTime;
            return since >= start && since < start + Duration ? FullScreenReading.Of(FullScreenCover.Demo) : real.Read();
        };
    }
}

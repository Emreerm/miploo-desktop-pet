using Miploo.App.Platform;

namespace Miploo.App.Shell;

/// <summary>A change of the pets' visibility: hidden (with the reason of the sample that hid them) or shown again
/// (<see cref="FullScreenCover.None"/>), with the deciding sample's log detail when hidden.</summary>
public readonly record struct VisibilityChange(bool IsHidden, FullScreenCover Reason, string? Detail = null);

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
    private double? _lastSample;
    private int _uncovered;
    /// <summary>The foreground window that covered at the last sample, and how many samples in a row it did.</summary>
    private (long? Window, int Count)? _covering;

    /// <param name="watch">Reads the cover now; may throw.</param>
    /// <param name="onError">Hears a watch that threw.</param>
    public Visibility(Func<FullScreenReading> watch, Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(watch);
        _watch = watch;
        _onError = onError;
    }

    /// <summary>The pets are out of the way.</summary>
    public bool IsHidden { get; private set; }

    /// <summary>Why they hid; <see cref="FullScreenCover.None"/> while shown.</summary>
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
        var cover = reading.Cover;
        _covering = cover != FullScreenCover.ForegroundCoversMonitor
            ? null
            : _covering is { } previous && previous.Window == reading.Window ? (reading.Window, previous.Count + 1) : (reading.Window, 1);
        if (cover != FullScreenCover.None)
        {
            _uncovered = 0;
            if (IsHidden || _covering is { Count: < HideAfterSameWindow })
            {
                return null;
            }
            IsHidden = true;
            Reason = cover;
            return new VisibilityChange(true, cover, reading.Detail);
        }
        if (!IsHidden)
        {
            return null;
        }
        _uncovered++;
        if (_uncovered < ShowAfter)
        {
            return null;
        }
        _uncovered = 0;
        IsHidden = false;
        Reason = FullScreenCover.None;
        return new VisibilityChange(false, FullScreenCover.None);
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

using Miploo.App.Platform;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>One presence sample (Swift <c>PresenceMonitor.Reading</c>, PresenceMonitor.swift:13-20).</summary>
/// <param name="Hour">The local hour 0-23.</param>
/// <param name="IsAway">The user counts as away (<see cref="PresenceRules"/>).</param>
/// <param name="Change">What this sample changed.</param>
public readonly record struct PresenceReading(int Hour, bool IsAway, PresenceRules.Change Change)
{
    public DayPart DayPart => DayPart.FromHour(Hour);
}

/// <summary>Whether the user is at the computer and the local hour, sampled at most once a second (Swift
/// <c>PresenceMonitor</c>). It owns no timer: <see cref="PetCoordinator"/> samples it from the pets' shared tick, so
/// nothing samples while no pet runs. Pure: the idle time, the hour and the times passed in are all injected.</summary>
/// <remarks>Windows addition: a source that throws is a sample that changes nothing, as a non-finite idle time is for
/// <see cref="PresenceRules.Update"/> (the Swift sources cannot throw); the hour then stays the last one read. Not
/// thread-safe: UI thread only.</remarks>
public sealed class PresenceMonitor
{
    /// <summary>Seconds between two samples (Swift <c>interval</c>, :11).</summary>
    public const double Interval = 1;

    /// <summary>Seconds the session must stay locked before it counts as away. A Windows addition with no Mac origin
    /// (p3-5 review I3(b)): on the Mac the idle time alone decides, but on Windows input on the lock screen or a UAC
    /// prompt can reset the idle time, so a locked session could never read as away, and nobody sees the pets then.
    /// The minimum keeps a UAC prompt (the same secure desktop, a few seconds) from putting the pets to sleep and then
    /// welcoming the user back. An app constant, not a <see cref="PresenceRules"/> one: the core rules stay the Mac's.
    /// </summary>
    public const double LockedAwayAfter = 10;

    private readonly Func<double> _idleSeconds;
    private readonly Func<int> _localHour;
    private readonly Action<Exception>? _onError;
    private readonly Func<bool>? _locked;
    private readonly PresenceRules _rules = new();
    private double? _lastSampled;
    private double? _lockedSince;

    /// <param name="idleSeconds">Seconds since the last input.</param>
    /// <param name="localHour">The local hour 0-23.</param>
    /// <param name="onError">Hears a source that threw.</param>
    /// <param name="locked">The session is locked (<see cref="IPlatform.SessionLocked"/>); none: never.</param>
    public PresenceMonitor(Func<double> idleSeconds, Func<int> localHour, Action<Exception>? onError = null,
                           Func<bool>? locked = null)
    {
        ArgumentNullException.ThrowIfNull(idleSeconds);
        ArgumentNullException.ThrowIfNull(localHour);
        _idleSeconds = idleSeconds;
        _localHour = localHour;
        _onError = onError;
        _locked = locked;
        // :31 Before the first sample: the current hour with the user present.
        Current = new PresenceReading(ReadHour(12), false, PresenceRules.Change.None);
    }

    /// <summary>The system's sources, or the scripted ones the launch options ask for (Swift
    /// <c>init(demo:launchTime:clock:)</c>, :35-44).</summary>
    /// <param name="launchTime">The monotonic time the coordinator was made (Swift <c>launch</c>).</param>
    /// <param name="clock">The monotonic clock (Swift <c>CACurrentMediaTime</c>).</param>
    /// <param name="locked">The session lock; the scripted presence of the demo options ignores it.</param>
    public static PresenceMonitor Make(PresenceDemo demo, IIdleTime idle, IWallClock wall, double launchTime,
                                       Func<double> clock, Action<Exception>? onError = null, Func<bool>? locked = null)
    {
        ArgumentNullException.ThrowIfNull(idle);
        ArgumentNullException.ThrowIfNull(wall);
        ArgumentNullException.ThrowIfNull(clock);
        Func<double> idleSeconds = demo.AwayAfter is { } away
            ? () => demo.IdleSeconds(clock() - launchTime, away)
            : () => idle.SecondsSinceLastInput;
        Func<int> hour = demo.Hour is { } fixedHour ? () => fixedHour : () => wall.Local(wall.UtcNow).Hour;
        return new PresenceMonitor(idleSeconds, hour, onError, demo.AwayAfter is null ? locked : null);
    }

    /// <summary>The session lock as last read (false before the first sample, without a lock source, in the demo,
    /// and when the source threw). The full-screen visibility uses it (p3-6 re-review R1).</summary>
    public bool IsLocked { get; private set; }

    /// <summary>The latest reading.</summary>
    public PresenceReading Current { get; private set; }

    /// <summary>Samples when a second has passed since the last sample, the clock went back, or
    /// <paramref name="force"/>; returns the new reading, else null (Swift <c>sample(now:force:)</c>, :47-53).</summary>
    public PresenceReading? Sample(double now, bool force = false)
    {
        if (!force && _lastSampled is { } last && now - last < Interval && now >= last)
        {
            return null;
        }
        _lastSampled = now;
        var change = _rules.Update(WithLock(ReadIdle(), now));
        Current = new PresenceReading(ReadHour(Current.Hour), _rules.IsAway, change);
        return Current;
    }

    /// <summary>The idle time the rules see once the lock is counted (Windows addition, see
    /// <see cref="LockedAwayAfter"/>). Locked long enough: at least the away threshold, so away whatever the idle time.
    /// Locked at all while away: at least the back threshold, so back needs the session unlocked.</summary>
    private double WithLock(double idle, double now)
    {
        IsLocked = ReadLocked();
        if (!IsLocked)
        {
            _lockedSince = null;
            return idle;
        }
        // A clock that went back restarts the count.
        if (_lockedSince is not { } since || now < since)
        {
            since = now;
            _lockedSince = since;
        }
        if (now - since >= LockedAwayAfter)
        {
            return double.IsFinite(idle) ? Math.Max(idle, PresenceRules.AwayAfter) : PresenceRules.AwayAfter;
        }
        return _rules.IsAway && double.IsFinite(idle) ? Math.Max(idle, PresenceRules.BackBelow) : idle;
    }

    private bool ReadLocked()
    {
        if (_locked is null)
        {
            return false;
        }
        try
        {
            return _locked();
        }
        catch (Exception error)
        {
            _onError?.Invoke(error);
            return false;
        }
    }

    private double ReadIdle()
    {
        try
        {
            return _idleSeconds();
        }
        catch (Exception error)
        {
            _onError?.Invoke(error);
            return double.NaN;
        }
    }

    private int ReadHour(int fallback)
    {
        try
        {
            var hour = _localHour();
            return hour is >= 0 and <= 23 ? hour : fallback;
        }
        catch (Exception error)
        {
            _onError?.Invoke(error);
            return fallback;
        }
    }
}

/// <summary><c>--demo-away &lt;s&gt;</c>, <c>--demo-back &lt;s&gt;</c> and <c>--demo-hour &lt;0-23&gt;</c>: a scripted
/// presence for checking (Swift <c>PresenceDemo</c>, PresenceMonitor.swift:63-86). The user counts as away from
/// <see cref="AwayAfter"/> seconds after launch until <see cref="BackAfter"/> (never back without it).</summary>
public readonly record struct PresenceDemo
{
    /// <summary>Values the Swift drops are dropped: negative or non-finite seconds, a back time without an away
    /// time, an hour that is not a whole number from 0 to 23.</summary>
    public PresenceDemo(double? awayAfter = null, double? backAfter = null, double? hour = null)
    {
        AwayAfter = awayAfter is { } away && double.IsFinite(away) && away >= 0 ? away : null;
        BackAfter = AwayAfter is null ? null : backAfter is { } back && double.IsFinite(back) && back >= 0 ? back : null;
        Hour = hour is { } h && double.IsFinite(h) && h is >= 0 and <= 23 && Math.Round(h) == h ? (int)h : null;
    }

    public double? AwayAfter { get; }

    public double? BackAfter { get; }

    public int? Hour { get; }

    /// <summary>Idle seconds as the script has them: none before <paramref name="awayAt"/> and once back, the away
    /// threshold and more in between.</summary>
    public double IdleSeconds(double sinceLaunch, double awayAt)
    {
        if (!(sinceLaunch >= awayAt))
        {
            return 0;
        }
        if (BackAfter is { } back && sinceLaunch >= back)
        {
            return 0;
        }
        return PresenceRules.AwayAfter + (sinceLaunch - awayAt);
    }
}

/// <summary>What the coordinator needs for presence and the time of day.</summary>
/// <param name="WallClock">The wall clock: the hour and "today" for the morning welcome.</param>
/// <param name="Demo">The scripted presence of <c>--demo-away</c>/<c>--demo-back</c>/<c>--demo-hour</c>.</param>
public sealed record PresenceWiring(IWallClock WallClock, PresenceDemo Demo = default);

namespace Miploo.App.Platform;

/// <summary>Wall-clock time for the hour of the day and "the same local day" (Swift <c>Date()</c> with
/// <c>Calendar.current</c>). Injected, so tests never read real time. Not the monotonic clock: it may jump (a clock
/// change, a time-zone change).</summary>
public interface IWallClock
{
    /// <summary>The current instant in UTC.</summary>
    DateTime UtcNow { get; }

    /// <summary>The current time zone (Swift <c>Calendar.current.timeZone</c>, read at every use).</summary>
    TimeZoneInfo Zone { get; }
}

public static class WallClockExtensions
{
    /// <summary>The local time of <paramref name="utc"/> in the clock's current zone.</summary>
    public static DateTime Local(this IWallClock clock, DateTime utc)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), clock.Zone);
    }

    /// <summary>Swift <c>Calendar.current.isDate(a, inSameDayAs: b)</c>: both instants fall on the same local date in
    /// the clock's current zone (each converted with that zone's offset at its own instant).</summary>
    public static bool IsSameLocalDay(this IWallClock clock, DateTime utcA, DateTime utcB) =>
        clock.Local(utcA).Date == clock.Local(utcB).Date;
}

/// <summary>The system's wall clock. The zone is re-read each time (<see cref="TimeZoneInfo.ClearCachedData"/>), as
/// .NET caches the local zone for the life of the process and the Mac's <c>Calendar.current</c> follows a zone change;
/// the presence monitor reads it at most once a second.</summary>
public sealed class SystemWallClock : IWallClock
{
    public DateTime UtcNow => DateTime.UtcNow;

    public TimeZoneInfo Zone
    {
        get
        {
            TimeZoneInfo.ClearCachedData();
            return TimeZoneInfo.Local;
        }
    }
}

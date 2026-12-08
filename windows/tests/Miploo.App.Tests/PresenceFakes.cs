using Miploo.App.Platform;

namespace Miploo.App.Tests;

/// <summary>Idle time set by the test; can be made to throw.</summary>
internal sealed class FakeIdleTime : IIdleTime
{
    public double Seconds { get; set; }

    public bool Throws { get; set; }

    public double SecondsSinceLastInput =>
        Throws ? throw new InvalidOperationException("idle time broke") : Seconds;
}

/// <summary>A wall clock set by the test, in a fixed-offset zone (UTC+3 unless given).</summary>
internal sealed class FakeWallClock : IWallClock
{
    public static readonly TimeZoneInfo Istanbul =
        TimeZoneInfo.CreateCustomTimeZone("Test+3", TimeSpan.FromHours(3), "Test+3", "Test+3");

    /// <param name="local">The local time to start at, in <paramref name="zone"/>.</param>
    public FakeWallClock(DateTime local, TimeZoneInfo? zone = null)
    {
        Zone = zone ?? Istanbul;
        UtcNow = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zone);
    }

    public DateTime UtcNow { get; set; }

    public TimeZoneInfo Zone { get; set; }

    /// <summary>The local time now.</summary>
    public DateTime Local => this.Local(UtcNow);

    /// <summary>Sets the clock to <paramref name="local"/> in the current zone.</summary>
    public void SetLocal(DateTime local) =>
        UtcNow = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zone);
}

/// <summary>A full-screen watch set by the test; counts its reads and can be made to throw.</summary>
internal sealed class FakeFullScreenWatch : IFullScreenWatch
{
    public FullScreenCover Value { get; set; }

    public bool Throws { get; set; }

    public int Reads { get; private set; }

    public FullScreenCover Cover
    {
        get
        {
            Reads++;
            return Throws ? throw new InvalidOperationException("full-screen watch broke") : Value;
        }
        set => Value = value;
    }

    /// <summary>The deciding window that <see cref="Read"/> reports with a foreground cover.</summary>
    public long? Window { get; set; }

    /// <summary>The log detail that <see cref="Read"/> reports with a cover.</summary>
    public string? Detail { get; set; }

    /// <summary>The foreground window could not be read (the lock: no foreground on the user's desktop).</summary>
    public bool ForegroundUnknown { get; set; }

    /// <summary>The shell's state the reading reports.</summary>
    public UserNotificationState? Notification { get; set; } = UserNotificationState.AcceptsNotifications;

    /// <summary>How many times the detail was asked for.</summary>
    public int Describes { get; private set; }

    public FullScreenReading Read()
    {
        var cover = Cover;
        return new FullScreenReading(cover, cover == FullScreenCover.ForegroundCoversMonitor ? Window : null,
            cover == FullScreenCover.None ? null : Detail, ForegroundUnknown, Notification);
    }

    public string? Describe(FullScreenReading reading)
    {
        Describes++;
        return reading.Detail;
    }

    /// <summary>What Windows reports while the session is locked: no foreground window (or, with
    /// <paramref name="lockAppInFront"/>, the LockApp CoreWindow: a shell class, so no cover), nobody present.</summary>
    public void Locked(bool lockAppInFront = false)
    {
        Value = FullScreenCover.None;
        ForegroundUnknown = !lockAppInFront;
        Notification = UserNotificationState.NotPresent;
    }

    /// <summary>The usual readings again.</summary>
    public void Unlocked(FullScreenCover cover = FullScreenCover.None, long? window = null)
    {
        Value = cover;
        Window = window;
        ForegroundUnknown = false;
        Notification = UserNotificationState.AcceptsNotifications;
    }
}

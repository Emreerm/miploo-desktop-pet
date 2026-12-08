using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Tests;

/// <summary>The presence monitor (Swift <c>PresenceMonitor</c>), the demo script, the Win32 idle arithmetic and the
/// wall clock's "same local day", all with injected sources.</summary>
public sealed class PresenceMonitorTests
{
    private double _idle;
    private int _hour = 15;
    private bool _locked;
    private bool _lockThrows;

    private PresenceMonitor Make(List<Exception>? errors = null) =>
        new(() => _idle, () => _hour, errors is null ? null : errors.Add,
            () => _lockThrows ? throw new InvalidOperationException("lock broke") : _locked);

    /// <summary>p3-5 review I3(b), a Windows addition with no Mac origin: a locked session (or the secure desktop)
    /// counts as away once it has lasted <see cref="PresenceMonitor.LockedAwayAfter"/>, whatever the idle time; back
    /// needs the session unlocked and the idle time below the back threshold.</summary>
    [Fact]
    public void ALockLongerThanTenSecondsIsAwayAndBackNeedsUnlockAndInput()
    {
        var monitor = Make();
        var now = 0.0;
        PresenceReading Next()
        {
            now += 1;
            return monitor.Sample(now)!.Value;
        }

        Assert.Equal(10, PresenceMonitor.LockedAwayAfter);
        Next();
        _locked = true;
        var lockedAt = now + 1;
        while (now + 1 - lockedAt < PresenceMonitor.LockedAwayAfter)
        {
            Assert.Equal(PresenceRules.Change.None, Next().Change);
        }
        Assert.Equal(PresenceRules.Change.WentAway, Next().Change);
        Assert.Equal(PresenceMonitor.LockedAwayAfter, now - lockedAt);
        // Idle 0 while locked (input on the lock screen) is not back.
        for (var second = 0; second < 30; second++)
        {
            Assert.Equal(PresenceRules.Change.None, Next().Change);
        }
        Assert.True(monitor.Current.IsAway);

        // Unlocked but no input since the lock: still away.
        _idle = 40;
        _locked = false;
        Assert.Equal(PresenceRules.Change.None, Next().Change);
        _idle = 0;
        Assert.Equal(PresenceRules.Change.CameBack, Next().Change);
    }

    /// <summary>A lock shorter than the minimum (a UAC prompt) changes nothing, and a new lock starts counting again.
    /// </summary>
    [Fact]
    public void AShortLockChangesNothingAndEachLockCountsFromItsStart()
    {
        var monitor = Make();
        var now = 0.0;
        for (var round = 0; round < 3; round++)
        {
            _locked = true;
            for (var second = 0; second < PresenceMonitor.LockedAwayAfter - 1; second++)
            {
                now += 1;
                Assert.Equal(PresenceRules.Change.None, monitor.Sample(now)!.Value.Change);
            }
            _locked = false;
            now += 1;
            Assert.Equal(PresenceRules.Change.None, monitor.Sample(now)!.Value.Change);
        }
        Assert.False(monitor.Current.IsAway);
    }

    /// <summary>A lock source that throws reads as not locked and is reported.</summary>
    [Fact]
    public void AFailingLockSourceReadsAsNotLocked()
    {
        var errors = new List<Exception>();
        var monitor = Make(errors);
        _lockThrows = true;
        for (var second = 1; second <= 20; second++)
        {
            Assert.Equal(PresenceRules.Change.None, monitor.Sample(second)!.Value.Change);
        }
        Assert.Equal(20, errors.Count);
    }

    /// <summary>The scripted presence of the demo options ignores the lock.</summary>
    [Fact]
    public void TheDemoIgnoresTheLock()
    {
        var clock = 0.0;
        var monitor = PresenceMonitor.Make(new PresenceDemo(1000), new LockedIdle(), new FakeWallClock(new DateTime(2026, 12, 8, 15, 0, 0)),
            0, () => clock, locked: () => true);
        for (clock = 1; clock <= 30; clock++)
        {
            Assert.Equal(PresenceRules.Change.None, monitor.Sample(clock)!.Value.Change);
        }
    }

    private sealed class LockedIdle : IIdleTime
    {
        public double SecondsSinceLastInput => 0;
    }

    /// <summary>The Win32 input-desktop reading: another desktop's name, or access denied opening it, is locked; any
    /// other failure is not.</summary>
    [Theory]
    [InlineData(true, 0, "Default", false)]
    [InlineData(true, 0, "default", false)]
    [InlineData(true, 0, "Winlogon", true)]
    [InlineData(true, 0, "Screen-saver", true)]
    [InlineData(true, 0, null, false)]
    [InlineData(false, 5, null, true)]
    [InlineData(false, 6, null, false)]
    [InlineData(false, 0, null, false)]
    public void TheInputDesktopRule(bool opened, int error, string? name, bool locked) =>
        Assert.Equal(locked, InputDesktop.IsLocked(opened, error, name));

    /// <summary>p3-6 re-review (c): an open that fails with another error than access denied is unexpected; each
    /// distinct code is reported once.</summary>
    [Fact]
    public void AnUnexpectedOpenErrorIsReportedOncePerCode()
    {
        var errors = new InputDesktop.UnexpectedErrors();
        Assert.False(errors.FirstSighting(opened: true, 0));
        Assert.False(errors.FirstSighting(opened: false, InputDesktop.AccessDenied));
        Assert.True(errors.FirstSighting(opened: false, 6));
        Assert.False(errors.FirstSighting(opened: false, 6));
        Assert.True(errors.FirstSighting(opened: false, 1450));
        Assert.False(errors.FirstSighting(opened: false, 1450));
        Assert.False(errors.FirstSighting(opened: false, 6));
    }

    /// <summary>The monitor reports the lock it read last, for the full-screen visibility (p3-6 re-review R1).
    /// </summary>
    [Fact]
    public void TheMonitorReportsTheLockItReadLast()
    {
        var monitor = Make();
        Assert.False(monitor.IsLocked);
        _locked = true;
        Assert.False(monitor.IsLocked);
        monitor.Sample(1);
        Assert.True(monitor.IsLocked);
        _lockThrows = true;
        monitor.Sample(2);
        Assert.False(monitor.IsLocked);
    }

    [Fact]
    public void BeforeTheFirstSampleTheHourIsReadAndTheUserIsPresent()
    {
        _hour = 7;
        var monitor = Make();
        Assert.Equal(new PresenceReading(7, false, PresenceRules.Change.None), monitor.Current);
        Assert.Equal(DayPart.Morning, monitor.Current.DayPart);
    }

    /// <summary>Swift :47-53: at most once a second; force samples at once; a clock that went back samples.</summary>
    [Fact]
    public void SamplesAtMostOnceASecond()
    {
        var monitor = Make();
        Assert.NotNull(monitor.Sample(100));
        _hour = 16;
        Assert.Null(monitor.Sample(100.5));
        Assert.Null(monitor.Sample(100.999));
        Assert.Equal(15, monitor.Current.Hour);
        Assert.Equal(16, monitor.Sample(101)?.Hour);
        Assert.NotNull(monitor.Sample(101.2, force: true));
        Assert.NotNull(monitor.Sample(50));
        Assert.Null(monitor.Sample(50.5));
    }

    /// <summary>Thresholds only from <see cref="PresenceRules"/>: away at 300 s, back below 5 s.</summary>
    [Fact]
    public void AwayAndBackFollowThePresenceRules()
    {
        var monitor = Make();
        var now = 0.0;
        PresenceReading Next(double idle)
        {
            _idle = idle;
            now += 1;
            return monitor.Sample(now)!.Value;
        }

        Assert.Equal(PresenceRules.Change.None, Next(PresenceRules.AwayAfter - 0.01).Change);
        Assert.Equal(PresenceRules.Change.WentAway, Next(PresenceRules.AwayAfter).Change);
        Assert.True(monitor.Current.IsAway);
        Assert.Equal(PresenceRules.Change.None, Next(PresenceRules.AwayAfter + 60).Change);
        Assert.Equal(PresenceRules.Change.None, Next(PresenceRules.BackBelow).Change);
        Assert.True(monitor.Current.IsAway);
        Assert.Equal(PresenceRules.Change.CameBack, Next(PresenceRules.BackBelow - 0.01).Change);
        Assert.False(monitor.Current.IsAway);
        Assert.Equal(PresenceRules.Change.None, Next(0).Change);
    }

    /// <summary>Windows addition: a source that throws is a sample that changes nothing (as a non-finite idle time
    /// is for the rules); the hour stays the last one read, and the error is reported.</summary>
    [Fact]
    public void AFailingSourceChangesNothing()
    {
        var errors = new List<Exception>();
        var throwIdle = false;
        var throwHour = false;
        var monitor = new PresenceMonitor(
            () => throwIdle ? throw new InvalidOperationException("idle") : _idle,
            () => throwHour ? throw new InvalidOperationException("hour") : _hour,
            errors.Add);
        _idle = 1000;
        Assert.True(monitor.Sample(1)!.Value.IsAway);

        throwIdle = true;
        throwHour = true;
        var reading = monitor.Sample(2)!.Value;

        Assert.True(reading.IsAway);
        Assert.Equal(PresenceRules.Change.None, reading.Change);
        Assert.Equal(15, reading.Hour);
        Assert.Equal(2, errors.Count);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(24)]
    public void AnHourOutsideTheDayKeepsTheLastOne(int hour)
    {
        var monitor = Make();
        _hour = hour;
        Assert.Equal(15, monitor.Sample(1)!.Value.Hour);
    }

    /// <summary>Swift <c>PresenceDemo.init</c> (:69-76): what is dropped.</summary>
    [Fact]
    public void TheDemoDropsWhatTheMacDrops()
    {
        Assert.Equal((5.0, 10.0, 7), Parts(new PresenceDemo(5, 10, 7)));
        Assert.Equal((null, null, null), Parts(new PresenceDemo(-1, 10, 24)));
        Assert.Equal((null, null, null), Parts(new PresenceDemo(double.NaN, double.PositiveInfinity, 7.5)));
        // A back time needs an away time.
        Assert.Equal((null, null, 0), Parts(new PresenceDemo(null, 10, 0)));
        Assert.Equal((0.0, null, 23), Parts(new PresenceDemo(0, -3, 23)));
        Assert.Equal((null, null, null), Parts(default));

        static (double?, double?, int?) Parts(PresenceDemo demo) => (demo.AwayAfter, demo.BackAfter, demo.Hour);
    }

    /// <summary>Swift <c>idleSeconds(sinceLaunch:awayAt:)</c> (:80-85).</summary>
    [Fact]
    public void TheDemoScriptsTheIdleTime()
    {
        var demo = new PresenceDemo(awayAfter: 5, backAfter: 10);
        Assert.Equal(0, demo.IdleSeconds(4.9, 5));
        Assert.Equal(PresenceRules.AwayAfter, demo.IdleSeconds(5, 5));
        Assert.Equal(PresenceRules.AwayAfter + 4, demo.IdleSeconds(9, 5));
        Assert.Equal(0, demo.IdleSeconds(10, 5));
        Assert.Equal(PresenceRules.AwayAfter + 95, new PresenceDemo(awayAfter: 5).IdleSeconds(100, 5));
    }

    [Fact]
    public void MadeWithADemoItUsesTheScriptAndTheFixedHour()
    {
        var clock = 1000.0;
        var idle = new FakeIdleTime { Seconds = 0 };
        var wall = new FakeWallClock(new DateTime(2026, 12, 8, 15, 30, 0));
        var monitor = PresenceMonitor.Make(new PresenceDemo(awayAfter: 2, backAfter: 4, hour: 8), idle, wall,
            launchTime: clock, clock: () => clock);

        Assert.Equal(8, monitor.Current.Hour);
        clock += 2;
        Assert.Equal(PresenceRules.Change.WentAway, monitor.Sample(clock)!.Value.Change);
        clock += 2;
        Assert.Equal(PresenceRules.Change.CameBack, monitor.Sample(clock)!.Value.Change);
        Assert.Equal(8, monitor.Current.Hour);
    }

    [Fact]
    public void MadeWithoutADemoItReadsTheIdleTimeAndTheWallClocksLocalHour()
    {
        var idle = new FakeIdleTime { Seconds = 1000 };
        var wall = new FakeWallClock(new DateTime(2026, 12, 8, 23, 30, 0));
        var monitor = PresenceMonitor.Make(new PresenceDemo(), idle, wall, launchTime: 0, clock: () => 0);

        var reading = monitor.Sample(1)!.Value;

        Assert.True(reading.IsAway);
        Assert.Equal(23, reading.Hour);
        Assert.Equal(DayPart.Night, reading.DayPart);
        // A time-zone change moves the local hour.
        wall.Zone = TimeZoneInfo.Utc;
        Assert.Equal(20, monitor.Sample(2)!.Value.Hour);
    }

    /// <summary>The 32-bit tick count wraps after 49.7 days; the unsigned difference is right across the wrap.</summary>
    [Theory]
    [InlineData(10_000u, 4_000u, 6.0)]
    [InlineData(4_999u, uint.MaxValue - 5_000u, 10.0)]
    [InlineData(0u, uint.MaxValue, 0.001)]
    [InlineData(123u, 123u, 0.0)]
    [InlineData(400_000u, 100_000u, 300.0)]
    public void IdleTicksHandleTheWrap(uint now, uint last, double seconds)
    {
        Assert.Equal(seconds, IdleTicks.Seconds(now, last), 6);
    }

    /// <summary>Across the wrap the user stays present: no "away" from a tick count that went back to 0.</summary>
    [Fact]
    public void TheTickWrapDoesNotMakeTheUserAway()
    {
        uint nowTick = uint.MaxValue - 1_500;
        uint lastInput = uint.MaxValue - 2_000;
        var monitor = new PresenceMonitor(() => IdleTicks.Seconds(nowTick, lastInput), () => 12);
        Assert.False(monitor.Sample(1)!.Value.IsAway);

        unchecked
        {
            nowTick += 3_000; // past 2^32: now 1_499
        }
        Assert.Equal(1_499u, nowTick);
        var reading = monitor.Sample(2)!.Value;

        Assert.False(reading.IsAway);
        Assert.Equal(PresenceRules.Change.None, reading.Change);
    }

    /// <summary>Swift <c>Calendar.current.isDate(_:inSameDayAs:)</c>: local dates in the current zone.</summary>
    [Fact]
    public void TheSameLocalDayIsTheLocalDateInTheCurrentZone()
    {
        var wall = new FakeWallClock(new DateTime(2026, 12, 8, 8, 0, 0));
        var said = wall.UtcNow;

        wall.SetLocal(new DateTime(2026, 12, 8, 23, 59, 59));
        Assert.True(wall.IsSameLocalDay(said, wall.UtcNow));
        wall.SetLocal(new DateTime(2026, 12, 9, 0, 0, 0));
        Assert.False(wall.IsSameLocalDay(said, wall.UtcNow));
        // A clock set back to the day before is not the same day either.
        wall.SetLocal(new DateTime(2026, 12, 7, 9, 0, 0));
        Assert.False(wall.IsSameLocalDay(said, wall.UtcNow));
        // 08:00 at UTC+3 is 05:00 UTC; in a zone 5 hours behind UTC that instant is 00:00 on the same date.
        wall.Zone = TimeZoneInfo.CreateCustomTimeZone("Test-5", TimeSpan.FromHours(-5), "Test-5", "Test-5");
        wall.SetLocal(new DateTime(2026, 12, 8, 8, 30, 0));
        Assert.True(wall.IsSameLocalDay(said, wall.UtcNow));
    }

    [Fact]
    public void TheNearestFrameCentreWinsAndATieGoesToTheFirst()
    {
        (string, RectD)[] frames =
        [
            ("a", new RectD(0, 0, 100, 100)),
            ("b", new RectD(200, 0, 100, 100)),
            ("c", new RectD(400, 0, 100, 100)),
        ];
        Assert.Equal("c", PetCoordinator.Nearest(frames, new PointD(440, 300)));
        Assert.Equal("b", PetCoordinator.Nearest(frames, new PointD(260, -500)));
        // Exactly between a and b (centres 50 and 250): library order.
        Assert.Equal("a", PetCoordinator.Nearest(frames, new PointD(150, 50)));
        Assert.Equal("b", PetCoordinator.Nearest([frames[1], frames[0]], new PointD(150, 50)));
        Assert.Null(PetCoordinator.Nearest([], new PointD(0, 0)));
    }
}

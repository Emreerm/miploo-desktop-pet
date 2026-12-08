using Miploo.App.Platform;
using Miploo.App.Shell;

namespace Miploo.App.Tests;

/// <summary>When the pets get out of the way of a full-screen app (<see cref="Visibility"/>): sampled at most once a
/// second, hidden at the first covered sample, shown again after <see cref="Visibility.ShowAfter"/> uncovered samples
/// in a row, a failing watch read as "not covered".</summary>
public sealed class VisibilityTests
{
    private FullScreenCover _cover;
    private long? _window = 1;
    private int _reads;
    private bool _foregroundUnknown;
    private UserNotificationState? _notification = UserNotificationState.AcceptsNotifications;
    private bool _locked;
    private int _describes;

    private Visibility Make(List<Exception>? errors = null, bool describe = false) => new(() =>
    {
        _reads++;
        return new FullScreenReading(_cover, _cover == FullScreenCover.ForegroundCoversMonitor ? _window : null,
            _cover == FullScreenCover.None ? null : $"detail {_reads}", _foregroundUnknown, _notification);
    }, errors is null ? null : errors.Add, () => _locked,
        describe ? reading => $"described {++_describes}: {reading.Detail}" : null);

    // p3-6 re-review R1: a sample that cannot see (foreground unknown while the session is locked or the shell says
    // nobody is present) is no information: it keeps the state and both counts.

    /// <summary>Hidden, then the lock: no foreground and "not present" for a minute keep the pets hidden.</summary>
    [Theory]
    [InlineData(UserNotificationState.NotPresent, false)]
    [InlineData(UserNotificationState.AcceptsNotifications, true)]
    [InlineData(null, true)]
    public void ALockedSampleKeepsThePetsHidden(UserNotificationState? state, bool locked)
    {
        var visibility = Make();
        _cover = FullScreenCover.NotificationState;
        visibility.Sample(0);
        _cover = FullScreenCover.None;
        _foregroundUnknown = true;
        _notification = state;
        _locked = locked;
        for (var second = 1; second <= 60; second++)
        {
            Assert.Null(visibility.Sample(second));
        }
        Assert.True(visibility.IsHidden);
    }

    /// <summary>Shown, then the lock: the pets stay shown (no information is not a cover).</summary>
    [Fact]
    public void ALockedSampleKeepsThePetsShown()
    {
        var visibility = Make();
        _foregroundUnknown = true;
        _notification = UserNotificationState.NotPresent;
        _locked = true;
        for (var second = 0; second < 30; second++)
        {
            Assert.Null(visibility.Sample(second));
        }
        Assert.False(visibility.IsHidden);
    }

    /// <summary>No information neither advances nor resets the uncovered count: one uncovered sample, the lock, one
    /// more uncovered sample shows the pets.</summary>
    [Fact]
    public void ALockedSampleKeepsTheUncoveredCount()
    {
        var visibility = Make();
        _cover = FullScreenCover.NotificationState;
        visibility.Sample(0);
        _cover = FullScreenCover.None;
        Assert.Null(visibility.Sample(1));
        _foregroundUnknown = true;
        _notification = UserNotificationState.NotPresent;
        Assert.Null(visibility.Sample(2));
        Assert.Null(visibility.Sample(3));
        _foregroundUnknown = false;
        _notification = UserNotificationState.AcceptsNotifications;
        Assert.Equal(new VisibilityChange(false, FullScreenCover.None), visibility.Sample(4));
    }

    /// <summary>Nor the same-window count: the game's first sample, the lock, its second sample hides (the lock does
    /// not end the cover, so the game is still the same cover).</summary>
    [Fact]
    public void ALockedSampleKeepsTheSameWindowCount()
    {
        var visibility = Make();
        _cover = FullScreenCover.ForegroundCoversMonitor;
        _window = 5;
        Assert.Null(visibility.Sample(0));
        _cover = FullScreenCover.None;
        _foregroundUnknown = true;
        _notification = UserNotificationState.NotPresent;
        Assert.Null(visibility.Sample(1));
        _cover = FullScreenCover.ForegroundCoversMonitor;
        _foregroundUnknown = false;
        _notification = UserNotificationState.AcceptsNotifications;
        Assert.Equal(FullScreenCover.ForegroundCoversMonitor, visibility.Sample(2)?.Reason);
    }

    /// <summary>A foreground query that fails while the session is not locked and the shell state is normal still
    /// counts as uncovered, as before.</summary>
    [Theory]
    [InlineData(UserNotificationState.AcceptsNotifications)]
    [InlineData(null)]
    public void AnUnknownForegroundWhileUnlockedIsUncovered(UserNotificationState? state)
    {
        var visibility = Make();
        _cover = FullScreenCover.NotificationState;
        visibility.Sample(0);
        _cover = FullScreenCover.None;
        _foregroundUnknown = true;
        _notification = state;
        Assert.Null(visibility.Sample(1));
        Assert.NotNull(visibility.Sample(2));
        Assert.False(visibility.IsHidden);
    }

    /// <summary>p3-6 re-review R2: "not present" or the lock is no information whatever the foreground is (the
    /// LockApp CoreWindow can be in front while locked, a shell class that reads as no cover).</summary>
    [Theory]
    [InlineData(UserNotificationState.NotPresent, false)]
    [InlineData(UserNotificationState.AcceptsNotifications, true)]
    [InlineData(null, true)]
    public void NotPresentOrLockedWithAKnownForegroundKeepsTheState(UserNotificationState? state, bool locked)
    {
        var visibility = Make();
        _cover = FullScreenCover.NotificationState;
        visibility.Sample(0);
        _cover = FullScreenCover.None;
        _notification = state;
        _locked = locked;
        for (var second = 1; second <= 30; second++)
        {
            Assert.Null(visibility.Sample(second));
        }
        Assert.True(visibility.IsHidden);

        _notification = UserNotificationState.AcceptsNotifications;
        _locked = false;
        visibility.Sample(31);
        Assert.NotNull(visibility.Sample(32));
        _notification = state;
        _locked = locked;
        for (var second = 33; second <= 40; second++)
        {
            Assert.Null(visibility.Sample(second));
        }
        Assert.False(visibility.IsHidden);
    }

    /// <summary>A real cover in a locked sample still wins (a screen saver window covering the monitor).</summary>
    [Fact]
    public void ACoverInALockedSampleStillHides()
    {
        var visibility = Make();
        _locked = true;
        _notification = UserNotificationState.NotPresent;
        _cover = FullScreenCover.NotificationState;
        Assert.NotNull(visibility.Sample(0));
        Assert.True(visibility.IsHidden);
    }

    /// <summary>The (cached) lock is read on every sample that has no cover, whatever the foreground; a cover
    /// decides without it.</summary>
    [Fact]
    public void TheLockIsReadWhenNothingCovers()
    {
        var reads = 0;
        var cover = FullScreenCover.None;
        var visibility = new Visibility(() => new FullScreenReading(cover), locked: () => { reads++; return false; });
        visibility.Sample(0);
        visibility.Sample(1);
        Assert.Equal(2, reads);
        cover = FullScreenCover.NotificationState;
        visibility.Sample(2);
        Assert.Equal(2, reads);
    }

    /// <summary>A foreground cover seen once and not yet decided is "pending": the welcome waits on it (a return
    /// on the tick a full-screen app first shows up, such as unlocking into a game).</summary>
    [Fact]
    public void AForegroundCoverSeenOnceIsPending()
    {
        var visibility = Make();
        Assert.False(visibility.CoverPending);
        _cover = FullScreenCover.ForegroundCoversMonitor;
        visibility.Sample(0);
        Assert.True(visibility.CoverPending);
        visibility.Sample(1);
        Assert.True(visibility.IsHidden);
        Assert.False(visibility.CoverPending);
        _cover = FullScreenCover.None;
        visibility.Sample(2);
        visibility.Sample(3);
        Assert.False(visibility.CoverPending);
        _cover = FullScreenCover.ForegroundCoversMonitor;
        visibility.Sample(4);
        Assert.True(visibility.CoverPending);
        _cover = FullScreenCover.None;
        visibility.Sample(5);
        Assert.False(visibility.CoverPending);
    }

    /// <summary>A forced sample right after a sample (the return's fresh look, P1) does not count the same window
    /// twice: the same-window count advances only for samples at least <see cref="Visibility.Interval"/> apart.
    /// </summary>
    [Fact]
    public void AForcedSampleDoesNotCountTheSameWindowTwice()
    {
        var visibility = Make();
        _cover = FullScreenCover.ForegroundCoversMonitor;
        _window = 3;
        Assert.Null(visibility.Sample(0));
        Assert.Null(visibility.Sample(0, force: true));
        Assert.Null(visibility.Sample(0.5, force: true));
        Assert.True(visibility.CoverPending);
        // A second after the window was first counted (forced, since the forced sample at 0.5 was the last read).
        Assert.NotNull(visibility.Sample(1, force: true));
    }

    // p3-6 re-review (b): the detail (with the exe name) is asked for only when the pets hide.

    [Fact]
    public void TheDetailIsDescribedOnlyWhenThePetsHide()
    {
        var visibility = Make(describe: true);
        _cover = FullScreenCover.ForegroundCoversMonitor;
        Assert.Null(visibility.Sample(0));
        Assert.Equal(new VisibilityChange(true, FullScreenCover.ForegroundCoversMonitor, "described 1: detail 2"), visibility.Sample(1));
        for (var second = 2; second < 60; second++)
        {
            visibility.Sample(second);
        }
        Assert.Equal(1, _describes);
    }

    // p3-6 review I3(b): the foreground reason hides after two samples of the same window.

    [Fact]
    public void AForegroundCoverHidesAtTheSecondSampleOfTheSameWindow()
    {
        var visibility = Make();
        _cover = FullScreenCover.ForegroundCoversMonitor;
        _window = 42;
        Assert.Null(visibility.Sample(0));
        Assert.False(visibility.IsHidden);
        Assert.Equal(new VisibilityChange(true, FullScreenCover.ForegroundCoversMonitor, "detail 2"), visibility.Sample(1));
        Assert.Equal(2, Visibility.HideAfterSameWindow);
    }

    /// <summary>Alt-Tab through full-monitor windows: never two samples of the same one, so the pets never hide.
    /// </summary>
    [Fact]
    public void ForegroundCoversOfChangingWindowsNeverHide()
    {
        var visibility = Make();
        _cover = FullScreenCover.ForegroundCoversMonitor;
        long?[] windows = [1, 2, 1, 2, 3, null, 3 + 1];
        for (var second = 0; second < windows.Length; second++)
        {
            _window = windows[second];
            Assert.Null(visibility.Sample(second));
        }
        // A gap resets the count.
        _window = 9;
        visibility.Sample(20);
        _cover = FullScreenCover.None;
        visibility.Sample(21);
        _cover = FullScreenCover.ForegroundCoversMonitor;
        Assert.Null(visibility.Sample(22));
        Assert.False(visibility.IsHidden);
        Assert.NotNull(visibility.Sample(23));
    }

    /// <summary>The shell's states (exclusive full screen, presentation, busy as a fallback) and the demo still hide
    /// at the first sample.</summary>
    [Theory]
    [InlineData(FullScreenCover.NotificationState)]
    [InlineData(FullScreenCover.Demo)]
    public void OtherReasonsHideAtTheFirstSample(FullScreenCover cover)
    {
        var visibility = Make();
        _cover = cover;
        Assert.NotNull(visibility.Sample(0));
        Assert.True(visibility.IsHidden);
    }

    /// <summary>One window's first sample then a shell state: the shell state hides at once.</summary>
    [Fact]
    public void AShellStateAfterAWindowsFirstSampleHidesAtOnce()
    {
        var visibility = Make();
        _cover = FullScreenCover.ForegroundCoversMonitor;
        Assert.Null(visibility.Sample(0));
        _cover = FullScreenCover.NotificationState;
        Assert.Equal(FullScreenCover.NotificationState, visibility.Sample(1)?.Reason);
    }

    [Fact]
    public void StartsShown()
    {
        var visibility = Make();
        Assert.False(visibility.IsHidden);
        Assert.Equal(FullScreenCover.None, visibility.Reason);
        Assert.Equal(0, _reads);
    }

    [Fact]
    public void ReadsTheWatchAtMostOnceASecond()
    {
        var visibility = Make();
        for (var tick = 0; tick <= 90; tick++)
        {
            visibility.Sample(100 + tick / 30.0);
        }
        // 100, 101, 102, 103.
        Assert.Equal(4, _reads);
        visibility.Sample(103.5, force: true);
        Assert.Equal(5, _reads);
        // A clock that went back samples at once (as the presence monitor does).
        visibility.Sample(50);
        Assert.Equal(6, _reads);
    }

    [Fact]
    public void HidesAtTheFirstCoveredSampleWithItsReason()
    {
        var visibility = Make();
        Assert.Null(visibility.Sample(0));
        _cover = FullScreenCover.NotificationState;

        Assert.Equal(new VisibilityChange(true, FullScreenCover.NotificationState, "detail 2"), visibility.Sample(1));
        Assert.True(visibility.IsHidden);
        Assert.Equal(FullScreenCover.NotificationState, visibility.Reason);
        Assert.Null(visibility.Sample(2));
    }

    [Fact]
    public void ShowsAfterTwoUncoveredSamplesInARow()
    {
        var visibility = Make();
        _cover = FullScreenCover.NotificationState;
        visibility.Sample(0);
        _cover = FullScreenCover.None;

        Assert.Null(visibility.Sample(1));
        Assert.True(visibility.IsHidden);
        Assert.Equal(new VisibilityChange(false, FullScreenCover.None), visibility.Sample(2));
        Assert.False(visibility.IsHidden);
        Assert.Equal(Visibility.ShowAfter, 2);
    }

    /// <summary>A one-sample gap in the cover (the game switching modes, a notification taking the foreground for a
    /// moment) does not flash the pets over the full-screen app.</summary>
    [Fact]
    public void AOneSampleGapDoesNotShowThePets()
    {
        var visibility = Make();
        var changes = new List<VisibilityChange>();
        var script = new[]
        {
            FullScreenCover.NotificationState, FullScreenCover.None, FullScreenCover.ForegroundCoversMonitor,
            FullScreenCover.None, FullScreenCover.NotificationState, FullScreenCover.None, FullScreenCover.None,
        };
        for (var second = 0; second < script.Length; second++)
        {
            _cover = script[second];
            if (visibility.Sample(second) is { } change)
            {
                changes.Add(change);
            }
        }
        Assert.Equal(
            [new VisibilityChange(true, FullScreenCover.NotificationState, "detail 1"), new VisibilityChange(false, FullScreenCover.None)],
            changes);
    }

    /// <summary>The reason a hide is reported with is the one of the sample that hid; a later covered sample with
    /// another reason changes nothing.</summary>
    [Fact]
    public void ACoverWithAnotherReasonChangesNothing()
    {
        var visibility = Make();
        _cover = FullScreenCover.NotificationState;
        visibility.Sample(0);
        _cover = FullScreenCover.ForegroundCoversMonitor;
        Assert.Null(visibility.Sample(1));
        Assert.Null(visibility.Sample(2));
        Assert.Equal(FullScreenCover.NotificationState, visibility.Reason);
    }

    [Fact]
    public void AWatchThatThrowsIsNotCoveredAndIsReported()
    {
        var errors = new List<Exception>();
        var throws = false;
        var visibility = new Visibility(
            () => throws ? throw new InvalidOperationException("watch broke") : new FullScreenReading(FullScreenCover.NotificationState),
            errors.Add);
        Assert.NotNull(visibility.Sample(0));
        Assert.True(visibility.IsHidden);

        throws = true;
        visibility.Sample(1);
        var shown = visibility.Sample(2);

        Assert.Equal(new VisibilityChange(false, FullScreenCover.None), shown);
        Assert.Equal(2, errors.Count);
        Assert.IsType<InvalidOperationException>(errors[0]);
    }

    [Fact]
    public void AWatchThatThrowsWithoutAnErrorHandlerIsStillNotCovered()
    {
        var visibility = new Visibility(() => throw new InvalidOperationException("watch broke"));
        Assert.Null(visibility.Sample(0));
        Assert.False(visibility.IsHidden);
    }

    [Fact]
    public void TheDemoCoversFromItsTimeForFiveSeconds()
    {
        var clock = 1000.0;
        var real = new FakeFullScreenWatch();
        var watch = FullScreenDemo.Watch(real, at: 3, launchTime: clock, clock: () => clock);

        Assert.Equal(FullScreenCover.None, watch().Cover);
        clock = 1002.99;
        Assert.Equal(FullScreenCover.None, watch().Cover);
        clock = 1003;
        Assert.Equal(FullScreenCover.Demo, watch().Cover);
        clock = 1007.99;
        Assert.Equal(FullScreenCover.Demo, watch().Cover);
        clock = 1008;
        Assert.Equal(FullScreenCover.None, watch().Cover);
        Assert.Equal(5, FullScreenDemo.Duration);

        // Outside the demo the real watch decides.
        real.Cover = FullScreenCover.NotificationState;
        Assert.Equal(FullScreenCover.NotificationState, watch().Cover);
    }

    [Fact]
    public void WithoutADemoTheRealWatchDecides()
    {
        var real = new FakeFullScreenWatch { Cover = FullScreenCover.ForegroundCoversMonitor };
        var watch = FullScreenDemo.Watch(real, at: null, launchTime: 0, clock: () => 10);
        Assert.Equal(FullScreenCover.ForegroundCoversMonitor, watch().Cover);
        real.Throws = true;
        Assert.Throws<InvalidOperationException>(() => watch().Cover);
    }
}

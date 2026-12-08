using Miploo.App.Platform;
using Miploo.App.Shell;

namespace Miploo.App.Tests;

/// <summary>When the pets get out of the way of a full-screen app (<see cref="Visibility"/>): sampled at most once a
/// second, hidden at the first covered sample, shown again after <see cref="Visibility.ShowAfter"/> uncovered samples
/// in a row, a failing watch read as "not covered".</summary>
public sealed class VisibilityTests
{
    private FullScreenCover _cover;
    private int _reads;

    private Visibility Make(List<Exception>? errors = null) => new(() =>
    {
        _reads++;
        return _cover;
    }, errors is null ? null : errors.Add);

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

        Assert.Equal(new VisibilityChange(true, FullScreenCover.NotificationState), visibility.Sample(1));
        Assert.True(visibility.IsHidden);
        Assert.Equal(FullScreenCover.NotificationState, visibility.Reason);
        Assert.Null(visibility.Sample(2));
    }

    [Fact]
    public void ShowsAfterTwoUncoveredSamplesInARow()
    {
        var visibility = Make();
        _cover = FullScreenCover.ForegroundCoversMonitor;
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
            FullScreenCover.ForegroundCoversMonitor, FullScreenCover.None, FullScreenCover.ForegroundCoversMonitor,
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
            [new VisibilityChange(true, FullScreenCover.ForegroundCoversMonitor), new VisibilityChange(false, FullScreenCover.None)],
            changes);
    }

    /// <summary>The reason a hide is reported with is the one of the sample that hid; a later covered sample with
    /// another reason changes nothing.</summary>
    [Fact]
    public void ACoverWithAnotherReasonChangesNothing()
    {
        var visibility = Make();
        _cover = FullScreenCover.ForegroundCoversMonitor;
        visibility.Sample(0);
        _cover = FullScreenCover.NotificationState;
        Assert.Null(visibility.Sample(1));
        Assert.Equal(FullScreenCover.ForegroundCoversMonitor, visibility.Reason);
    }

    [Fact]
    public void AWatchThatThrowsIsNotCoveredAndIsReported()
    {
        var errors = new List<Exception>();
        var throws = false;
        var visibility = new Visibility(
            () => throws ? throw new InvalidOperationException("watch broke") : FullScreenCover.ForegroundCoversMonitor,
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

        Assert.Equal(FullScreenCover.None, watch());
        clock = 1002.99;
        Assert.Equal(FullScreenCover.None, watch());
        clock = 1003;
        Assert.Equal(FullScreenCover.Demo, watch());
        clock = 1007.99;
        Assert.Equal(FullScreenCover.Demo, watch());
        clock = 1008;
        Assert.Equal(FullScreenCover.None, watch());
        Assert.Equal(5, FullScreenDemo.Duration);

        // Outside the demo the real watch decides.
        real.Cover = FullScreenCover.NotificationState;
        Assert.Equal(FullScreenCover.NotificationState, watch());
    }

    [Fact]
    public void WithoutADemoTheRealWatchDecides()
    {
        var real = new FakeFullScreenWatch { Cover = FullScreenCover.ForegroundCoversMonitor };
        var watch = FullScreenDemo.Watch(real, at: null, launchTime: 0, clock: () => 10);
        Assert.Equal(FullScreenCover.ForegroundCoversMonitor, watch());
        real.Throws = true;
        Assert.Throws<InvalidOperationException>(() => watch());
    }
}

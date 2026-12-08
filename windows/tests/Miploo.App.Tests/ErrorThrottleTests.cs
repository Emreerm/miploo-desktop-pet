using Miploo.App.Shell;

namespace Miploo.App.Tests;

public sealed class ErrorThrottleTests
{
    private double _now = 100;
    private readonly List<string> _lines = [];

    private ErrorThrottle Throttle() => new(() => _now, _lines.Add);

    [Fact]
    public void TheFirstOfEachKeyIsWrittenAtOnce()
    {
        var throttle = Throttle();
        Assert.True(throttle.Report("a", "first a"));
        Assert.True(throttle.Report("b", "first b"));
        Assert.Equal(["first a", "first b"], _lines);
    }

    [Fact]
    public void RepeatsAreCountedAndWrittenOnceAMinute()
    {
        var throttle = Throttle();
        throttle.Report("a", "boom");
        for (var i = 0; i < 30 * 59; i++)
        {
            _now += 1.0 / 30;
            Assert.False(throttle.Report("a", "boom"));
        }
        Assert.Single(_lines);

        _now = 100 + ErrorThrottle.Interval;
        Assert.True(throttle.Report("a", "boom"));
        Assert.Equal("boom (x1771 since the last line)", _lines[^1]);

        _now += 1;
        Assert.False(throttle.Report("a", "boom"));
        _now += ErrorThrottle.Interval;
        Assert.True(throttle.Report("a", "boom"));
        Assert.Equal("boom (x2 since the last line)", _lines[^1]);
        Assert.Equal(3, _lines.Count);
    }

    [Fact]
    public void AClockGoingBackwardsDoesNotSilenceAKey()
    {
        var throttle = Throttle();
        throttle.Report("a", "boom");
        _now = 10;
        Assert.True(throttle.Report("a", "boom"));
        _now = double.NaN;
        Assert.True(throttle.Report("a", "boom"));
    }
}

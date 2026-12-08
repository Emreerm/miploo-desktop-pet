using Miploo.App.Shell;

namespace Miploo.App.Tests;

public sealed class PetTickerTests
{
    private readonly ManualClock _clock = new() { Seconds = 50 };
    private readonly ManualTickSource _source = new();

    private PetTicker Ticker() => new(_clock, _source);

    [Fact]
    public void TheTimerRunsAtThirtyHertzOnlyWhileSomeoneSubscribes()
    {
        var ticker = Ticker();
        var first = new object();
        var second = new object();

        Assert.False(_source.IsRunning);
        ticker.Add(first, _ => { });
        Assert.True(_source.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(1.0 / 30.0), _source.Interval);
        ticker.Add(second, _ => { });
        Assert.Equal(1, _source.Starts);

        ticker.Remove(first);
        Assert.True(_source.IsRunning);
        ticker.Remove(second);
        Assert.False(_source.IsRunning);
        Assert.False(ticker.IsRunning);

        ticker.Add(first, _ => { });
        Assert.Equal(2, _source.Starts);
        ticker.Stop();
        Assert.False(_source.IsRunning);
        Assert.Equal(2, _source.Stops);
    }

    [Fact]
    public void RemovingAnOwnerThatIsNotSubscribedKeepsTheTimerStopped()
    {
        var ticker = Ticker();

        ticker.Remove(new object());
        ticker.Stop();

        Assert.Equal(0, _source.Stops);
    }

    [Fact]
    public void DtComesFromTheClockAndIsClampedToAQuarterSecond()
    {
        var ticker = Ticker();
        var ticks = new List<PetTick>();
        ticker.Add(this, ticks.Add);

        _source.Fire();
        _clock.Seconds += 0.04;
        _source.Fire();
        _clock.Seconds += 5;
        _source.Fire();
        _source.Fire();

        Assert.Equal(new PetTick(50, 0, IsFirst: true), ticks[0]);
        Assert.Equal(0.04, ticks[1].Dt, 9);
        Assert.False(ticks[1].IsFirst);
        Assert.Equal(PetTicker.MaxStep, ticks[2].Dt);
        Assert.Equal(55.04, ticks[2].Now, 9);
        Assert.Equal(0, ticks[3].Dt);
    }

    [Fact]
    public void AClockGoingBackwardsGivesZeroNotANegativeStep()
    {
        var ticker = Ticker();
        var ticks = new List<PetTick>();
        ticker.Add(this, ticks.Add);

        _source.Fire();
        _clock.Seconds -= 1;
        _source.Fire();

        Assert.Equal(0, ticks[1].Dt);
    }

    [Fact]
    public void AfterResetTheNextTickOnlyLaysOut()
    {
        var ticker = Ticker();
        var ticks = new List<PetTick>();
        ticker.Add(this, ticks.Add);
        _source.Fire();
        _clock.Seconds += 0.03;
        _source.Fire();

        ticker.Reset();
        _clock.Seconds += 0.03;
        _source.Fire();
        _clock.Seconds += 0.03;
        _source.Fire();

        Assert.True(ticks[2].IsFirst);
        Assert.Equal(0, ticks[2].Dt);
        Assert.Equal(0.03, ticks[3].Dt, 9);
    }

    [Fact]
    public void RestartingTheTimerStartsWithALayoutOnlyTick()
    {
        var ticker = Ticker();
        var ticks = new List<PetTick>();
        ticker.Add(this, ticks.Add);
        _source.Fire();
        ticker.Remove(this);

        _clock.Seconds += 0.1;
        ticker.Add(this, ticks.Add);
        _source.Fire();

        Assert.True(ticks[1].IsFirst);
        Assert.Equal(0, ticks[1].Dt);
    }

    [Fact]
    public void EveryStepRunsThenAfterStepsWithTheSameTick()
    {
        var ticker = Ticker();
        var order = new List<string>();
        ticker.Add("a", tick => order.Add($"a {tick.Now}"));
        ticker.Add("b", tick => order.Add($"b {tick.Now}"));
        ticker.AfterSteps = tick => order.Add($"after {tick.Now}");

        _source.Fire();

        Assert.Equal(["a 50", "b 50", "after 50"], order);
    }

    [Fact]
    public void AStepMayRemoveSubscribersWhileTheTickRuns()
    {
        var ticker = Ticker();
        var seen = new List<string>();
        var afterSteps = 0;
        ticker.Add("a", _ =>
        {
            seen.Add("a");
            ticker.Remove("a");
            ticker.Remove("b");
        });
        ticker.Add("b", _ => seen.Add("b"));
        ticker.AfterSteps = _ => afterSteps++;

        _source.Fire();

        // Swift iterates over a copy, so b still steps this tick; afterSteps runs once more.
        Assert.Equal(["a", "b"], seen);
        Assert.Equal(1, afterSteps);
        Assert.False(_source.IsRunning);
    }

    [Fact]
    public void AddingTheSameOwnerAgainReplacesItsStep()
    {
        var ticker = Ticker();
        var seen = new List<int>();
        ticker.Add(this, _ => seen.Add(1));
        ticker.Add(this, _ => seen.Add(2));

        _source.Fire();

        Assert.Equal([2], seen);
    }

    [Fact]
    public void AThrowingSubscriberSkipsNeitherTheOthersNorAfterStepsNorStopsTheTimer()
    {
        var ticker = Ticker();
        var seen = new List<string>();
        var errors = new List<Exception>();
        ticker.OnError = errors.Add;
        ticker.Add("a", _ => seen.Add("a"));
        ticker.Add("b", _ => throw new InvalidOperationException("broken pet"));
        ticker.Add("c", _ => seen.Add("c"));
        ticker.AfterSteps = _ => seen.Add("after");

        for (var tick = 0; tick < 3; tick++)
        {
            _source.Fire();
            _clock.Seconds += 0.03;
        }

        Assert.Equal(["a", "c", "after", "a", "c", "after", "a", "c", "after"], seen);
        Assert.Equal(3, errors.Count);
        Assert.All(errors, error => Assert.Equal("broken pet", error.Message));
        Assert.True(_source.IsRunning);
    }

    [Fact]
    public void AThrowingAfterStepsOrErrorHandlerDoesNotEscapeTheTimer()
    {
        var ticker = Ticker();
        var steps = 0;
        ticker.OnError = _ => throw new InvalidOperationException("logger down");
        ticker.Add("a", _ => throw new InvalidOperationException("broken pet"));
        ticker.Add("b", _ => steps++);
        ticker.AfterSteps = _ => throw new InvalidOperationException("broken after");

        _source.Fire();
        _source.Fire();

        Assert.Equal(2, steps);
        Assert.True(_source.IsRunning);
    }

    [Fact]
    public void ANaNClockReadingGivesALayoutStepAndTheNextTickRecovers()
    {
        var ticker = Ticker();
        var ticks = new List<PetTick>();
        ticker.Add(this, ticks.Add);
        _source.Fire();

        _clock.Seconds = double.NaN;
        _source.Fire();
        _clock.Seconds = 60;
        _source.Fire();
        _clock.Seconds = 60.03;
        _source.Fire();

        Assert.Equal(0, ticks[1].Dt);
        Assert.Equal(0, ticks[2].Dt); // After NaN no usable previous time: no step.
        Assert.Equal(0.03, ticks[3].Dt, 9);
    }
}

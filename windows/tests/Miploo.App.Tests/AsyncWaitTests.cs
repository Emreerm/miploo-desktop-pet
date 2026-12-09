using Miploo.App.Platform;

namespace Miploo.App.Tests;

/// <summary>Part 6 task 3: how the startup task's WinRT operations are waited for (their <c>IAsyncInfo.Status</c>
/// read between pauses, up to a bound), with the status scripted and the pause counted, never slept.</summary>
public sealed class AsyncWaitTests
{
    private int _pauses;

    private AsyncWaitResult Wait(params AsyncWaitStatus[] script)
    {
        var next = 0;
        return AsyncWait.Until(() => script[Math.Min(next++, script.Length - 1)], () => _pauses++, maxPauses: 5);
    }

    [Fact]
    public void ACompletedOperationIsNotWaitedFor()
    {
        Assert.Equal(AsyncWaitResult.Completed, Wait(AsyncWaitStatus.Completed));
        Assert.Equal(0, _pauses);
    }

    [Fact]
    public void ARunningOperationIsReadAgainAfterEachPause()
    {
        Assert.Equal(AsyncWaitResult.Completed,
            Wait(AsyncWaitStatus.Started, AsyncWaitStatus.Started, AsyncWaitStatus.Completed));
        Assert.Equal(2, _pauses);
    }

    [Theory]
    [InlineData(AsyncWaitStatus.Error, AsyncWaitResult.Error)]
    [InlineData(AsyncWaitStatus.Canceled, AsyncWaitResult.Canceled)]
    public void AFailedOrCancelledOperationEndsTheWait(AsyncWaitStatus status, AsyncWaitResult expected)
    {
        Assert.Equal(expected, Wait(AsyncWaitStatus.Started, status));
        Assert.Equal(1, _pauses);
    }

    [Fact]
    public void AnOperationThatNeverEndsTimesOutAtTheBound()
    {
        Assert.Equal(AsyncWaitResult.TimedOut, Wait(AsyncWaitStatus.Started));
        Assert.Equal(5, _pauses);
    }

    [Fact]
    public void AnUnknownStatusIsAnError()
    {
        Assert.Equal(AsyncWaitResult.Error, Wait((AsyncWaitStatus)9));
    }

    /// <summary>The real bound: 10 s of 20 ms pauses.</summary>
    [Fact]
    public void TheRealBoundIsTenSeconds()
    {
        Assert.Equal(TimeSpan.FromSeconds(10), AsyncWait.Pause * AsyncWait.DefaultMaxPauses);
    }
}

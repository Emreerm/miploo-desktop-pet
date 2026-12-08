using System.Collections.Concurrent;
using Miploo.App.Shell;
using Miploo.App.Shell.Import;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 1: <see cref="BackgroundImportWork"/>, the real <see cref="IImportWork"/>: the background half
/// on the thread pool, then the UI half posted to the UI thread with the background half's exception. Latches only; the
/// wait is a generous failure bound, never a timing.</summary>
public sealed class ImportWorkTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(30);

    [Fact]
    public void TheBackgroundHalfRunsOffTheUiThreadAndTheUiHalfIsPosted()
    {
        var ui = new LatchedUiThread();
        var testThread = Environment.CurrentManagedThreadId;
        var backgroundThread = -1;
        var uiHalfThread = -1;
        Exception? received = new InvalidOperationException("not called");

        new BackgroundImportWork(ui).Run(
            () => backgroundThread = Environment.CurrentManagedThreadId,
            error =>
            {
                received = error;
                uiHalfThread = Environment.CurrentManagedThreadId;
            });
        Assert.True(ui.Posted.Wait(Bound, TestContext.Current.CancellationToken));
        ui.RunPending();

        Assert.NotEqual(testThread, backgroundThread);
        Assert.Equal(testThread, uiHalfThread);
        Assert.Null(received);
    }

    [Fact]
    public void ABackgroundExceptionReachesTheUiHalf()
    {
        var ui = new LatchedUiThread();
        var thrown = new IOException("locked");
        Exception? received = null;

        new BackgroundImportWork(ui).Run(() => throw thrown, error => received = error);
        Assert.True(ui.Posted.Wait(Bound, TestContext.Current.CancellationToken));
        ui.RunPending();

        Assert.Same(thrown, received);
    }

    [Fact]
    public void NullHalvesAreRefused()
    {
        var work = new BackgroundImportWork(new LatchedUiThread());
        Assert.Throws<ArgumentNullException>(() => work.Run(null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => work.Run(() => { }, null!));
        Assert.Throws<ArgumentNullException>(() => new BackgroundImportWork(null!));
    }

    private sealed class LatchedUiThread : IUiThread
    {
        private readonly int _owner = Environment.CurrentManagedThreadId;
        private readonly ConcurrentQueue<Action> _posted = new();

        public ManualResetEventSlim Posted { get; } = new();

        public bool CheckAccess() => Environment.CurrentManagedThreadId == _owner;

        public void Post(Action action)
        {
            _posted.Enqueue(action);
            Posted.Set();
        }

        public void RunPending()
        {
            while (_posted.TryDequeue(out var action))
            {
                action();
            }
        }
    }
}

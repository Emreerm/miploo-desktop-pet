using System.Diagnostics;

namespace Miploo.Core.Tests;

public sealed class FileLockTests : IDisposable
{
    private readonly TempDirectory _temp = new("FileLockTests");
    private readonly string _lockPath;

    public FileLockTests()
    {
        Directory.CreateDirectory(_temp.Path);
        _lockPath = Path.Combine(_temp.Path, "test.lock");
    }

    public void Dispose() => _temp.Dispose();

    /// <summary>Another holder of the lock: Swift takes a raw <c>flock(LOCK_EX)</c>; the port's lock is an
    /// exclusive (<c>FileShare.None</c>) handle, so the holder is one too.</summary>
    private FileStream Hold() => new(_lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    [Fact]
    public async Task WaitsForAShortHolderThenRuns()
    {
        var holder = Hold();
        var release = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(0.2));
            await holder.DisposeAsync();
        }, TestContext.Current.CancellationToken);
        try
        {
            var ran = FileLock.WithExclusiveLock(_lockPath, TimeSpan.FromSeconds(3), () => true);
            Assert.True(ran);
        }
        finally
        {
            await release;
        }
    }

    [Fact]
    public void GivesUpAfterTheTimeoutWithoutRunning()
    {
        using var holder = Hold();

        var clock = Stopwatch.StartNew();
        var error = Assert.Throws<FileLockException>(() =>
            FileLock.WithExclusiveLock(_lockPath, TimeSpan.FromSeconds(0.25),
                                       () => Assert.Fail("must not run")));
        var waited = clock.Elapsed.TotalSeconds;
        Assert.Equal(FileLockError.TimedOut, error.Kind);
        Assert.True(waited >= 0.25, $"waited {waited}");
        Assert.True(waited < 1.5, $"waited {waited}");
    }

    // Port-only tests: behaviour the Swift comments promise that the C# lock must keep.

    [Fact]
    public void ThreadsOfOneProcessExcludeEachOther()
    {
        var inside = 0;
        var overlaps = 0;
        var runs = 0;
        var threads = Enumerable.Range(0, 4).Select(_ => new Thread(() =>
        {
            for (var i = 0; i < 10; i++)
            {
                FileLock.WithExclusiveLock(_lockPath, TimeSpan.FromSeconds(10), () =>
                {
                    if (Interlocked.Increment(ref inside) > 1)
                    {
                        Interlocked.Increment(ref overlaps);
                    }
                    Thread.Sleep(1);
                    Interlocked.Increment(ref runs);
                    Interlocked.Decrement(ref inside);
                });
            }
        })).ToList();
        threads.ForEach(thread => thread.Start());
        threads.ForEach(thread => thread.Join());

        Assert.Equal(40, runs);
        Assert.Equal(0, overlaps);
    }

    [Fact]
    public void ReleasesTheLockWhenTheBodyThrows()
    {
        Assert.Throws<InvalidOperationException>(() =>
            FileLock.WithExclusiveLock(_lockPath, TimeSpan.FromSeconds(1),
                                       () => throw new InvalidOperationException("body failed")));

        var ran = FileLock.WithExclusiveLock(_lockPath, TimeSpan.Zero, () => true);
        Assert.True(ran);
    }

    [Fact]
    public void CreatesTheLockFileButNotItsFolder()
    {
        FileLock.WithExclusiveLock(_lockPath, TimeSpan.FromSeconds(1), () => { });
        Assert.True(File.Exists(_lockPath));

        var missingFolder = Path.Combine(_temp.Path, "missing", "test.lock");
        var error = Assert.Throws<FileLockException>(() =>
            FileLock.WithExclusiveLock(missingFolder, TimeSpan.FromSeconds(1), () => Assert.Fail("must not run")));
        Assert.Equal(FileLockError.OpenFailed, error.Kind);
        Assert.False(Directory.Exists(Path.GetDirectoryName(missingFolder)));
    }
}

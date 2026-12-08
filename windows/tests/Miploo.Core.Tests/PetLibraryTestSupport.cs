namespace Miploo.Core.Tests;

/// <summary>A recycle bin for tests: moves the folder into a test-owned "bin" folder under a unique name, so no test
/// touches the real Recycle Bin or Trash.</summary>
internal sealed class TestRecycleBin(string binFolder) : IRecycleBin
{
    public void MoveToRecycleBin(string folderPath)
    {
        Directory.CreateDirectory(binFolder);
        Directory.Move(folderPath, Path.Combine(binFolder, $"{Path.GetFileName(folderPath)}-{Guid.NewGuid():D}"));
    }
}

/// <summary>A recycle bin that refuses (or fails the test when it must not be asked at all).</summary>
internal sealed class RefusingRecycleBin(bool mustNotBeCalled = false) : IRecycleBin
{
    public void MoveToRecycleBin(string folderPath)
    {
        if (mustNotBeCalled)
        {
            Assert.Fail($"nothing to recycle: {folderPath}");
        }
        throw new IOException("refused");
    }
}

/// <summary>Counts index-change signals; safe to post from several threads.</summary>
internal sealed class CountingSignal : IChangeSignal
{
    private int _posts;

    public int Posts => Volatile.Read(ref _posts);

    public void Post() => Interlocked.Increment(ref _posts);
}

/// <summary>Fails the <paramref name="occurrence"/>-th time (1-based; 0 = every time) the library reaches
/// <paramref name="step"/>, with <paramref name="error"/> (an <see cref="IOException"/> by default): the port's
/// stand-in for the POSIX permission flips of the Swift tests.</summary>
internal sealed class FailLibraryAt(PetLibraryStep step, int occurrence = 1, Func<Exception>? error = null)
    : IPetLibraryFaults
{
    private int _seen;

    /// <summary>When false, the fault does nothing (the "permissions given back" half of a test).</summary>
    public bool Armed { get; set; } = true;

    public void Before(PetLibraryStep current)
    {
        if (!Armed || current != step)
        {
            return;
        }
        if (occurrence == 0 || Interlocked.Increment(ref _seen) == occurrence)
        {
            throw error?.Invoke() ?? new IOException($"injected failure before {current}");
        }
    }
}

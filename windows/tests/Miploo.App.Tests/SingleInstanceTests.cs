using Miploo.App.Platform;

namespace Miploo.App.Tests;

/// <summary>One process per library root. The lock-file fallback runs everywhere; the named mutex only on
/// Windows. Every test uses its own temp root, so two test runs never share a lock.</summary>
public sealed class SingleInstanceTests
{
    public static TheoryData<string> Kinds()
    {
        var kinds = new TheoryData<string> { "lock-file" };
        if (OperatingSystem.IsWindows())
        {
            kinds.Add("mutex");
        }
        return kinds;
    }

    private static ISingleInstance Create(string kind) => kind switch
    {
        "lock-file" => new LockFileSingleInstance(),
        "mutex" when OperatingSystem.IsWindows() => new Platform.Windows.MutexSingleInstance(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ASecondAcquireOnTheSameRootFails(string kind)
    {
        using var temp = new TempDirectory("miploo-instance");
        var instance = Create(kind);

        using var first = instance.TryAcquire(temp.Path);
        using var second = instance.TryAcquire(temp.Path);

        Assert.NotNull(first);
        Assert.Null(second);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void DifferentRootsDoNotBlockEachOther(string kind)
    {
        using var a = new TempDirectory("miploo-instance-a");
        using var b = new TempDirectory("miploo-instance-b");
        var instance = Create(kind);

        using var first = instance.TryAcquire(a.Path);
        using var second = instance.TryAcquire(b.Path);

        Assert.NotNull(first);
        Assert.NotNull(second);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void DisposingReleasesTheRoot(string kind)
    {
        using var temp = new TempDirectory("miploo-instance");
        var instance = Create(kind);

        var first = instance.TryAcquire(temp.Path);
        Assert.NotNull(first);
        first.Dispose();
        first.Dispose(); // twice is harmless

        using var again = instance.TryAcquire(temp.Path);
        Assert.NotNull(again);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ATrailingSeparatorIsTheSameRoot(string kind)
    {
        using var temp = new TempDirectory("miploo-instance");
        var instance = Create(kind);

        using var first = instance.TryAcquire(temp.Path);
        using var second = instance.TryAcquire(temp.Path + Path.DirectorySeparatorChar);

        Assert.NotNull(first);
        Assert.Null(second);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AnUnnormalisedSpellingIsTheSameRoot(string kind)
    {
        using var temp = new TempDirectory("miploo-instance");
        var instance = Create(kind);
        var parent = Path.GetDirectoryName(temp.Path)!;
        var detour = Path.Combine(parent, "x", "..", Path.GetFileName(temp.Path));

        using var first = instance.TryAcquire(temp.Path);
        using var second = instance.TryAcquire(detour);

        Assert.NotNull(first);
        Assert.Null(second);
    }

    [Fact]
    public void OnWindowsADifferentCaseIsTheSameRoot()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows paths are case-insensitive; the rule itself is checked by InstanceKey tests.");
        }
        using var temp = new TempDirectory("miploo-instance");
        foreach (var kind in new[] { "mutex", "lock-file" })
        {
            var instance = Create(kind);
            using var first = instance.TryAcquire(temp.Path.ToLowerInvariant());
            using var second = instance.TryAcquire(temp.Path.ToUpperInvariant());

            Assert.NotNull(first);
            Assert.Null(second);
        }
    }

    [Fact]
    public void TheLockFileLivesInTheRootAndIsNotTheLibraryLock()
    {
        using var temp = new TempDirectory("miploo-instance");

        using (var held = new LockFileSingleInstance().TryAcquire(temp.Path))
        {
            Assert.NotNull(held);
            Assert.True(File.Exists(Path.Combine(temp.Path, LockFileSingleInstance.FileName)));
            Assert.NotEqual("pets.lock", LockFileSingleInstance.FileName);
        }
        Assert.False(File.Exists(Path.Combine(temp.Path, LockFileSingleInstance.FileName)));
    }

    [Fact]
    public void TheLockFileFallbackCreatesAMissingRoot()
    {
        using var temp = new TempDirectory("miploo-instance");
        var nested = Path.Combine(temp.Path, "deeper", "root");

        using var held = new LockFileSingleInstance().TryAcquire(nested);

        Assert.NotNull(held);
        Assert.True(Directory.Exists(nested));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AnEmptyRootIsRejected(string kind)
    {
        Assert.Throws<ArgumentException>(() => Create(kind).TryAcquire(" "));
    }
}

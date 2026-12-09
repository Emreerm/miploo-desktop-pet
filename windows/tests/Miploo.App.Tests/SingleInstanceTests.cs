using Miploo.App.Platform;

namespace Miploo.App.Tests;

/// <summary>One process per library root. The lock-file fallback runs everywhere; the named mutex only on
/// Windows. Every test uses its own temp root, so two test runs never share a lock.</summary>
public sealed class SingleInstanceTests
{
    public static TheoryData<string> Kinds()
    {
        var kinds = new TheoryData<string> { "lock-file", "composite" };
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
        // What the app uses: on Windows the platform's mutex + lock file, elsewhere the lock file.
        "composite" => PlatformFactory.Create(WindowMode.Auto, new AppLog()).SingleInstance,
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
        foreach (var kind in new[] { "mutex", "lock-file", "composite" })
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

    [Fact]
    public void ARootReachedThroughASymbolicLinkIsTheSameRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Directory symbolic links need a privilege on Windows; the junction test covers Windows.");
        }
        using var temp = new TempDirectory("miploo-instance");
        using var linkHolder = new TempDirectory("miploo-instance-link");
        Directory.CreateDirectory(temp.Path);
        Directory.CreateSymbolicLink(linkHolder.Path, temp.Path);
        try
        {
            var instance = Create("composite");
            using var first = instance.TryAcquire(temp.Path);
            using var second = instance.TryAcquire(linkHolder.Path);

            Assert.NotNull(first);
            Assert.Null(second);
        }
        finally
        {
            File.Delete(linkHolder.Path); // removes the link, not the target
        }
    }

    [Fact]
    public void OnWindowsARootReachedThroughAJunctionIsTheSameRoot()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Junctions exist only on Windows; the symbolic link test covers other systems.");
        }
        using var temp = new TempDirectory("miploo-instance");
        using var junction = new TempDirectory("miploo-instance-junction");
        Directory.CreateDirectory(temp.Path);
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe")
        {
            ArgumentList = { "/c", "mklink", "/J", junction.Path, temp.Path },
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!)
        {
            mklink.WaitForExit();
            Assert.Equal(0, mklink.ExitCode);
        }
        try
        {
            var instance = Create("composite");
            using var first = instance.TryAcquire(temp.Path);
            using var second = instance.TryAcquire(junction.Path);

            Assert.NotNull(first);
            Assert.Null(second);
        }
        finally
        {
            Directory.Delete(junction.Path); // removes the junction, not the target
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ALockFileLeftByACrashDoesNotBlock(string kind)
    {
        using var temp = new TempDirectory("miploo-instance");
        Directory.CreateDirectory(temp.Path);
        // A crashed copy may leave the file behind (DeleteOnClose never ran); nobody holds it open.
        File.WriteAllText(Path.Combine(temp.Path, LockFileSingleInstance.FileName), "");

        using var claim = Create(kind).TryAcquire(temp.Path);

        Assert.NotNull(claim);
    }

    [Fact]
    public void AnErrorOtherThanAHeldLockSurfaces()
    {
        using var temp = new TempDirectory("miploo-instance");
        Directory.CreateDirectory(temp.Path);
        var notAFolder = Path.Combine(temp.Path, "file");
        File.WriteAllText(notAFolder, "x");

        Assert.ThrowsAny<IOException>(() => new LockFileSingleInstance().TryAcquire(notAFolder));
    }

    [Fact]
    public void ACompositeTakesAllClaimsOrNone()
    {
        var free = new FakeClaim(available: true);
        var taken = new FakeClaim(available: false);

        Assert.Null(new CompositeSingleInstance(free, taken).TryAcquire("/any"));
        Assert.Equal(1, free.Released);

        var second = new FakeClaim(available: true);
        var both = new CompositeSingleInstance(free, second).TryAcquire("/any");
        Assert.NotNull(both);
        Assert.Equal(1, free.Released);
        both.Dispose();
        both.Dispose();
        Assert.Equal(2, free.Released);
        Assert.Equal(1, second.Released);
        // Reverse order: the second claim was released before the first.
        Assert.True(second.ReleasedAt < free.ReleasedAt);
    }

    [Fact]
    public void ACompositeReleasesEarlierClaimsWhenALaterOneThrows()
    {
        var free = new FakeClaim(available: true);
        var broken = new FakeClaim(available: true, throws: true);

        Assert.Throws<IOException>(() => new CompositeSingleInstance(free, broken).TryAcquire("/any"));
        Assert.Equal(1, free.Released);
    }

    // ---- Part 6 task 2: the mutex is keyed on the shared root, the lock file on the data root ----

    [Fact]
    public void TheCompositeGivesEachPartItsRoot()
    {
        var keyed = new RecordingClaim(usesSharedRoot: true);
        var plain = new RecordingClaim(usesSharedRoot: false);
        var composite = new CompositeSingleInstance(keyed, plain);

        using (composite.TryAcquire("data", "shared"))
        {
        }
        using (composite.TryAcquire("only"))
        {
        }

        Assert.Equal(["shared", "only"], keyed.Roots);
        Assert.Equal(["data", "only"], plain.Roots);
    }

    /// <summary>A packaged and an unpackaged copy have different data roots but one shared root: the second copy
    /// finds the mutex taken and quits.</summary>
    [Fact]
    public void OnWindowsTwoDataRootsWithOneSharedRootAreOneCopy()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The named mutex exists only on Windows.");
        using var a = new TempDirectory("miploo-instance-a");
        using var b = new TempDirectory("miploo-instance-b");
        using var shared = new TempDirectory("miploo-instance-shared");
        var instance = PlatformFactory.Create(WindowMode.Auto, new AppLog()).SingleInstance;

        using var first = instance.TryAcquire(a.Path, shared.Path);
        using var second = instance.TryAcquire(b.Path, shared.Path);

        Assert.NotNull(first);
        Assert.Null(second);
    }

    private sealed class RecordingClaim(bool usesSharedRoot) : ISingleInstance
    {
        public List<string> Roots { get; } = [];

        public IDisposable? TryAcquire(string dataRoot)
        {
            Roots.Add(dataRoot);
            return new MemoryStream();
        }

        public IDisposable? TryAcquire(string dataRoot, string sharedRoot)
        {
            if (!usesSharedRoot)
            {
                return TryAcquire(dataRoot);
            }
            Roots.Add(sharedRoot);
            return new MemoryStream();
        }
    }

    private sealed class FakeClaim(bool available, bool throws = false) : ISingleInstance
    {
        private static long s_clock;

        public int Released { get; private set; }
        public long ReleasedAt { get; private set; }

        public IDisposable? TryAcquire(string dataRoot)
        {
            if (throws)
            {
                throw new IOException("broken");
            }
            return available ? new Release(this) : null;
        }

        private sealed class Release(FakeClaim owner) : IDisposable
        {
            private bool _done;

            public void Dispose()
            {
                if (_done)
                {
                    return;
                }
                _done = true;
                owner.Released++;
                owner.ReleasedAt = Interlocked.Increment(ref s_clock);
            }
        }
    }
}

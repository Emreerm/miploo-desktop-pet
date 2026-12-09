using Miploo.App.Platform;

namespace Miploo.App.Tests;

/// <summary>Part 6 task 2: whether the app runs from its MSIX package, read through a scripted
/// <c>GetCurrentPackageFamilyName</c>; no real package identity is touched.</summary>
public sealed class PackageInfoTests
{
    private const string Family = "Miploo.Placeholder_8wekyb3d8bbwe";

    /// <summary>The call as Windows answers it: a too-small buffer gets 122 and the needed length (with the
    /// terminating null), a large enough one gets 0 and the name.</summary>
    private static PackageInfo.FamilyNameCall Packaged(string name, List<uint>? lengths = null) =>
        (ref uint length, char[]? buffer) =>
        {
            lengths?.Add(length);
            var needed = (uint)name.Length + 1;
            if (buffer is null || length < needed)
            {
                length = needed;
                return PackageInfo.InsufficientBuffer;
            }
            name.CopyTo(0, buffer, 0, name.Length);
            buffer[name.Length] = '\0';
            length = needed;
            return 0;
        };

    private static PackageInfo.FamilyNameCall Fails(int result) => (ref uint length, char[]? buffer) => result;

    [Fact]
    public void APackagedProcessReadsItsFamilyName()
    {
        var lengths = new List<uint>();

        var package = PackageInfo.Read(Packaged(Family, lengths));

        Assert.True(package.IsPackaged);
        Assert.Equal(Family, package.FamilyName);
        Assert.Equal([0u, (uint)Family.Length + 1], lengths);
    }

    [Fact]
    public void NoPackageIsNotPackaged()
    {
        var package = PackageInfo.Read(Fails(PackageInfo.NoPackage));

        Assert.False(package.IsPackaged);
        Assert.Null(package.FamilyName);
    }

    [Theory]
    [InlineData(87)] // ERROR_INVALID_PARAMETER
    [InlineData(5)]
    [InlineData(0)] // "success" with no buffer: never a usable name
    public void AnyOtherAnswerIsNotPackaged(int result)
    {
        Assert.False(PackageInfo.Read(Fails(result)).IsPackaged);
    }

    [Fact]
    public void ASecondCallThatFailsIsNotPackaged()
    {
        var calls = 0;
        var package = PackageInfo.Read((ref uint length, char[]? buffer) =>
        {
            calls++;
            length = 40;
            return PackageInfo.InsufficientBuffer;
        });

        Assert.False(package.IsPackaged);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void AnEmptyNameIsNotPackaged()
    {
        Assert.False(PackageInfo.Read(Packaged("")).IsPackaged);
    }

    public static TheoryData<string> Throws => ["dll", "entry", "other"];

    /// <summary>Windows before 8 has no such function; any failure of the call reads as not packaged.</summary>
    [Theory]
    [MemberData(nameof(Throws))]
    public void ACallThatThrowsIsNotPackaged(string kind)
    {
        Exception error = kind switch
        {
            "dll" => new DllNotFoundException("kernel32"),
            "entry" => new EntryPointNotFoundException("GetCurrentPackageFamilyName"),
            _ => new InvalidOperationException("odd"),
        };

        var package = PackageInfo.Read((ref uint length, char[]? buffer) => throw error);

        Assert.False(package.IsPackaged);
        Assert.Null(package.FamilyName);
    }

    [Fact]
    public void TheNotPackagedDefaultIsWhatOtherSystemsGet()
    {
        Assert.False(NotPackaged.Instance.IsPackaged);
        Assert.Null(NotPackaged.Instance.FamilyName);
        IPlatform fallback = new FallbackPlatform();
        Assert.Same(NotPackaged.Instance, fallback.Package);
    }
}

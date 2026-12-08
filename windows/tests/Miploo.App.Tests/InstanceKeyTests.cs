using Miploo.App.Platform;

namespace Miploo.App.Tests;

public sealed class InstanceKeyTests
{
    [Fact]
    public void TheNameIsLocalMiplooAndSixteenLowercaseHexDigits()
    {
        var name = InstanceKey.MutexName(Path.Combine(Path.GetTempPath(), "root"), isWindows: true);

        Assert.Matches(@"^Local\\Miploo-[0-9a-f]{16}$", name);
    }

    [Fact]
    public void TheDigestIsTheStartOfTheSha256OfTheNormalisedPath()
    {
        // A pinned value: a change of the digest would let an old and a new copy run on one library.
        // sha256("C:\\USERS\\A\\APPDATA\\LOCAL\\MIPLOO" as UTF-8) starts aaadcf00267f80c7.
        Assert.Equal("Local\\Miploo-aaadcf00267f80c7",
            InstanceKey.MutexNameForNormalised("C:\\USERS\\A\\APPDATA\\LOCAL\\MIPLOO"));
    }

    [Fact]
    public void OnWindowsCaseDoesNotMatter()
    {
        var root = Path.Combine(Path.GetTempPath(), "Some Root");

        Assert.Equal(InstanceKey.MutexName(root.ToLowerInvariant(), isWindows: true),
            InstanceKey.MutexName(root.ToUpperInvariant(), isWindows: true));
    }

    [Fact]
    public void ElsewhereCaseMatters()
    {
        var root = Path.Combine(Path.GetTempPath(), "Some Root");

        Assert.NotEqual(InstanceKey.MutexName(root.ToLowerInvariant(), isWindows: false),
            InstanceKey.MutexName(root.ToUpperInvariant(), isWindows: false));
    }

    [Fact]
    public void UpperCasingIgnoresTheCurrentCulture()
    {
        var original = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            var withTurkishCulture = InstanceKey.Normalise(Path.Combine(Path.GetTempPath(), "miploo"), isWindows: true);
            Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            var withInvariantCulture = InstanceKey.Normalise(Path.Combine(Path.GetTempPath(), "miploo"), isWindows: true);

            Assert.Equal(withInvariantCulture, withTurkishCulture);
            Assert.EndsWith("MIPLOO", withTurkishCulture, StringComparison.Ordinal);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = original;
        }
    }

    [Fact]
    public void TrailingSeparatorsAndDotSegmentsAreRemoved()
    {
        var root = Path.Combine(Path.GetTempPath(), "root");
        var sep = Path.DirectorySeparatorChar;

        Assert.Equal(InstanceKey.Normalise(root, false), InstanceKey.Normalise(root + sep + sep, false));
        Assert.Equal(InstanceKey.Normalise(root, false), InstanceKey.Normalise(Path.Combine(root, "x", ".."), false));
    }

    [Fact]
    public void AFileSystemRootKeepsItsSeparator()
    {
        var systemRoot = Path.GetPathRoot(Path.GetTempPath())!;

        Assert.Equal(Path.GetFullPath(systemRoot), InstanceKey.Normalise(systemRoot, isWindows: false));
    }
}

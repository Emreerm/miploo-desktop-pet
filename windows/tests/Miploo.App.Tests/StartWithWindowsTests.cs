using System.Security;
using Miploo.App.Platform;
using Miploo.App.Shell;

namespace Miploo.App.Tests;

/// <summary>The start-with-Windows entry over a fake Run key: the real registry is never touched.</summary>
public sealed class StartWithWindowsTests
{
    private const string Exe = @"C:\Users\Ada\Apps\Miploo\Miploo.exe";
    private readonly FakeRunKey _key = new();
    private readonly List<string> _warnings = [];

    private StartWithWindows Make(string? exe = Exe) => new(_key, exe, _warnings.Add);

    public static TheoryData<string?, StartState> Values => new()
    {
        { null, StartState.Off },
        { $"\"{Exe}\"", StartState.On },
        { Exe, StartState.On },
        { $"\"{Exe.ToUpperInvariant()}\"", StartState.On },
        { $"  \"{Exe}\"  ", StartState.On },
        { $"\"{Exe.ToLowerInvariant()}", StartState.Off },
        { @"""C:\Users\Ada\Downloads\Miploo-1.0\Miploo.exe""", StartState.Off },
        { $"\"{Exe}\" --minimized", StartState.Off },
        { "", StartState.Off },
        { "\"\"", StartState.Off },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void TheStateIsOnOnlyForThisCopysPath(string? stored, StartState expected)
    {
        if (stored is not null)
        {
            _key.Values[StartWithWindows.ValueName] = stored;
        }

        Assert.Equal(expected, Make().State);
    }

    [Fact]
    public void TurningOnWritesTheQuotedPathUnderTheAppsName()
    {
        var start = Make();

        start.Set(true);

        Assert.Equal($"\"{Exe}\"", _key.Values["Miploo"]);
        Assert.Equal(StartState.On, start.State);
        Assert.Empty(_warnings);
    }

    /// <summary>A value left by an older or moved copy (or a deleted zip folder) reads Off and is replaced.</summary>
    [Fact]
    public void AStalePathIsReplacedWhenTurnedOn()
    {
        _key.Values["Miploo"] = @"""D:\old\Miploo.exe""";
        var start = Make();
        Assert.Equal(StartState.Off, start.State);

        start.Set(true);

        Assert.Equal($"\"{Exe}\"", _key.Values["Miploo"]);
        Assert.Equal(StartState.On, start.State);
    }

    [Fact]
    public void TurningOffDeletesTheValue()
    {
        _key.Values["Miploo"] = $"\"{Exe}\"";
        var start = Make();

        start.Set(false);

        Assert.False(_key.Values.ContainsKey("Miploo"));
        Assert.Equal(StartState.Off, start.State);
    }

    [Fact]
    public void TurningOffWithoutAValueIsNotAnError()
    {
        var start = Make();

        start.Set(false);

        Assert.Equal(StartState.Off, start.State);
        Assert.Empty(_warnings);
    }

    [Fact]
    public void AValueRemovedByTheUserWhileOnReadsOff()
    {
        var start = Make();
        start.Set(true);

        _key.Values.Remove("Miploo");

        Assert.Equal(StartState.Off, start.State);
    }

    [Fact]
    public void OtherValuesInTheRunKeyAreLeftAlone()
    {
        _key.Values["OneDrive"] = @"""C:\OneDrive.exe"" /background";
        var start = Make();

        start.Set(true);
        start.Set(false);

        Assert.Equal(@"""C:\OneDrive.exe"" /background", _key.Values["OneDrive"]);
    }

    public static TheoryData<string> Refusals => ["access", "security", "io"];

    private static Exception Refusal(string kind) => kind switch
    {
        "access" => new UnauthorizedAccessException("denied"),
        "security" => new SecurityException("policy"),
        _ => new IOException("key deleted"),
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void ARefusedReadIsUnavailableForTheSession(string kind)
    {
        _key.ReadFails = Refusal(kind);
        var start = Make();

        Assert.Equal(StartState.Unavailable, start.State);
        _key.ReadFails = null;
        _key.Values["Miploo"] = $"\"{Exe}\"";
        Assert.Equal(StartState.Unavailable, start.State);
        Assert.Single(_warnings);
    }

    [Theory]
    [MemberData(nameof(Refusals))]
    public void ARefusedWriteIsUnavailableForTheSession(string kind)
    {
        _key.WriteFails = Refusal(kind);
        var start = Make();

        start.Set(true);

        Assert.Equal(StartState.Unavailable, start.State);
        Assert.Single(_warnings);
        _key.WriteFails = null;
        var writes = _key.Writes;
        start.Set(true);
        Assert.Equal(writes, _key.Writes);
        Assert.Equal(StartState.Unavailable, start.State);
    }

    [Theory]
    [MemberData(nameof(Refusals))]
    public void ARefusedDeleteIsUnavailableForTheSession(string kind)
    {
        _key.Values["Miploo"] = $"\"{Exe}\"";
        _key.DeleteFails = Refusal(kind);
        var start = Make();

        start.Set(false);

        Assert.Equal(StartState.Unavailable, start.State);
        Assert.Single(_warnings);
    }

    [Fact]
    public void WithoutAnExecutablePathItIsUnavailableAndTouchesNothing()
    {
        var start = Make(exe: null);

        start.Set(true);

        Assert.Equal(StartState.Unavailable, start.State);
        Assert.Equal(0, _key.Reads + _key.Writes + _key.Deletes);
    }

    [Fact]
    public void AProgrammingErrorIsNotSwallowed()
    {
        _key.ReadFails = new InvalidOperationException("bug");
        Assert.Throws<InvalidOperationException>(() => Make().State);
    }

    [Fact]
    public void TheFallbackIsUnavailable()
    {
        var start = NoStartWithWindows.Instance;
        start.Set(true);
        Assert.Equal(StartState.Unavailable, start.State);
    }

    [Theory]
    [InlineData("\"C:\\A\\Miploo.exe\"", "C:\\a\\miploo.exe", true)]
    [InlineData("C:\\A\\Miploo.exe", "C:\\A\\Miploo.exe", true)]
    [InlineData("'C:\\A\\Miploo.exe'", "C:\\A\\Miploo.exe", false)]
    [InlineData("\"C:\\A\\Miploo.exe\" -x", "C:\\A\\Miploo.exe", false)]
    [InlineData("C:\\A\\Miploo.ex", "C:\\A\\Miploo.exe", false)]
    public void PathsCompareWithoutCaseOrSurroundingQuotes(string stored, string exe, bool same)
    {
        Assert.Equal(same, StartWithWindows.SamePath(stored, exe));
    }

    private sealed class FakeRunKey : IRunKey
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Exception? ReadFails { get; set; }

        public Exception? WriteFails { get; set; }

        public Exception? DeleteFails { get; set; }

        public int Reads { get; private set; }

        public int Writes { get; private set; }

        public int Deletes { get; private set; }

        public string? Read(string name)
        {
            Reads++;
            if (ReadFails is { } error)
            {
                throw error;
            }
            return Values.GetValueOrDefault(name);
        }

        public void Write(string name, string value)
        {
            Writes++;
            if (WriteFails is { } error)
            {
                throw error;
            }
            Values[name] = value;
        }

        public void Delete(string name)
        {
            Deletes++;
            if (DeleteFails is { } error)
            {
                throw error;
            }
            Values.Remove(name);
        }
    }
}

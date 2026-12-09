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

    /// <summary>Part 6 task 1: the warnings name the error's kind, never its message.</summary>
    [Fact]
    public void ARefusalLogsTheKindNotThePath()
    {
        _key.WriteFails = LeakyErrors.Access();
        var start = Make();

        start.Set(true);

        LeakyErrors.AssertKindOnly(Assert.Single(_warnings), nameof(UnauthorizedAccessException));
    }

    [Fact]
    public void AnUnreadableApprovalLogsTheKindNotThePath()
    {
        _key.Values["Miploo"] = $"\"{Exe}\"";
        _key.ApprovalReadFails = LeakyErrors.Io();

        _ = Make().State;

        LeakyErrors.AssertKindOnly(Assert.Single(_warnings), nameof(IOException));
    }

    /// <summary>The line logged when no Run value may be written names the exe, never its folder (which holds the
    /// Windows user name).</summary>
    [Theory]
    [InlineData(@"C:\Users\Ada.Lovelace\AppData\Local\Temp\Temp1_Miploo.zip\Miploo.exe", "Miploo.exe")]
    [InlineData(@"C:\Users\Ada.Lovelace\.dotnet\dotnet.exe", "dotnet.exe")]
    [InlineData(null, "an unknown executable")]
    public void TheUnavailableLineNamesTheExeOnly(string? processPath, string named)
    {
        var line = StartWithWindows.UnavailableLine(processPath);

        Assert.Contains($"unavailable for {named} (", line, StringComparison.Ordinal);
        Assert.DoesNotContain(LeakyErrors.UserName, line, StringComparison.Ordinal);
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

    // ---- Task Manager's Startup tab: StartupApproved\Run (binary, same name; even first byte = enabled) ----

    public static TheoryData<string, string, StartState> ApprovalTable()
    {
        var data = new TheoryData<string, string, StartState>();
        foreach (var approval in new[] { "absent", "enabled", "enabled6", "disabled", "disabled7", "unreadable", "empty", "wrongType" })
        {
            var disabled = approval.StartsWith("disabled", StringComparison.Ordinal);
            data.Add(approval, "absent", StartState.Off);
            data.Add(approval, "equal", disabled ? StartState.Off : StartState.On);
            data.Add(approval, "stale", StartState.Off);
        }
        return data;
    }

    private void Arrange(string approval, string run)
    {
        switch (run)
        {
            case "equal":
                _key.Values["Miploo"] = $"\"{Exe}\"";
                break;
            case "stale":
                _key.Values["Miploo"] = @"""D:\old\Miploo.exe""";
                break;
        }
        switch (approval)
        {
            case "enabled":
                _key.Approvals["Miploo"] = [0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
                break;
            case "enabled6":
                _key.Approvals["Miploo"] = [0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
                break;
            case "disabled":
                _key.Approvals["Miploo"] = [0x03, 0, 0, 0, 0x10, 0x5B, 0xE2, 0x81, 0x6F, 0x67, 0xDA, 0x01];
                break;
            case "disabled7":
                _key.Approvals["Miploo"] = [0x07, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
                break;
            case "unreadable":
                _key.ApprovalReadFails = new UnauthorizedAccessException("denied");
                break;
            case "empty":
                _key.Approvals["Miploo"] = [];
                break;
            case "wrongType":
                // A value that is not REG_BINARY: the Windows key reports it as malformed (an empty array).
                _key.Approvals["Miploo"] = [];
                break;
        }
    }

    /// <summary>The state crossed over the approval value: only a disabled approval (odd first byte) turns an equal
    /// Run value Off; an unreadable or malformed approval is reported from the Run value alone.</summary>
    [Theory]
    [MemberData(nameof(ApprovalTable))]
    public void TheStateFollowsTaskManagersApproval(string approval, string run, StartState expected)
    {
        Arrange(approval, run);

        Assert.Equal(expected, Make().State);
        Assert.Equal(0, _key.Writes + _key.Deletes + _key.ApprovalDeletes);
    }

    [Theory]
    [MemberData(nameof(ApprovalTable))]
    public void TurningOnWritesTheRunValueAndClearsOurApproval(string approval, string run, StartState before)
    {
        _ = before;
        Arrange(approval, run);
        _key.Approvals["OneDrive"] = [0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        var start = Make();

        start.Set(true);

        Assert.Equal($"\"{Exe}\"", _key.Values["Miploo"]);
        Assert.False(_key.Approvals.ContainsKey("Miploo"));
        Assert.True(_key.Approvals.ContainsKey("OneDrive"));
        Assert.Equal(StartState.On, start.State);
    }

    [Theory]
    [MemberData(nameof(ApprovalTable))]
    public void TurningOffDeletesTheRunValueAndLeavesTheApprovalAlone(string approval, string run, StartState before)
    {
        _ = before;
        Arrange(approval, run);
        var approvalBefore = _key.Approvals.GetValueOrDefault("Miploo");
        var start = Make();

        start.Set(false);

        Assert.False(_key.Values.ContainsKey("Miploo"));
        Assert.Equal(approvalBefore, _key.Approvals.GetValueOrDefault("Miploo"));
        Assert.Equal(0, _key.ApprovalDeletes);
        Assert.Equal(StartState.Off, start.State);
    }

    /// <summary>The scenario of the review: disabled in Task Manager, then off and on again from the menu.</summary>
    [Fact]
    public void DisabledInTaskManagerThenOffAndOnAgainStartsAtLogin()
    {
        var start = Make();
        start.Set(true);
        _key.Approvals["Miploo"] = [0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        Assert.Equal(StartState.Off, start.State);

        start.Set(false);
        start.Set(true);

        Assert.Equal(StartState.On, start.State);
        Assert.False(_key.Approvals.ContainsKey("Miploo"));
    }

    [Fact]
    public void AnUnreadableApprovalWarnsOnceAndStaysAvailable()
    {
        _key.Values["Miploo"] = $"\"{Exe}\"";
        _key.ApprovalReadFails = new IOException("locked");
        var start = Make();

        Assert.Equal(StartState.On, start.State);
        Assert.Equal(StartState.On, start.State);
        Assert.Single(_warnings);
        start.Set(false);
        Assert.Equal(StartState.Off, start.State);
    }

    [Theory]
    [MemberData(nameof(Refusals))]
    public void ARefusedApprovalDeleteIsUnavailableForTheSession(string kind)
    {
        _key.Approvals["Miploo"] = [0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        _key.ApprovalDeleteFails = Refusal(kind);
        var start = Make();

        start.Set(true);

        Assert.Equal(StartState.Unavailable, start.State);
        Assert.Single(_warnings);
    }

    [Fact]
    public void ApprovalBytesAreReadByTheParityOfTheFirstByte()
    {
        Assert.False(StartWithWindows.DisabledByUser(null));
        Assert.False(StartWithWindows.DisabledByUser([]));
        Assert.False(StartWithWindows.DisabledByUser([0x02]));
        Assert.False(StartWithWindows.DisabledByUser([0x00, 0x01]));
        Assert.True(StartWithWindows.DisabledByUser([0x03]));
        Assert.True(StartWithWindows.DisabledByUser([0x07, 0, 0, 0]));
        Assert.True(StartWithWindows.DisabledByUser([0x01]));
    }

    // ---- which executable the entry may name (review M-5 c, d) ----

    [Theory]
    [InlineData(@"C:\Apps\Miploo\Miploo.exe", @"C:\Users\Ada\AppData\Local\Temp\", @"C:\Apps\Miploo\Miploo.exe")]
    [InlineData(@"C:\Program Files\dotnet\dotnet.exe", @"C:\Temp\", null)]
    [InlineData(@"/usr/local/share/dotnet/dotnet", "/tmp/", null)]
    [InlineData(@"C:\Users\Ada\AppData\Local\Temp\Temp1_Miploo.zip\Miploo.exe", @"C:\Users\Ada\AppData\Local\Temp\", null)]
    [InlineData(@"c:\users\ada\appdata\local\temp\Temp1_Miploo.zip\Miploo.exe", @"C:\Users\Ada\AppData\Local\Temp\", null)]
    [InlineData(@"C:\Users\Ada\AppData\Local\TempApps\Miploo.exe", @"C:\Users\Ada\AppData\Local\Temp\", @"C:\Users\Ada\AppData\Local\TempApps\Miploo.exe")]
    [InlineData(null, @"C:\Temp\", null)]
    [InlineData("", @"C:\Temp\", null)]
    public void OnlyAnInstalledAppIsOffered(string? processPath, string tempPath, string? expected)
    {
        Assert.Equal(expected, StartWithWindows.ExecutableFor(processPath, tempPath));
    }

    internal sealed class FakeRunKey : IRunKey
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

        public Dictionary<string, byte[]> Approvals { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Exception? ApprovalReadFails { get; set; }

        public Exception? ApprovalDeleteFails { get; set; }

        public int ApprovalDeletes { get; private set; }

        public byte[]? ReadApproval(string name)
        {
            if (ApprovalReadFails is { } error)
            {
                throw error;
            }
            return Approvals.GetValueOrDefault(name);
        }

        public void DeleteApproval(string name)
        {
            ApprovalDeletes++;
            if (ApprovalDeleteFails is { } error)
            {
                throw error;
            }
            Approvals.Remove(name);
        }
    }
}

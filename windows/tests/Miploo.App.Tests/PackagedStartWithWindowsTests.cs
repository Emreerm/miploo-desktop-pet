using Miploo.App.Platform;
using Miploo.App.Platform.Windows;
using Miploo.App.Shell;

namespace Miploo.App.Tests;

/// <summary>Part 6 task 3: "Start with Windows" in the Store copy, over a fake startup task (the package's
/// <c>MiplooStartup</c>); no real package, task or registry is touched.</summary>
public sealed class PackagedStartWithWindowsTests
{
    private readonly FakeStartupTask _task = new();
    private readonly List<string> _warnings = [];

    private PackagedStartWithWindows Make() => new(_task, _warnings.Add);

    public static TheoryData<StartupTaskState, StartState> States => new()
    {
        { StartupTaskState.Enabled, StartState.On },
        // Review p6 M1: on, and only the administrator can turn it off: checked and greyed.
        { StartupTaskState.EnabledByPolicy, StartState.Locked },
        { StartupTaskState.Disabled, StartState.Off },
        // Only the user can turn it back on (Task Manager, Settings > Apps > Startup): shown unchecked and disabled.
        { StartupTaskState.DisabledByUser, StartState.Unavailable },
        { StartupTaskState.DisabledByPolicy, StartState.Unavailable },
        { (StartupTaskState)42, StartState.Unavailable },
    };

    [Theory]
    [MemberData(nameof(States))]
    public void TheStateIsTheTasksState(StartupTaskState task, StartState expected)
    {
        _task.State = task;

        Assert.Equal(expected, Make().State);
        Assert.Empty(_warnings);
    }

    /// <summary>Read from the task on every call, so a change in Task Manager shows at the next menu.</summary>
    [Fact]
    public void TheStateIsReadEveryTime()
    {
        var start = Make();
        _task.State = StartupTaskState.Enabled;
        Assert.Equal(StartState.On, start.State);

        _task.State = StartupTaskState.DisabledByUser;

        Assert.Equal(StartState.Unavailable, start.State);
    }

    [Fact]
    public void TurningOnRequestsTheTask()
    {
        var start = Make();

        start.Set(true);

        Assert.Equal(1, _task.Requests);
        Assert.Equal(StartState.On, start.State);
        Assert.Empty(_warnings);
    }

    [Fact]
    public void TurningOffDisablesTheTask()
    {
        _task.State = StartupTaskState.Enabled;
        var start = Make();

        start.Set(false);

        Assert.Equal(1, _task.Disables);
        Assert.Equal(StartState.Off, start.State);
    }

    /// <summary>The user's "disabled" is never overridden: no request is made, the item stays off.</summary>
    [Theory]
    [InlineData(StartupTaskState.DisabledByUser)]
    [InlineData(StartupTaskState.DisabledByPolicy)]
    [InlineData(StartupTaskState.EnabledByPolicy)]
    public void ATaskTheUserOrPolicyHoldsIsNotChanged(StartupTaskState state)
    {
        _task.State = state;
        var start = Make();

        start.Set(true);
        start.Set(false);

        Assert.Equal(0, _task.Requests + _task.Disables);
        Assert.Equal(PackagedStartWithWindows.Map(state), start.State);
    }

    /// <summary>A request that leaves the task off (the user disabled it meanwhile) is logged once; the state shows
    /// what the task really is, never a pretended On.</summary>
    [Fact]
    public void ARefusedRequestIsLoggedAndShowsTheRealState()
    {
        _task.RequestResult = StartupTaskState.DisabledByUser;
        var start = Make();

        start.Set(true);

        Assert.Equal(StartState.Unavailable, start.State);
        var warning = Assert.Single(_warnings);
        Assert.Equal("start with Windows: the startup task stayed DisabledByUser", warning);
    }

    [Fact]
    public void AnEnabledByPolicyAnswerIsLockedOnWithoutAWarning()
    {
        _task.RequestResult = StartupTaskState.EnabledByPolicy;
        var start = Make();

        start.Set(true);

        Assert.Equal(StartState.Locked, start.State);
        Assert.Empty(_warnings);
    }

    public static TheoryData<string> Calls => ["state", "request", "disable"];

    /// <summary>A call that throws makes the entry unavailable for the session with one line naming the error's
    /// kind; nothing is thrown to the menu and the task is not called again.</summary>
    [Theory]
    [MemberData(nameof(Calls))]
    public void ACallThatThrowsIsUnavailableForTheSession(string call)
    {
        var start = Make();
        if (call == "disable")
        {
            _task.State = StartupTaskState.Enabled;
        }
        _task.Fails = call;

        if (call == "state")
        {
            Assert.Equal(StartState.Unavailable, start.State);
        }
        else
        {
            start.Set(call == "request");
        }
        _task.Fails = null;

        Assert.Equal(StartState.Unavailable, start.State);
        start.Set(true);
        start.Set(false);
        Assert.Equal(StartState.Unavailable, start.State);
        LeakyErrors.AssertKindOnly(Assert.Single(_warnings), "COMException");
    }

    /// <summary>The task could not be found or opened at all (no package extension, activation refused).</summary>
    [Fact]
    public void NoTaskIsUnavailableAndSilent()
    {
        var start = new PackagedStartWithWindows(null, _warnings.Add);

        start.Set(true);

        Assert.Equal(StartState.Unavailable, start.State);
        Assert.Empty(_warnings);
    }

    // ---- Which entry the platform uses ----

    private sealed record FakePackage(bool IsPackaged, string? FamilyName) : IPackageInfo;

    /// <summary>Packaged copies never read or write the Run key; unpackaged copies never touch the startup task.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachCopyUsesOnlyItsOwnMechanism(bool packaged)
    {
        var key = new StartWithWindowsTests.FakeRunKey();
        var keysMade = 0;
        var tasksMade = 0;

        var start = StartWithWindowsChoice.Create(new FakePackage(packaged, packaged ? "Miploo_x" : null),
            () => { keysMade++; return key; },
            () => { tasksMade++; return _task; },
            @"C:\Apps\Miploo\Miploo.exe", _warnings.Add);
        start.Set(true);
        _ = start.State;
        start.Set(false);

        if (packaged)
        {
            Assert.IsType<PackagedStartWithWindows>(start);
            Assert.Equal(0, keysMade);
            Assert.Equal(1, tasksMade);
            Assert.Equal(1, _task.Requests);
        }
        else
        {
            Assert.IsType<StartWithWindows>(start);
            Assert.Equal(0, tasksMade);
            Assert.Equal(0, _task.Requests + _task.Disables + _task.StateReads);
            Assert.True(key.Writes > 0);
        }
    }

    /// <summary>A startup task that cannot be opened (the factory throws) leaves the packaged entry unavailable with
    /// one line; it never falls back to the Run key.</summary>
    [Fact]
    public void ATaskThatCannotBeOpenedIsUnavailableNotTheRunKey()
    {
        var keysMade = 0;

        var start = StartWithWindowsChoice.Create(new FakePackage(true, "Miploo_x"),
            () => { keysMade++; return new StartWithWindowsTests.FakeRunKey(); },
            () => throw new System.Runtime.InteropServices.COMException(LeakyErrors.FilePath, unchecked((int)0x80004002)),
            @"C:\Apps\Miploo\Miploo.exe", _warnings.Add);

        Assert.Equal(StartState.Unavailable, start.State);
        Assert.Equal(0, keysMade);
        LeakyErrors.AssertKindOnly(Assert.Single(_warnings), "COMException");
    }

    internal sealed class FakeStartupTask : IStartupTask
    {
        private StartupTaskState _state = StartupTaskState.Disabled;

        /// <summary>"state", "request" or "disable": that call throws.</summary>
        public string? Fails { get; set; }

        /// <summary>What a request leaves; Enabled when null.</summary>
        public StartupTaskState? RequestResult { get; set; }

        public int Requests { get; private set; }
        public int Disables { get; private set; }
        public int StateReads { get; private set; }

        public StartupTaskState State
        {
            get
            {
                StateReads++;
                Throw("state");
                return _state;
            }
            set => _state = value;
        }

        public StartupTaskState RequestEnable()
        {
            Requests++;
            Throw("request");
            _state = RequestResult ?? StartupTaskState.Enabled;
            return _state;
        }

        public void Disable()
        {
            Disables++;
            Throw("disable");
            _state = _state is StartupTaskState.Enabled ? StartupTaskState.Disabled : _state;
        }

        private void Throw(string call)
        {
            if (Fails == call)
            {
                throw new System.Runtime.InteropServices.COMException($"Element not found: {LeakyErrors.FilePath}",
                    unchecked((int)0x80070490));
            }
        }
    }
}

using Miploo.App.Shell;

namespace Miploo.App.Platform.Windows;

/// <summary>"Start with Windows" for the copy installed from its MSIX package: the package's startup task
/// <see cref="TaskId"/>, declared disabled in the manifest (the Store requires the user to turn it on). The state is
/// read from the task on every call: Enabled is <see cref="StartState.On"/>, enabled by policy is
/// <see cref="StartState.Locked"/> (checked and disabled: the app cannot turn it off), Disabled is
/// <see cref="StartState.Off"/>; disabled by the user (Task Manager, Settings &gt; Apps &gt; Startup) or by policy is
/// <see cref="StartState.Unavailable"/>, so the item shows unchecked and disabled: the app cannot turn it on and never
/// pretends to. A request that leaves the task off is logged and the state shows what the task really is. A call
/// that throws makes the entry unavailable for the session (one line). No P/Invoke here: the task comes in through
/// <see cref="IStartupTask"/>, so the rule is tested on every system. Thread-safe; calls may block, so the menu sets
/// it off the UI thread.</summary>
public sealed class PackagedStartWithWindows : IStartWithWindows
{
    /// <summary>The manifest's <c>uap5:StartupTask TaskId</c> (windows/packaging/AppxManifest.template.xml).</summary>
    public const string TaskId = "MiplooStartup";

    private readonly IStartupTask? _task;
    private readonly Action<string>? _warn;
    private readonly Lock _lock = new();
    private bool _refused;

    /// <param name="task">Null when it could not be opened: always unavailable.</param>
    public PackagedStartWithWindows(IStartupTask? task, Action<string>? warn = null)
    {
        _task = task;
        _warn = warn;
    }

    public StartState State
    {
        get
        {
            if (Usable() is not { } task)
            {
                return StartState.Unavailable;
            }
            try
            {
                return Map(task.State);
            }
#pragma warning disable CA1031 // The system's own call: any failure leaves the entry unavailable, never the menu broken.
            catch (Exception error)
#pragma warning restore CA1031
            {
                Refused("read", error);
                return StartState.Unavailable;
            }
        }
    }

    public void Set(bool on)
    {
        if (Usable() is not { } task)
        {
            return;
        }
        try
        {
            var state = task.State;
            if (state is StartupTaskState.DisabledByUser or StartupTaskState.DisabledByPolicy or StartupTaskState.EnabledByPolicy)
            {
                // Only the user (or the administrator) can change it; the item is disabled, this is a stale click.
                return;
            }
            if (on)
            {
                var result = task.RequestEnable();
                if (Map(result) is not (StartState.On or StartState.Locked))
                {
                    _warn?.Invoke($"start with Windows: the startup task stayed {Name(result)}");
                }
            }
            else
            {
                task.Disable();
            }
        }
#pragma warning disable CA1031 // As above.
        catch (Exception error)
#pragma warning restore CA1031
        {
            Refused(on ? "enable" : "disable", error);
        }
    }

    public static StartState Map(StartupTaskState state) => state switch
    {
        StartupTaskState.Enabled => StartState.On,
        StartupTaskState.EnabledByPolicy => StartState.Locked,
        StartupTaskState.Disabled => StartState.Off,
        _ => StartState.Unavailable,
    };

    private static string Name(StartupTaskState state) =>
        Enum.IsDefined(state) ? state.ToString() : "in an unknown state";

    private IStartupTask? Usable()
    {
        lock (_lock)
        {
            return _refused ? null : _task;
        }
    }

    private void Refused(string what, Exception error)
    {
        lock (_lock)
        {
            if (_refused)
            {
                return;
            }
            _refused = true;
        }
        _warn?.Invoke($"start with Windows: the startup task's {what} failed ({LogText.Failure(error)}); unavailable this session");
    }
}

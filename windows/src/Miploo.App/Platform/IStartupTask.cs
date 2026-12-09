namespace Miploo.App.Platform;

/// <summary>The WinRT <c>Windows.ApplicationModel.StartupTaskState</c> values.</summary>
public enum StartupTaskState
{
    Disabled = 0,

    /// <summary>The user turned it off in Task Manager or Settings &gt; Apps &gt; Startup; only the user can turn it
    /// on again.</summary>
    DisabledByUser = 1,
    Enabled = 2,
    DisabledByPolicy = 3,
    EnabledByPolicy = 4,
}

/// <summary>The package's startup task (the manifest's <c>uap5:StartupTask</c> in the <c>windows.startupTask</c> extension, id
/// <see cref="Windows.PackagedStartWithWindows.TaskId"/>). Every call may block (the WinRT calls are asynchronous
/// underneath) and may throw; call it off the UI thread. Windows: <c>Windows.WindowsStartupTask</c>.</summary>
public interface IStartupTask
{
    StartupTaskState State { get; }

    /// <summary>Asks Windows to enable the task and returns the state it is left in. For a packaged desktop app no
    /// consent prompt is shown; a task the user or policy disabled stays disabled.</summary>
    StartupTaskState RequestEnable();

    void Disable();
}

/// <summary>Waiting for a WinRT operation by reading its status between pauses, up to a bound. The status and the
/// pause are passed in, so tests script them.</summary>
public static class AsyncWait
{
    public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(20);

    /// <summary>Ten seconds of <see cref="Pause"/>.</summary>
    public const int DefaultMaxPauses = 500;

    public static AsyncWaitResult Until(Func<AsyncWaitStatus> status, Action pause, int maxPauses = DefaultMaxPauses)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(pause);
        for (var paused = 0; ; paused++)
        {
            switch (status())
            {
                case AsyncWaitStatus.Completed:
                    return AsyncWaitResult.Completed;
                case AsyncWaitStatus.Canceled:
                    return AsyncWaitResult.Canceled;
                case AsyncWaitStatus.Started:
                    break;
                default:
                    return AsyncWaitResult.Error;
            }
            if (paused >= maxPauses)
            {
                return AsyncWaitResult.TimedOut;
            }
            pause();
        }
    }
}

/// <summary>The WinRT <c>Windows.Foundation.AsyncStatus</c> values.</summary>
public enum AsyncWaitStatus
{
    Started = 0,
    Completed = 1,
    Canceled = 2,
    Error = 3,
}

public enum AsyncWaitResult
{
    Completed,
    Canceled,
    Error,
    TimedOut,
}

/// <summary>Which "Start with Windows" entry a copy uses: the package's startup task when packaged (the Run key does
/// nothing for a packaged app), the Run key otherwise. Each copy only ever makes its own: a packaged copy never
/// reads or writes the Run key, an unpackaged copy never touches the startup task.</summary>
public static class StartWithWindowsChoice
{
    public static IStartWithWindows Create(IPackageInfo package, Func<IRunKey> runKey, Func<IStartupTask> startupTask,
                                           string? executable, Action<string>? warn)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(runKey);
        ArgumentNullException.ThrowIfNull(startupTask);
        if (!package.IsPackaged)
        {
            return new StartWithWindows(runKey(), executable, warn);
        }
        IStartupTask? task;
        try
        {
            task = startupTask();
        }
#pragma warning disable CA1031 // A task that cannot be opened leaves the entry unavailable; the app goes on.
        catch (Exception error)
#pragma warning restore CA1031
        {
            warn?.Invoke($"start with Windows: the startup task could not be opened ({LogText.Failure(error)}); unavailable");
            task = null;
        }
        return new Windows.PackagedStartWithWindows(task, warn);
    }
}

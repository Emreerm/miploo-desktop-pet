using Avalonia;

namespace Miploo.App.Platform;

/// <summary>Why the primary monitor counts as covered by a full-screen app, or <see cref="None"/>.</summary>
public enum FullScreenCover
{
    /// <summary>Not covered (or the platform cannot tell).</summary>
    None,

    /// <summary>The foreground window covers the whole primary monitor (a video, a borderless game).</summary>
    ForegroundCoversMonitor,

    /// <summary>The shell says a full-screen app, a Direct3D exclusive full-screen app or a presentation runs.</summary>
    NotificationState,

    /// <summary><c>--demo-fullscreen</c>.</summary>
    Demo,
}

/// <summary>Whether a full-screen app covers the primary monitor, where the pets live. The Mac's pet panels never show
/// over a full-screen app (they float above normal windows, not in full-screen Spaces; Swift PetWindow.swift:3-4,
/// :16-17); Windows topmost windows would, so the pets step out of the way (<c>Shell.Visibility</c>).</summary>
public interface IFullScreenWatch
{
    /// <summary>Read at most once a second on the UI thread. May throw; the caller reads a failure as "not
    /// covered".</summary>
    FullScreenCover Cover { get; }

    bool PrimaryMonitorIsCovered => Cover != FullScreenCover.None;
}

/// <summary>Never covered: platforms without a source (the fallback platform, tests).</summary>
public sealed class NoFullScreenWatch : IFullScreenWatch
{
    public static NoFullScreenWatch Instance { get; } = new();

    private NoFullScreenWatch()
    {
    }

    public FullScreenCover Cover => FullScreenCover.None;
}

/// <summary><c>QUERY_USER_NOTIFICATION_STATE</c> (shellapi.h), as <c>SHQueryUserNotificationState</c> reports it.</summary>
public enum UserNotificationState
{
    NotPresent = 1,
    Busy = 2,
    RunningD3DFullScreen = 3,
    PresentationMode = 4,
    AcceptsNotifications = 5,
    QuietTime = 6,
    App = 7,
}

/// <summary>The foreground window as Windows reports it, in physical screen pixels.</summary>
/// <param name="ClassName">Its window class (<c>GetClassNameW</c>).</param>
/// <param name="IsOwnProcess">It belongs to this process.</param>
/// <param name="IsVisible"><c>IsWindowVisible</c>.</param>
/// <param name="IsMinimized"><c>IsIconic</c>.</param>
/// <param name="IsCloaked">DWM cloaks it (another virtual desktop, a suspended Store app): it is not on screen.</param>
/// <param name="HasCaption">Its style has <c>WS_CAPTION</c>: a normal (maximised) window, not a full-screen one.</param>
/// <param name="Bounds">Its rectangle (DWM's extended frame bounds when available, else <c>GetWindowRect</c>).</param>
/// <param name="MonitorBounds">The whole rectangle of the monitor it is on (<c>rcMonitor</c>, not the work area).</param>
/// <param name="MonitorIsPrimary">That monitor is the primary one (<c>MONITORINFOF_PRIMARY</c>).</param>
public sealed record ForegroundWindowInfo(string ClassName, bool IsOwnProcess, bool IsVisible, bool IsMinimized,
    bool IsCloaked, bool HasCaption, PixelRect Bounds, PixelRect MonitorBounds, bool MonitorIsPrimary);

/// <summary>What the full-screen decision reads; each part null when its query failed.</summary>
/// <param name="Foreground">The foreground window; null when there is none or a query about it failed.</param>
/// <param name="Notification">The shell's notification state; null when the query failed.</param>
public sealed record FullScreenSnapshot(ForegroundWindowInfo? Foreground, UserNotificationState? Notification);

/// <summary>The full-screen decision, pure, so it is tested off Windows; <c>Windows.WindowsFullScreenWatch</c> only
/// fills the snapshot.</summary>
public static class FullScreenRules
{
    /// <summary>The desktop (<c>Progman</c>, <c>WorkerW</c>) and the taskbar (<c>Shell_TrayWnd</c>): the shell, which
    /// covers the monitor without being a full-screen app.</summary>
    public static IReadOnlySet<string> ShellClasses { get; } =
        new HashSet<string>(StringComparer.Ordinal) { "Progman", "WorkerW", "Shell_TrayWnd" };

    /// <summary>Covered when the foreground window covers the primary monitor (first), else when the shell's
    /// notification state is busy, a Direct3D exclusive full screen or a presentation. Quiet time and a Store app
    /// running are not full screen. A part whose query failed says nothing.</summary>
    public static FullScreenCover Cover(FullScreenSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Foreground is { } window && CoversPrimaryMonitor(window))
        {
            return FullScreenCover.ForegroundCoversMonitor;
        }
        return snapshot.Notification is UserNotificationState.Busy or UserNotificationState.RunningD3DFullScreen
            or UserNotificationState.PresentationMode
            ? FullScreenCover.NotificationState
            : FullScreenCover.None;
    }

    /// <summary>Another process's visible, uncloaked, unminimised window without a caption whose rectangle contains
    /// the whole primary monitor. A maximised window has a caption, and fills only the work area anyway.</summary>
    private static bool CoversPrimaryMonitor(ForegroundWindowInfo window) =>
        !ShellClasses.Contains(window.ClassName)
        && !window.IsOwnProcess
        && window.IsVisible
        && !window.IsMinimized
        && !window.IsCloaked
        && !window.HasCaption
        && window.MonitorIsPrimary
        && window.MonitorBounds.Width > 0
        && window.MonitorBounds.Height > 0
        && window.Bounds.X <= window.MonitorBounds.X
        && window.Bounds.Y <= window.MonitorBounds.Y
        && window.Bounds.Right >= window.MonitorBounds.Right
        && window.Bounds.Bottom >= window.MonitorBounds.Bottom;

    /// <summary>The reason as the log writes it.</summary>
    public static string LogName(this FullScreenCover cover) => cover switch
    {
        FullScreenCover.ForegroundCoversMonitor => "foreground-covers-monitor",
        FullScreenCover.NotificationState => "notification-state",
        FullScreenCover.Demo => "demo-fullscreen",
        _ => "none",
    };
}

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

    /// <summary>The cover with the window that decided it and the log detail (Windows); a watch that only knows the
    /// reason reads as <see cref="FullScreenReading.Of"/> its <see cref="Cover"/>. May throw, as <see cref="Cover"/>.
    /// </summary>
    FullScreenReading Read() => FullScreenReading.Of(Cover);

    /// <summary>The log detail of <paramref name="reading"/>, asked for only when the pets hide: the Windows watch
    /// reads the foreground process's exe name here, not on every covered second (p3-6 re-review b).</summary>
    string? Describe(FullScreenReading reading) => reading.Detail;
}

/// <summary>One full-screen sample.</summary>
/// <param name="Cover">Why the primary monitor counts as covered, or <see cref="FullScreenCover.None"/>.</param>
/// <param name="Window">With <see cref="FullScreenCover.ForegroundCoversMonitor"/>: an opaque id of the window that
/// covers (its handle), so the pets hide only once the same window covered twice (p3-6 review I3).</param>
/// <param name="Detail">What decided, for the log (p3-6 review I4): class, exe name, style bits, rectangles, primary
/// flag and the shell's state; never a window title.</param>
/// <param name="ForegroundUnknown">The foreground window could not be read (none, or a query failed).</param>
/// <param name="Notification">The shell's state; null when unknown.</param>
public readonly record struct FullScreenReading(FullScreenCover Cover, long? Window = null, string? Detail = null,
    bool ForegroundUnknown = false, UserNotificationState? Notification = null)
{
    public static FullScreenReading Of(FullScreenCover cover) => new(cover);

    /// <summary>The sample cannot see the screen: no cover, and the shell says nobody is present or the session is
    /// locked (p3-6 re-review R1, R2), whatever the foreground window is. While locked Windows reports no foreground
    /// window, or the LockApp CoreWindow (a shell class, so no cover), and "not present"; that says nothing about a
    /// full-screen app still running behind the lock, so it is neither a cover nor an uncover. Every such state is
    /// one in which the pets cannot be seen (locked, screen saver, an inactive session, the secure desktop), and each
    /// ends when the user is back; a real cover in the same sample still wins.</summary>
    /// <param name="locked">The session is locked.</param>
    public bool SeesNothing(bool locked) =>
        Cover == FullScreenCover.None && (Notification == UserNotificationState.NotPresent || locked);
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
/// <param name="Handle">An opaque id of the window (its handle), to tell two samples of it apart from two windows.</param>
/// <param name="IsZoomed">Its style has <c>WS_MAXIMIZE</c>: maximised, never a full screen (p3-6 review I2).</param>
/// <param name="IsPopup">Its style has <c>WS_POPUP</c> (for the log).</param>
/// <param name="HasThickFrame">Its style has <c>WS_THICKFRAME</c> (for the log).</param>
/// <param name="WorkBounds">The monitor's work area (<c>rcWork</c>, for the log); null when unknown.</param>
/// <param name="ExeName">Its process's executable file name, no path (for the log); null when unknown.</param>
public sealed record ForegroundWindowInfo(string ClassName, bool IsOwnProcess, bool IsVisible, bool IsMinimized,
    bool IsCloaked, bool HasCaption, PixelRect Bounds, PixelRect MonitorBounds, bool MonitorIsPrimary,
    long Handle = 0, bool IsZoomed = false, bool IsPopup = false, bool HasThickFrame = false,
    PixelRect? WorkBounds = null, string? ExeName = null);

/// <summary>What the full-screen decision reads; each part null when its query failed.</summary>
/// <param name="Foreground">The foreground window; null when there is none or a query about it failed.</param>
/// <param name="Notification">The shell's notification state; null when the query failed.</param>
public sealed record FullScreenSnapshot(ForegroundWindowInfo? Foreground, UserNotificationState? Notification);

/// <summary>The full-screen decision, pure, so it is tested off Windows; <c>Windows.WindowsFullScreenWatch</c> only
/// fills the snapshot.</summary>
public static class FullScreenRules
{
    /// <summary>Shell windows that fill the monitor without being a full-screen app: the desktop (<c>Progman</c>,
    /// <c>WorkerW</c>), the taskbars (<c>Shell_TrayWnd</c>, <c>Shell_SecondaryTrayWnd</c>), and the transient surfaces
    /// of p3-6 review I3: Alt-Tab and Task View (<c>MultitaskingViewFrame</c> on Windows 10,
    /// <c>XamlExplorerHostIslandWindow</c> on Windows 11, also Snap Assist), Start, Search, Action Center and the lock
    /// app (top-level <c>Windows.UI.Core.CoreWindow</c>; a Store app's own window is <c>ApplicationFrameWindow</c>),
    /// the Win+Shift+S overlay (<c>ScreenClippingHost</c>), <c>ForegroundStaging</c> and the tray overflow
    /// (<c>NotifyIconOverflowWindow</c>).</summary>
    public static IReadOnlySet<string> ShellClasses { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "MultitaskingViewFrame",
        "XamlExplorerHostIslandWindow", "Windows.UI.Core.CoreWindow", "ScreenClippingHost", "ForegroundStaging",
        "NotifyIconOverflowWindow",
    };

    /// <summary>Covered when the foreground window covers the primary monitor (first); else when the shell runs a
    /// Direct3D exclusive full screen or a presentation; else, as a fallback only, when the shell is busy and either
    /// the foreground window is unknown or it would cover the primary monitor but for its caption (a full screen that
    /// keeps <c>WS_CAPTION</c>). Busy is per session, not per monitor (p3-6 review I1): a full screen on another
    /// monitor makes it busy too. Quiet time and a Store app running are not full screen. A part whose query failed
    /// says nothing.</summary>
    public static FullScreenCover Cover(FullScreenSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Foreground is { } window && CoversPrimaryMonitor(window, captionCounts: true))
        {
            return FullScreenCover.ForegroundCoversMonitor;
        }
        if (snapshot.Notification is UserNotificationState.RunningD3DFullScreen or UserNotificationState.PresentationMode)
        {
            return FullScreenCover.NotificationState;
        }
        var busyCounts = snapshot.Foreground is not { } foreground || CoversPrimaryMonitor(foreground, captionCounts: false);
        return snapshot.Notification is UserNotificationState.Busy && busyCounts
            ? FullScreenCover.NotificationState
            : FullScreenCover.None;
    }

    /// <summary>The decision with the deciding window and the log detail.</summary>
    public static FullScreenReading Read(FullScreenSnapshot snapshot)
    {
        var cover = Cover(snapshot);
        return new FullScreenReading(cover,
            cover == FullScreenCover.ForegroundCoversMonitor ? snapshot.Foreground!.Handle : null,
            Describe(snapshot), snapshot.Foreground is null, snapshot.Notification);
    }

    /// <summary>The snapshot as the log writes it: class, exe name, style bits, window and monitor rectangles, primary
    /// flag, work area, cloaked and own-process when so, and the shell's state. No window title is ever read.</summary>
    public static string Describe(FullScreenSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var quns = $"quns={StateName(snapshot.Notification)}";
        if (snapshot.Foreground is not { } window)
        {
            return $"foreground=unknown {quns}";
        }
        var style = new List<string>();
        if (window.HasCaption) style.Add("caption");
        if (window.HasThickFrame) style.Add("thickframe");
        if (window.IsPopup) style.Add("popup");
        if (window.IsZoomed) style.Add("maximize");
        var parts = new List<string>
        {
            $"class={window.ClassName}",
            $"exe={window.ExeName ?? "?"}",
            $"style={(style.Count == 0 ? "none" : string.Join(',', style))}",
            $"rect={Rect(window.Bounds)}",
            $"monitor={Rect(window.MonitorBounds)}",
            window.MonitorIsPrimary ? "primary" : "secondary",
            $"work={(window.WorkBounds is { } work ? Rect(work) : "?")}",
        };
        if (window.IsCloaked) parts.Add("cloaked");
        if (window.IsOwnProcess) parts.Add("own");
        if (window.IsMinimized) parts.Add("minimized");
        if (!window.IsVisible) parts.Add("invisible");
        parts.Add(quns);
        return string.Join(' ', parts);
    }

    private static string Rect(PixelRect rect) =>
        FormattableString.Invariant($"{rect.X},{rect.Y} {rect.Width}x{rect.Height}");

    private static string StateName(UserNotificationState? state) => state switch
    {
        null => "unknown",
        UserNotificationState.NotPresent => "not-present",
        UserNotificationState.Busy => "busy",
        UserNotificationState.RunningD3DFullScreen => "d3d-full-screen",
        UserNotificationState.PresentationMode => "presentation",
        UserNotificationState.AcceptsNotifications => "accepts-notifications",
        UserNotificationState.QuietTime => "quiet-time",
        UserNotificationState.App => "app",
        _ => ((int)state).ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>Another process's visible, uncloaked, unminimised, unmaximised window (without a caption when
    /// <paramref name="captionCounts"/>) whose rectangle contains the whole primary monitor. A maximised window is not
    /// a full screen even when, with an auto-hidden taskbar, it is the monitor's size (p3-6 review I2).</summary>
    private static bool CoversPrimaryMonitor(ForegroundWindowInfo window, bool captionCounts) =>
        !ShellClasses.Contains(window.ClassName)
        && !window.IsOwnProcess
        && window.IsVisible
        && !window.IsMinimized
        && !window.IsCloaked
        && !window.IsZoomed
        && !(captionCounts && window.HasCaption)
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

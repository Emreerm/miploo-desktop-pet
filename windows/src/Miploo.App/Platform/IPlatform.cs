using Avalonia;
using Avalonia.Controls;

namespace Miploo.App.Platform;

/// <summary>Everything the app needs from the operating system beyond Avalonia. Windows has a real
/// implementation (<see cref="Windows.WindowsPlatform"/>); <see cref="FallbackPlatform"/> keeps the app running on
/// macOS for development.</summary>
public interface IPlatform
{
    IWindowStyler Windows { get; }
    IPointer Pointer { get; }
    IMonotonicClock Clock { get; }
    ISingleInstance SingleInstance { get; }

    /// <summary>The time since the user's last input; <see cref="NoIdleTime"/> (never away) unless the platform has
    /// a source (Windows: <c>GetLastInputInfo</c>).</summary>
    IIdleTime IdleTime => NoIdleTime.Instance;

    /// <summary>Another desktop than the user's has the input: the lock screen, a UAC prompt or the screen saver
    /// (Windows: <c>Windows.WindowsSessionLock</c>); false unless the platform has a source. May throw, which reads as
    /// not locked. A Windows addition with no Mac origin, see <see cref="Shell.PresenceMonitor.LockedAwayAfter"/>.
    /// </summary>
    bool SessionLocked => false;

    /// <summary>Whether a full-screen app covers the primary monitor; <see cref="NoFullScreenWatch"/> (never) unless
    /// the platform has a source (Windows: <c>Windows.WindowsFullScreenWatch</c>).</summary>
    IFullScreenWatch FullScreen => NoFullScreenWatch.Instance;

    /// <summary>Whether the app runs from its MSIX package; <see cref="NotPackaged"/> unless the platform can tell
    /// (Windows: <see cref="Windows.WindowsPackageInfo"/>).</summary>
    IPackageInfo Package => NotPackaged.Instance;

    /// <summary>The "Start with Windows" entry; <see cref="NoStartWithWindows"/> (unavailable) unless the platform has
    /// a Run key (Windows: <see cref="StartWithWindows"/> over the current user's registry).</summary>
    IStartWithWindows StartWithWindows => NoStartWithWindows.Instance;

    /// <summary>The clipboard the menu's Copy Prompt writes to; <see cref="NoClipboardText"/> unless the platform
    /// gives one.</summary>
    IClipboardText Clipboard => NoClipboardText.Instance;

    /// <summary>Where the tray icon is, for the tour card; <see cref="NoTrayIconBounds"/> (unknown) on every platform
    /// for now (see <see cref="ITrayIconBounds"/>).</summary>
    ITrayIconBounds TrayIcon => NoTrayIconBounds.Instance;

    /// <summary>Where a removed pet's folder goes: the Recycle Bin on Windows
    /// (<see cref="Windows.WindowsRecycleBin"/>), otherwise <c>&lt;data root&gt;/.trash/</c>
    /// (<see cref="TrashFolderRecycleBin"/>). Never a permanent delete.</summary>
    Miploo.Core.IRecycleBin RecycleBin(string dataRoot) => new TrashFolderRecycleBin(dataRoot);

    /// <summary>The user's preferred UI languages, most preferred first (BCP 47 names such as <c>tr-TR</c>).
    /// Called on every string lookup through <c>L10n.SetSystemLanguages</c>, so it must be cheap and
    /// thread-safe.</summary>
    IReadOnlyList<string> PreferredUiLanguages();

    /// <summary>One line about the rendering set-up for the diagnostic log (empty when there is nothing to say).</summary>
    string DescribeGraphics();
}

/// <summary>One process per library root. This is a storage safety rule: the core recovers interrupted writes
/// on reads that do not take the library lock, which is only safe when no other process writes the same root.</summary>
public interface ISingleInstance
{
    /// <summary>Claims <paramref name="dataRoot"/> for this process; <c>null</c> when another holder already
    /// has it. Dispose the result to release it. Spellings of one folder (trailing separator, <c>..</c>, and
    /// letter case on Windows) are the same root.</summary>
    IDisposable? TryAcquire(string dataRoot);

    /// <summary>Claims <paramref name="dataRoot"/> where a claim lives in the folder (the lock file), and
    /// <paramref name="sharedRoot"/> where it is a name (the mutex): the packaged and the unpackaged copy have
    /// different data roots but one shared root (<see cref="AppPaths.InstanceRoot"/>), so they never run together.
    /// A claim kind with no name uses the data root.</summary>
    IDisposable? TryAcquire(string dataRoot, string sharedRoot) => TryAcquire(dataRoot);
}

/// <summary>Window styles Avalonia does not expose. The contract for an overlay (pet or bubble) window:
/// <list type="number">
/// <item>The caller sets <c>ShowInTaskbar = false</c>, <c>ShowActivated = false</c> and <c>Topmost = true</c> (and
/// <c>SystemDecorations = None</c>, a transparent background and <c>TransparencyLevelHint = [Transparent]</c>) on
/// the Avalonia window before <c>Show</c>.</item>
/// <item>The caller calls <see cref="MakeOverlay"/> (with the window's <see cref="OverlayKind"/>, always the same one
/// for a window) before <c>Show</c> (Avalonia creates the native window in the
/// <c>Window</c> constructor, so the handle exists) and again from the window's <c>Opened</c> event.</item>
/// <item>Per tick, the caller of a pet window calls <see cref="SetClickThrough"/> and <see cref="SetHitArea"/>; each
/// mode uses one of them and ignores the other. A bubble window passes every click through in every mode by itself
/// (<see cref="OverlayStyles"/>); calls for it change nothing.</item>
/// </list>
/// Styles that decide the taskbar button are only changed on a hidden window; if they must change while it is
/// visible, the implementation hides it, changes them, and shows it again without activating it.</summary>
public interface IWindowStyler
{
    /// <summary>Tool window (not in the taskbar or Alt-Tab), never activated, topmost, square corners (Windows 11
    /// rounds some windows' corners, which would cut pet pixels), plus whatever the click-through mode needs.
    /// Idempotent; does nothing when there is no native window. A <see cref="OverlayKind.Bubble"/> never takes a
    /// click; the implementation may set the window's background and transparency for that (Windows does on
    /// redirection-surface windows, see <see cref="OverlayStyles"/>).</summary>
    void MakeOverlay(Window window, OverlayKind kind);

    /// <summary>When <paramref name="passThrough"/> is true, mouse input goes to whatever is below the window.</summary>
    void SetClickThrough(Window window, bool passThrough);

    /// <summary>Region mode only: cuts the window to <paramref name="area"/> (physical pixels relative to its
    /// top-left corner); <c>null</c> restores the whole window. A window region clips DRAWING as well as input, so the
    /// area must cover everything drawn in the window (every pixel with alpha &gt; 0, as
    /// <see cref="Shell.PetFrame.WindowRegion"/> gives it), never only the click-opaque part, and must be <c>null</c>
    /// while the pet is pressed or dragged. Called every tick: implementations skip the system call when the area did
    /// not change. Ignored by the other modes.</summary>
    void SetHitArea(Window window, PixelRect? area);

    /// <summary>Diagnostics for <c>miploo.log</c>: the native window's outer and client rectangles in physical pixels,
    /// as the system reports them (Windows: <c>GetWindowRect</c> and <c>GetClientRect</c>); null where there is no
    /// native window or no such call.</summary>
    string? DescribeNativeBounds(Window window) => null;
}

/// <summary>The global mouse state, read by polling (a mouse-up released over another window still ends a
/// press).</summary>
public interface IPointer
{
    /// <summary>The cursor in physical screen pixels; null when the platform cannot tell (Windows: <c>GetCursorPos</c>
    /// fails while the secure desktop, the lock screen or a UAC prompt, has the input). Never a made-up point.</summary>
    PixelPoint? Position { get; }

    /// <summary>The left, right or middle button is down. When the platform cannot tell it reads as up (Windows:
    /// <c>GetAsyncKeyState</c> answers 0 while another desktop has the input), which ends a press or drag as a lost
    /// release does.</summary>
    bool AnyButtonDown { get; }
}

/// <summary>Seconds since an arbitrary start, never going backwards (not wall-clock time).</summary>
public interface IMonotonicClock
{
    double Seconds { get; }
}

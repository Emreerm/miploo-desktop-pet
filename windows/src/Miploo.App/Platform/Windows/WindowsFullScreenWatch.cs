using System.Runtime.Versioning;
using Avalonia;

namespace Miploo.App.Platform.Windows;

/// <summary>Fills a <see cref="FullScreenSnapshot"/> from Win32 and leaves the decision to
/// <see cref="FullScreenRules.Cover"/>. Each part is read on its own: a failing call makes that part null ("says
/// nothing"), so an exclusive full-screen game whose window cannot be queried is still seen through
/// <c>SHQueryUserNotificationState</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class WindowsFullScreenWatch : IFullScreenWatch
{
    private const int ClassNameLength = 256;
    private readonly uint _process = (uint)Environment.ProcessId;

    private FullScreenSnapshot? _lastSnapshot;
    private uint _lastProcess;
    private FullScreenReading? _lastReading;

    public FullScreenCover Cover => Read().Cover;

    /// <summary>The snapshot decided by <see cref="FullScreenRules"/>, kept so that <see cref="Describe"/> can add the
    /// exe name to the one that hides the pets.</summary>
    public FullScreenReading Read()
    {
        var foreground = Foreground(out var process);
        var snapshot = new FullScreenSnapshot(foreground, Notification());
        var reading = FullScreenRules.Read(snapshot);
        _lastSnapshot = snapshot;
        _lastProcess = process;
        _lastReading = reading;
        return reading;
    }

    /// <summary>The detail with the foreground process's executable name, read only here, when the pets hide (p3-6
    /// re-review b). A reading that is not the last one this watch made (the demo's) keeps its own detail.</summary>
    public string? Describe(FullScreenReading reading)
    {
        if (_lastReading != reading || _lastSnapshot is not { Foreground: { } foreground } snapshot)
        {
            return reading.Detail;
        }
        return FullScreenRules.Describe(snapshot with { Foreground = foreground with { ExeName = ExeName(_lastProcess) } });
    }

    private ForegroundWindowInfo? Foreground(out uint process)
    {
        try
        {
            process = 0;
            var hwnd = NativeMethods.GetForegroundWindow();
            if (hwnd == 0)
            {
                return null;
            }
            var buffer = stackalloc char[ClassNameLength];
            var length = NativeMethods.GetClassName(hwnd, buffer, ClassNameLength);
            if (length <= 0 || NativeMethods.GetWindowThreadProcessId(hwnd, out process) == 0)
            {
                return null;
            }
            // p3-6 review M3: a failed cloak query reads as not cloaked, not as "nothing known".
            var cloaked = 0;
            if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, &cloaked, sizeof(int)) < 0)
            {
                cloaked = 0;
            }
            var style = NativeMethods.GetStyle(hwnd);
            NativeMethods.RECT bounds;
            if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, &bounds,
                    (uint)sizeof(NativeMethods.RECT)) < 0
                && !NativeMethods.GetWindowRect(hwnd, out bounds))
            {
                return null;
            }
            var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONULL);
            var info = new NativeMethods.MONITORINFO { cbSize = (uint)sizeof(NativeMethods.MONITORINFO) };
            if (monitor == 0 || !NativeMethods.GetMonitorInfo(monitor, ref info))
            {
                return null;
            }
            return new ForegroundWindowInfo(
                ClassName: new string(buffer, 0, length),
                IsOwnProcess: process == _process,
                IsVisible: NativeMethods.IsWindowVisible(hwnd),
                IsMinimized: NativeMethods.IsIconic(hwnd),
                IsCloaked: cloaked != 0,
                HasCaption: (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION,
                Bounds: ToRect(bounds),
                MonitorBounds: ToRect(info.rcMonitor),
                MonitorIsPrimary: (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0,
                Handle: hwnd,
                IsZoomed: (style & NativeMethods.WS_MAXIMIZE) != 0,
                IsPopup: (style & NativeMethods.WS_POPUP) != 0,
                HasThickFrame: (style & NativeMethods.WS_THICKFRAME) != 0,
                WorkBounds: ToRect(info.rcWork));
        }
        catch (Exception)
        {
            process = 0;
            // GetStyle threw (the window went away between the calls): this part says nothing.
            return null;
        }
    }

    /// <summary>The executable's file name only (never the path, never a window title); null when it cannot be read.
    /// </summary>
    private static string? ExeName(uint process)
    {
        if (process == 0)
        {
            return null;
        }
        var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, process);
        if (handle == 0)
        {
            return null;
        }
        try
        {
            const int Units = 1024;
            var buffer = stackalloc char[Units];
            var size = (uint)Units;
            return NativeMethods.QueryFullProcessImageNameW(handle, 0, buffer, ref size)
                ? Path.GetFileName(new string(buffer, 0, (int)size))
                : null;
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    private static UserNotificationState? Notification() =>
        NativeMethods.SHQueryUserNotificationState(out var state) >= 0 ? (UserNotificationState)state : null;

    private static PixelRect ToRect(NativeMethods.RECT rect) =>
        new(rect.Left, rect.Top, Math.Max(rect.Right - rect.Left, 0), Math.Max(rect.Bottom - rect.Top, 0));
}

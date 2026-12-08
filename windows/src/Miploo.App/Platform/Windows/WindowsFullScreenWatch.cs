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

    public FullScreenCover Cover => FullScreenRules.Cover(new FullScreenSnapshot(Foreground(), Notification()));

    private ForegroundWindowInfo? Foreground()
    {
        try
        {
            var hwnd = NativeMethods.GetForegroundWindow();
            if (hwnd == 0)
            {
                return null;
            }
            var buffer = stackalloc char[ClassNameLength];
            var length = NativeMethods.GetClassName(hwnd, buffer, ClassNameLength);
            if (length <= 0 || NativeMethods.GetWindowThreadProcessId(hwnd, out var process) == 0)
            {
                return null;
            }
            var cloaked = 0;
            if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, &cloaked, sizeof(int)) < 0)
            {
                return null;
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
                MonitorIsPrimary: (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0);
        }
        catch (Exception)
        {
            // GetStyle threw (the window went away between the calls): this part says nothing.
            return null;
        }
    }

    private static UserNotificationState? Notification() =>
        NativeMethods.SHQueryUserNotificationState(out var state) >= 0 ? (UserNotificationState)state : null;

    private static PixelRect ToRect(NativeMethods.RECT rect) =>
        new(rect.Left, rect.Top, Math.Max(rect.Right - rect.Left, 0), Math.Max(rect.Bottom - rect.Top, 0));
}

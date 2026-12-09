using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Miploo.App.Platform.Windows;

/// <summary>Every Win32 call of the app (source-generated marshalling). Nothing outside this folder calls
/// native code.</summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class NativeMethods
{
    private const string User32 = "user32.dll";
    private const string Kernel32 = "kernel32.dll";
    private const string Gdi32 = "gdi32.dll";
    private const string Shell32 = "shell32.dll";

    public const int GWL_EXSTYLE = -20;
    public const int GWL_STYLE = -16;

    /// <summary>WS_BORDER | WS_DLGFRAME: a title bar.</summary>
    public const long WS_CAPTION = 0x00C0_0000;
    public const long WS_POPUP = 0x8000_0000;
    public const long WS_MAXIMIZE = 0x0100_0000;
    public const long WS_THICKFRAME = 0x0004_0000;

    /// <summary>Enough to read another process's image name, even an elevated one's.</summary>
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    public const long WS_EX_TOPMOST = 0x0000_0008;
    public const long WS_EX_TRANSPARENT = 0x0000_0020;
    public const long WS_EX_TOOLWINDOW = 0x0000_0080;
    public const long WS_EX_APPWINDOW = 0x0004_0000;
    public const long WS_EX_LAYERED = 0x0008_0000;
    public const long WS_EX_NOACTIVATE = 0x0800_0000;
    public const long WS_EX_NOREDIRECTIONBITMAP = 0x0020_0000;

    public const int SW_HIDE = 0;
    public const int SW_SHOWNOACTIVATE = 4;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public static readonly nint HWND_TOPMOST = -1;

    public const uint LWA_ALPHA = 0x2;

    /// <summary>The least right that lets <see cref="GetUserObjectInformationW"/> read the input desktop's name.</summary>
    public const uint DESKTOP_READOBJECTS = 0x0001;
    public const int UOI_NAME = 2;
    public const int ERROR_ACCESS_DENIED = 5;

    public const int VK_LBUTTON = 0x01;
    public const int VK_RBUTTON = 0x02;
    public const int VK_MBUTTON = 0x04;

    public const uint MUI_LANGUAGE_NAME = 0x8;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(nint hwnd, out RECT rect);

    [LibraryImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetClientRect(nint hwnd, out RECT rect);

    // 64-bit processes (x64, arm64) have real *Ptr exports; on 32-bit they are macros for the plain calls.
    [LibraryImport(User32, EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static partial nint GetWindowLongPtr64(nint hwnd, int index);

    [LibraryImport(User32, EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static partial nint SetWindowLongPtr64(nint hwnd, int index, nint value);

    [LibraryImport(User32, EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static partial int GetWindowLong32(nint hwnd, int index);

    [LibraryImport(User32, EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static partial int SetWindowLong32(nint hwnd, int index, int value);

    [LibraryImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);

    [LibraryImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetLayeredWindowAttributes(nint hwnd, uint colorKey, byte alpha, uint flags);

    [LibraryImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetCursorPos(out POINT point);

    [LibraryImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShowWindow(nint hwnd, int command);

    [LibraryImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(nint hwnd);

    /// <summary>On success the system owns <paramref name="region"/>; on failure the caller must delete it.</summary>
    [LibraryImport(User32, SetLastError = true)]
    public static partial int SetWindowRgn(nint hwnd, nint region, [MarshalAs(UnmanagedType.Bool)] bool redraw);

    [LibraryImport(Gdi32)]
    public static partial nint CreateRectRgn(int left, int top, int right, int bottom);

    [LibraryImport(Gdi32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteObject(nint handle);

    [LibraryImport(User32)]
    public static partial short GetAsyncKeyState(int virtualKey);

    [StructLayout(LayoutKind.Sequential)]
    public struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    /// <summary>The tick count (<see cref="GetTickCount"/> scale) of the last input in this session.</summary>
    [LibraryImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetLastInputInfo(ref LASTINPUTINFO info);

    /// <summary>Milliseconds since boot, 32 bits (wraps after 49.7 days).</summary>
    [LibraryImport(Kernel32)]
    public static partial uint GetTickCount();

    [LibraryImport(User32)]
    public static partial nint GetForegroundWindow();

    /// <summary>Characters copied, without the terminating null; 0 on failure.</summary>
    [LibraryImport(User32, EntryPoint = "GetClassNameW", SetLastError = true)]
    public static partial int GetClassName(nint hwnd, char* buffer, int maxCount);

    /// <summary>The creating thread's id, 0 on failure; the process id goes to <paramref name="processId"/>.</summary>
    [LibraryImport(User32, SetLastError = true)]
    public static partial uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [LibraryImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsIconic(nint hwnd);

    public const uint MONITOR_DEFAULTTONULL = 0;
    public const uint MONITORINFOF_PRIMARY = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [LibraryImport(User32)]
    public static partial nint MonitorFromWindow(nint hwnd, uint flags);

    [LibraryImport(User32, EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfo(nint monitor, ref MONITORINFO info);

    /// <summary>Returns an HRESULT; the state is a QUERY_USER_NOTIFICATION_STATE value (1-7).</summary>
    [LibraryImport(Shell32)]
    public static partial int SHQueryUserNotificationState(out int state);

    private const string Dwmapi = "dwmapi.dll";

    /// <summary>DWMWA_EXTENDED_FRAME_BOUNDS: the window's visible rectangle, without the invisible resize borders.</summary>
    public const uint DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    /// <summary>DWMWA_CLOAKED: non-zero when DWM keeps the window off screen (another virtual desktop, a suspended
    /// app).</summary>
    public const uint DWMWA_CLOAKED = 14;

    /// <summary>Returns an HRESULT.</summary>
    [LibraryImport(Dwmapi)]
    public static partial int DwmGetWindowAttribute(nint hwnd, uint attribute, void* value, uint size);

    /// <summary>DWMWA_WINDOW_CORNER_PREFERENCE (Windows 11 build 22000 and later).</summary>
    public const uint DWMWA_WINDOW_CORNER_PREFERENCE = 33;

    /// <summary>DWMWCP_DONOTROUND: never round the window's corners.</summary>
    public const int DWMWCP_DONOTROUND = 1;

    /// <summary>Returns an HRESULT; Windows 10 answers E_INVALIDARG for attributes it does not know.</summary>
    [LibraryImport(Dwmapi)]
    public static partial int DwmSetWindowAttribute(nint hwnd, uint attribute, void* value, uint size);

    /// <summary>Asks DWM not to round the window's corners; false when the system refused (Windows 10, DWM off).</summary>
    public static bool SetSquareCorners(nint hwnd)
    {
        var preference = DWMWCP_DONOTROUND;
        return DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, &preference, sizeof(int)) >= 0;
    }

    [LibraryImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetUserPreferredUILanguages(uint flags, out uint languageCount, char* buffer, ref uint bufferLength);

    /// <summary>Reads an extended style; throws when the call fails (a value of 0 alone is not a failure).</summary>
    public static long GetExStyle(nint hwnd) => GetLong(hwnd, GWL_EXSTYLE);

    /// <summary>Reads the window style; throws when the call fails.</summary>
    public static long GetStyle(nint hwnd) => GetLong(hwnd, GWL_STYLE);

    private static long GetLong(nint hwnd, int index)
    {
        var value = IntPtr.Size == 8 ? (long)GetWindowLongPtr64(hwnd, index) : GetWindowLong32(hwnd, index);
        if (value == 0 && Marshal.GetLastPInvokeError() != 0)
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        }
        return value;
    }

    /// <summary>Writes an extended style; throws when the call fails. The generated stub clears the last error
    /// before the call, so a previous value of 0 is told apart from a failure.</summary>
    public static void SetExStyle(nint hwnd, long style)
    {
        var previous = IntPtr.Size == 8
            ? (long)SetWindowLongPtr64(hwnd, GWL_EXSTYLE, (nint)style)
            : SetWindowLong32(hwnd, GWL_EXSTYLE, unchecked((int)style));
        if (previous == 0 && Marshal.GetLastPInvokeError() != 0)
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    [LibraryImport(User32, SetLastError = true)]
    public static partial nint OpenInputDesktop(uint dwFlags, [MarshalAs(UnmanagedType.Bool)] bool fInherit, uint dwDesiredAccess);

    [LibraryImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetUserObjectInformationW(nint hObj, int nIndex, void* pvInfo, uint nLength, out uint lpnLengthNeeded);

    [LibraryImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseDesktop(nint hDesktop);

    [LibraryImport(Kernel32, SetLastError = true)]
    public static partial nint OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [LibraryImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint hObject);

    [LibraryImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool QueryFullProcessImageNameW(nint hProcess, uint dwFlags, char* lpExeName, ref uint lpdwSize);

    /// <summary>The running process's package family name; <c>APPMODEL_ERROR_NO_PACKAGE</c> (15700) when it has none.
    /// Returns a Win32 error code, not BOOL.</summary>
    [LibraryImport(Kernel32)]
    public static partial int GetCurrentPackageFamilyName(ref uint packageFamilyNameLength, char* packageFamilyName);

    // ---- WinRT activation (combase), for the package's startup task (WindowsStartupTask) ----

    private const string Combase = "combase.dll";

    /// <summary><c>RO_INIT_MULTITHREADED</c>.</summary>
    public const int RO_INIT_MULTITHREADED = 1;

    [LibraryImport(Combase)]
    public static partial int RoInitialize(int initType);

    [LibraryImport(Combase)]
    public static partial int RoGetActivationFactory(nint activatableClassId, Guid* iid, nint* factory);

    [LibraryImport(Combase)]
    public static partial int WindowsCreateString(char* sourceString, uint length, nint* hstring);

    [LibraryImport(Combase)]
    public static partial int WindowsDeleteString(nint hstring);
}

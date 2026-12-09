using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Miploo.App.Platform.Windows;

/// <summary>Whether another desktop than the user's has the input: the lock screen, a UAC prompt (the secure desktop)
/// or the screen saver desktop. A Windows addition with no Mac origin (p3-5 review I3(b)), see
/// <see cref="Shell.PresenceMonitor.LockedAwayAfter"/>. <c>OpenInputDesktop</c> with the least right, then the
/// desktop's name (<c>UOI_NAME</c>); the rule is <see cref="InputDesktop.IsLocked"/>. Read at most once a second, on
/// the UI thread.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsSessionLock
{
    private static readonly InputDesktop.UnexpectedErrors Unexpected = new();

    public static unsafe bool IsLocked
    {
        get
        {
            var desktop = NativeMethods.OpenInputDesktop(0, false, NativeMethods.DESKTOP_READOBJECTS);
            if (desktop == 0)
            {
                var code = Marshal.GetLastPInvokeError();
                // p3-6 re-review c: an unexpected error reads as not locked; the first of each code goes to the log
                // (the presence monitor reports a throwing lock source, and reads it as not locked; the log line
                // names the code through LogText, not this message).
                if (Unexpected.FirstSighting(false, code))
                {
                    throw new Win32Exception(code, FormattableString.Invariant(
                        $"OpenInputDesktop failed with error {code}; the session reads as not locked"));
                }
                return InputDesktop.IsLocked(false, code, null);
            }
            try
            {
                // Desktop names are short; 256 UTF-16 units is far more than any.
                const int Units = 256;
                var buffer = stackalloc char[Units];
                var read = NativeMethods.GetUserObjectInformationW(desktop, NativeMethods.UOI_NAME, buffer,
                    Units * sizeof(char), out _);
                return InputDesktop.IsLocked(true, 0, read ? new string(buffer) : null);
            }
            finally
            {
                NativeMethods.CloseDesktop(desktop);
            }
        }
    }
}

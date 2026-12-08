using System.ComponentModel;
using System.Runtime.Versioning;

namespace Miploo.App.Platform.Windows;

/// <summary><c>GetLastInputInfo</c> against <c>GetTickCount</c>, both 32-bit, the wrap handled by
/// <see cref="IdleTicks.Seconds"/>. Session-wide input (keyboard, mouse, touch, pen); no permission, no hook.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsIdleTime : IIdleTime
{
    public double SecondsSinceLastInput
    {
        get
        {
            var info = new NativeMethods.LASTINPUTINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.LASTINPUTINFO>() };
            if (!NativeMethods.GetLastInputInfo(ref info))
            {
                throw new Win32Exception();
            }
            // The current tick is read after the last input's, so a newer input cannot be "in the future".
            return IdleTicks.Seconds(NativeMethods.GetTickCount(), info.dwTime);
        }
    }
}

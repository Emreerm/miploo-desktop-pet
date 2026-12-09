using System.Runtime.Versioning;

namespace Miploo.App.Platform.Windows;

/// <summary>The process's package through <c>GetCurrentPackageFamilyName</c>; the rule (15700 or any failure is
/// not packaged) is <see cref="PackageInfo.Read"/>.</summary>
[SupportedOSPlatform("windows")]
public static class WindowsPackageInfo
{
    public static IPackageInfo Read() => PackageInfo.Read(Call);

    private static unsafe int Call(ref uint length, char[]? buffer)
    {
        if (buffer is null)
        {
            return NativeMethods.GetCurrentPackageFamilyName(ref length, null);
        }
        // Never more than the buffer holds, whatever the length says.
        length = Math.Min(length, (uint)buffer.Length);
        fixed (char* start = buffer)
        {
            return NativeMethods.GetCurrentPackageFamilyName(ref length, start);
        }
    }
}

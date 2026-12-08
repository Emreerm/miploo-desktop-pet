namespace Miploo.App.Platform;

/// <summary>The Win32 input-desktop rule, pure so it is tested off Windows (p3-5 review I3(b); a Windows addition
/// with no Mac origin). The user's desktop is named "Default"; while the lock screen, a UAC prompt or the screen saver
/// has the input, another desktop does ("Winlogon", "Screen-saver"), or opening it is refused.</summary>
public static class InputDesktop
{
    /// <summary>The user's own desktop.</summary>
    public const string UserDesktop = "Default";

    /// <summary>Win32 <c>ERROR_ACCESS_DENIED</c>.</summary>
    public const int AccessDenied = 5;

    /// <param name="opened"><c>OpenInputDesktop</c> gave a handle.</param>
    /// <param name="openError">The last error when it did not.</param>
    /// <param name="name">The desktop's name; null when it could not be read.</param>
    /// <returns>Locked (or the secure desktop): another name, or the open refused. Any other failure reads as not
    /// locked, so a broken source never makes the user away.</returns>
    public static bool IsLocked(bool opened, int openError, string? name) =>
        opened
            ? name is not null && !string.Equals(name, UserDesktop, StringComparison.OrdinalIgnoreCase)
            : openError == AccessDenied;
}

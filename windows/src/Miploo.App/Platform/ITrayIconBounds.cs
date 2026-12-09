using Avalonia;

namespace Miploo.App.Platform;

/// <summary>Where the app's tray icon is on screen (the Mac's <c>statusItem.button</c> frame; Windows
/// <c>Shell_NotifyIconGetRect</c>), for the tour card's tail.</summary>
/// <remarks>Unknown (null) is a normal answer: the card then opens at the tray corner. On Windows it is always unknown
/// for now: <c>Shell_NotifyIconGetRect</c> needs the icon's owner window and id, and Avalonia 12.2.1 keeps both
/// private (<c>TrayIcon.Impl</c> is internal; <c>Avalonia.Win32.TrayIconImpl</c> is an internal class whose id is the
/// private field <c>_uniqueId</c>, registered on Avalonia's internal message window, with no GUID). Reaching them
/// would take reflection into Avalonia's private state, which this app does not do. Windows 11 may also keep the icon
/// in the overflow flyout, where it has no place on the taskbar at all.</remarks>
public interface ITrayIconBounds
{
    /// <summary>The icon's rectangle in physical screen pixels; null when unknown.</summary>
    PixelRect? Bounds { get; }
}

/// <summary>Always unknown.</summary>
public sealed class NoTrayIconBounds : ITrayIconBounds
{
    public static NoTrayIconBounds Instance { get; } = new();

    public PixelRect? Bounds => null;
}

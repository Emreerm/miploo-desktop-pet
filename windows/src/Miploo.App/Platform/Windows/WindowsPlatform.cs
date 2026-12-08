using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;

namespace Miploo.App.Platform.Windows;

[SupportedOSPlatform("windows")]
public sealed class WindowsPlatform : IPlatform
{
    public IWindowStyler Windows { get; } = new WindowsWindowStyler();
    public IPointer Pointer { get; } = new WindowsPointer();
    public IMonotonicClock Clock { get; } = new StopwatchClock();
    public ISingleInstance SingleInstance { get; } = new MutexSingleInstance();

    /// <summary>The Windows display languages in the user's order (<c>GetUserPreferredUILanguages</c>); the
    /// process UI culture when the call fails.</summary>
    public IReadOnlyList<string> PreferredUiLanguages()
    {
        var languages = UiLanguages.Read();
        if (languages.Count > 0)
        {
            return languages;
        }
        var name = System.Globalization.CultureInfo.CurrentUICulture.Name;
        return name.Length == 0 ? [] : [name];
    }
}

[SupportedOSPlatform("windows")]
internal sealed class WindowsWindowStyler : IWindowStyler
{
    public void MakeOverlay(Window window)
    {
        if (Handle(window) is not { } hwnd)
        {
            return;
        }
        var style = NativeMethods.GetExStyle(hwnd);
        var wasLayered = (style & NativeMethods.WS_EX_LAYERED) != 0;
        var overlay = (style & ~NativeMethods.WS_EX_APPWINDOW)
            | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_LAYERED;
        if (overlay != style)
        {
            NativeMethods.SetExStyle(hwnd, overlay);
        }
        if (!wasLayered)
        {
            // A window that has just become layered is not drawn until its layer attributes are set; fully
            // opaque here, per-pixel transparency still comes from Avalonia's renderer.
            NativeMethods.SetLayeredWindowAttributes(hwnd, 0, 255, NativeMethods.LWA_ALPHA);
        }
        // Topmost, and make Windows apply the changed extended styles, without moving or activating.
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);
    }

    public void SetClickThrough(Window window, bool passThrough)
    {
        if (Handle(window) is not { } hwnd)
        {
            return;
        }
        var style = NativeMethods.GetExStyle(hwnd);
        var wanted = passThrough
            ? style | NativeMethods.WS_EX_TRANSPARENT
            : style & ~NativeMethods.WS_EX_TRANSPARENT;
        if (wanted != style)
        {
            // Called every tick: only write when the state changes.
            NativeMethods.SetExStyle(hwnd, wanted);
        }
    }

    /// <summary>The HWND once the window is open; <c>null</c> before that.</summary>
    private static nint? Handle(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var handle = window.TryGetPlatformHandle();
        return handle is { Handle: not 0, HandleDescriptor: "HWND" } ? handle.Handle : null;
    }
}

[SupportedOSPlatform("windows")]
internal sealed class WindowsPointer : IPointer
{
    /// <summary>Physical pixels: the app is per-monitor-v2 DPI aware (app.manifest).</summary>
    public PixelPoint Position =>
        NativeMethods.GetCursorPos(out var point) ? new PixelPoint(point.X, point.Y) : default;

    /// <summary>The high bit of <c>GetAsyncKeyState</c> is the button's current state. Physical buttons, so a
    /// swapped-button setting does not matter for "any".</summary>
    public bool AnyButtonDown =>
        IsDown(NativeMethods.VK_LBUTTON) || IsDown(NativeMethods.VK_RBUTTON) || IsDown(NativeMethods.VK_MBUTTON);

    private static bool IsDown(int virtualKey) => NativeMethods.GetAsyncKeyState(virtualKey) < 0;
}

[SupportedOSPlatform("windows")]
internal static class UiLanguages
{
    public static unsafe IReadOnlyList<string> Read()
    {
        uint length = 0;
        if (!NativeMethods.GetUserPreferredUILanguages(NativeMethods.MUI_LANGUAGE_NAME, out _, null, ref length) || length == 0)
        {
            return [];
        }
        var buffer = new char[length];
        fixed (char* start = buffer)
        {
            if (!NativeMethods.GetUserPreferredUILanguages(NativeMethods.MUI_LANGUAGE_NAME, out _, start, ref length))
            {
                return [];
            }
        }
        // A double-null-terminated list of names.
        return new string(buffer, 0, (int)Math.Min(length, (uint)buffer.Length))
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }
}

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;

namespace Miploo.App.Platform.Windows;

/// <summary>The overlay styles and click-through for pet windows.
///
/// What Avalonia 12.2.1 does (read in its source at tag 12.2.1, <c>src/Windows/Avalonia.Win32/WindowImpl.cs</c>):
/// the native window is created in the <c>WindowImpl</c> constructor with <c>WS_EX_NOREDIRECTIONBITMAP</c> when a
/// WinUI or DirectComposition connection is active, and with no extended style otherwise; transparency then comes
/// from composition, or from <c>DwmEnableBlurBehindWindow</c> on the redirection surface. Avalonia never makes a
/// top-level window layered. Every window property change (<c>ShowInTaskbar</c>, decorations, resizing, state)
/// rebuilds the extended style from scratch, but passes it through the public
/// <see cref="Win32Properties.AddWindowStylesCallback"/> hook first; this class registers that hook so its bits
/// survive. <c>ShowInTaskbar = false</c> makes Avalonia own the window by a hidden window, which already keeps it
/// out of the taskbar; <c>WS_EX_TOOLWINDOW</c> also keeps it out of Alt-Tab.
///
/// Click-through: per the Win32 documentation on layered windows, a layered window with <c>WS_EX_TRANSPARENT</c>
/// passes mouse input to the windows below; <c>WS_EX_TRANSPARENT</c> alone on a top-level window does not. So
/// <see cref="WindowMode.Layered"/> needs the layered style; whether layered (alpha 255) keeps Avalonia's
/// composition alpha is not verified. <see cref="WindowMode.Region"/> avoids the layered style and cuts the window
/// to the hit rectangle instead. <see cref="WindowMode.Auto"/> picks layered on composition windows and region on
/// redirection-surface windows, where a layered window with a constant alpha is expected to lose the per-pixel
/// alpha that blur-behind gives.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsWindowStyler : IWindowStyler
{
    private const long TaskbarBits = NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_APPWINDOW;

    private readonly WindowMode _requestedMode;
    private readonly AppLog _log;
    private readonly ConditionalWeakTable<Window, State> _states = new();
    private int _loggedStyles;

    public WindowsWindowStyler(WindowMode requestedMode, AppLog log)
    {
        _requestedMode = requestedMode;
        _log = log;
    }

    private sealed class State
    {
        public WindowMode Mode;
        public bool PassThrough;
        public bool HitAreaApplied;
        public PixelRect? HitArea;
        public Win32Properties.CustomWindowStylesCallback? Callback;
    }

    public void MakeOverlay(Window window)
    {
        if (Handle(window) is not { } hwnd)
        {
            return;
        }
        var state = StateFor(window, hwnd);
        var style = NativeMethods.GetExStyle(hwnd);
        var wanted = Overlay(state, style);
        if (wanted != style)
        {
            // Windows only re-evaluates the taskbar button of a hidden window.
            var hideFirst = ((style ^ wanted) & TaskbarBits) != 0 && NativeMethods.IsWindowVisible(hwnd);
            if (hideFirst)
            {
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_HIDE);
            }
            NativeMethods.SetExStyle(hwnd, wanted);
            if ((style & NativeMethods.WS_EX_LAYERED) == 0 && (wanted & NativeMethods.WS_EX_LAYERED) != 0)
            {
                // A window that has just become layered is not drawn until its attributes are set.
                NativeMethods.SetLayeredWindowAttributes(hwnd, 0, 255, NativeMethods.LWA_ALPHA);
            }
            if (hideFirst)
            {
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOWNOACTIVATE);
            }
        }
        // Windows 11 rounds the corners of some top-level windows; a pet's pixels can reach its window's corners.
        // Set on every call (before Show and again once open), in case the first one came too early. Refused on
        // Windows 10, which never rounds them: the result is not needed.
        _ = NativeMethods.SetSquareCorners(hwnd);
        // Topmost, and make Windows apply the changed extended styles, without moving or activating.
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);

        if (NativeMethods.IsWindowVisible(hwnd) && Interlocked.Exchange(ref _loggedStyles, 1) == 0)
        {
            var final = NativeMethods.GetExStyle(hwnd);
            _log.Write(string.Create(CultureInfo.InvariantCulture,
                $"overlay window: mode={state.Mode} (requested {_requestedMode}); ex-style=0x{final:X8}; " +
                $"composition={((final & NativeMethods.WS_EX_NOREDIRECTIONBITMAP) != 0 ? "WinUI or DirectComposition" : "redirection surface")}"));
        }
    }

    public void SetClickThrough(Window window, bool passThrough)
    {
        if (Handle(window) is not { } hwnd || !_states.TryGetValue(window, out var state) || state.Mode == WindowMode.Region)
        {
            return;
        }
        state.PassThrough = passThrough;
        var style = NativeMethods.GetExStyle(hwnd);
        var wanted = Overlay(state, style);
        if (wanted != style)
        {
            // Called every tick: only write when the state changes.
            NativeMethods.SetExStyle(hwnd, wanted);
        }
    }

    public void SetHitArea(Window window, PixelRect? area)
    {
        if (Handle(window) is not { } hwnd || !_states.TryGetValue(window, out var state) || state.Mode != WindowMode.Region)
        {
            return;
        }
        if (state.HitAreaApplied && state.HitArea == area)
        {
            return;
        }
        if (area is not { } rect)
        {
            NativeMethods.SetWindowRgn(hwnd, 0, true);
        }
        else
        {
            var region = NativeMethods.CreateRectRgn(rect.X, rect.Y, rect.X + Math.Max(0, rect.Width), rect.Y + Math.Max(0, rect.Height));
            if (region == 0)
            {
                return;
            }
            if (NativeMethods.SetWindowRgn(hwnd, region, true) == 0)
            {
                NativeMethods.DeleteObject(region);
                return;
            }
        }
        state.HitArea = area;
        state.HitAreaApplied = true;
    }

    /// <summary>The window's state, created on first use: the mode is fixed then (auto looks at the style Avalonia
    /// created the window with), and the styles hook is registered so Avalonia's own style rewrites keep it.</summary>
    private State StateFor(Window window, nint hwnd)
    {
        if (_states.TryGetValue(window, out var existing))
        {
            return existing;
        }
        var composed = (NativeMethods.GetExStyle(hwnd) & NativeMethods.WS_EX_NOREDIRECTIONBITMAP) != 0;
        var state = new State { Mode = WindowModes.Resolve(_requestedMode, composed) };
        state.Callback = (style, exStyle) => (style, unchecked((uint)Overlay(state, exStyle)));
        Win32Properties.AddWindowStylesCallback(window, state.Callback);
        _states.AddOrUpdate(window, state);
        return state;
    }

    /// <summary>The extended style for <paramref name="state"/> on top of <paramref name="exStyle"/>.</summary>
    private static long Overlay(State state, long exStyle)
    {
        var style = (exStyle & ~NativeMethods.WS_EX_APPWINDOW) | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
        if (state.Mode == WindowMode.Layered)
        {
            style |= NativeMethods.WS_EX_LAYERED;
        }
        return state.PassThrough && state.Mode is WindowMode.Layered or WindowMode.Plain
            ? style | NativeMethods.WS_EX_TRANSPARENT
            : style & ~NativeMethods.WS_EX_TRANSPARENT;
    }

    /// <summary>The HWND; <c>null</c> when the window has no native window (closed).</summary>
    public string? DescribeNativeBounds(Window window)
    {
        if (Handle(window) is not { } hwnd)
        {
            return null;
        }
        if (!NativeMethods.GetWindowRect(hwnd, out var outer) || !NativeMethods.GetClientRect(hwnd, out var client))
        {
            return string.Create(CultureInfo.InvariantCulture, $"GetWindowRect/GetClientRect failed ({Marshal.GetLastPInvokeError()})");
        }
        return string.Create(CultureInfo.InvariantCulture,
            $"GetWindowRect {outer.Left},{outer.Top} {outer.Right - outer.Left}x{outer.Bottom - outer.Top}; GetClientRect {client.Right - client.Left}x{client.Bottom - client.Top}");
    }

    private static nint? Handle(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var handle = window.TryGetPlatformHandle();
        return handle is { Handle: not 0, HandleDescriptor: "HWND" } ? handle.Handle : null;
    }
}

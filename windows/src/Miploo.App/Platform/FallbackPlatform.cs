using System.Globalization;
using Avalonia;
using Avalonia.Controls;

namespace Miploo.App.Platform;

/// <summary>Used where there is no Windows: enough to start, show the tray item and quit. Window styles are limited
/// to Avalonia's own properties; the pointer is whatever the app's own windows last reported through
/// <see cref="FallbackPointer.Observe"/>.</summary>
public sealed class FallbackPlatform : IPlatform
{
    /// <param name="log">Gets clipboard failures; null for none.</param>
    public FallbackPlatform(AppLog? log = null)
    {
        Clipboard = new AvaloniaClipboardText(log is null ? null : log.Write);
    }

    public IWindowStyler Windows { get; } = new AvaloniaOnlyWindowStyler();

    /// <summary>Avalonia's clipboard; there is no Run key, so start with Windows stays unavailable.</summary>
    public IClipboardText Clipboard { get; }
    public FallbackPointer FallbackPointer { get; } = new();
    public IPointer Pointer => FallbackPointer;
    public IMonotonicClock Clock { get; } = new StopwatchClock();
    public ISingleInstance SingleInstance { get; } = new LockFileSingleInstance();

    public IReadOnlyList<string> PreferredUiLanguages()
    {
        var name = CultureInfo.CurrentUICulture.Name;
        return name.Length == 0 ? [] : [name];
    }

    public string DescribeGraphics() => "platform=fallback (no window styles, no click-through)";

    /// <summary>Applies the overlay contract's Avalonia properties (in case a caller forgot them) and nothing
    /// else: there is no portable click-through.</summary>
    private sealed class AvaloniaOnlyWindowStyler : IWindowStyler
    {
        public void MakeOverlay(Window window, OverlayKind kind)
        {
            ArgumentNullException.ThrowIfNull(window);
            if (window.IsVisible)
            {
                // Taskbar and activation settings are only changed before the window shows.
                window.Topmost = true;
                return;
            }
            window.ShowInTaskbar = false;
            window.ShowActivated = false;
            window.Topmost = true;
        }

        public void SetClickThrough(Window window, bool passThrough) => ArgumentNullException.ThrowIfNull(window);

        public void SetHitArea(Window window, PixelRect? area) => ArgumentNullException.ThrowIfNull(window);
    }
}

/// <summary>Avalonia has no global cursor query, so the fallback remembers the last position and button state
/// the app's windows saw. Thread-safe.</summary>
public sealed class FallbackPointer : IPointer
{
    private readonly Lock _lock = new();
    /// <summary>Null until a window saw the pointer.</summary>
    private PixelPoint? _position;
    private bool _anyButtonDown;

    public PixelPoint? Position
    {
        get { lock (_lock) { return _position; } }
    }

    public bool AnyButtonDown
    {
        get { lock (_lock) { return _anyButtonDown; } }
    }

    public void Observe(PixelPoint position, bool anyButtonDown)
    {
        lock (_lock)
        {
            _position = position;
            _anyButtonDown = anyButtonDown;
        }
    }
}

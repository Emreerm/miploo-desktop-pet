using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Miploo.App.Shell;

namespace Miploo.App.Views;

/// <summary>The shared ticker's timer: an Avalonia <see cref="DispatcherTimer"/> on the UI thread (Windows timers tick
/// at about 15.6 ms granularity, so ticks jitter; the ticker takes its time from the monotonic clock, not from
/// here).</summary>
public sealed class DispatcherTickSource : ITickSource
{
    private DispatcherTimer? _timer;

    public void Start(TimeSpan interval, Action fire)
    {
        ArgumentNullException.ThrowIfNull(fire);
        Stop();
        _timer = new DispatcherTimer(interval, DispatcherPriority.Normal, (_, _) => fire());
        _timer.Start();
    }

    public void Stop()
    {
        _timer?.Stop();
        _timer = null;
    }
}

/// <summary>The primary screen through Avalonia's <see cref="Screens"/>, which needs a top level: a window that is
/// created for this and never shown. Avalonia's Win32 screens are shared by all windows and refreshed on
/// <c>WM_DISPLAYCHANGE</c> and work-area changes (<c>WM_SETTINGCHANGE</c>), which raise
/// <see cref="Changed"/>.</summary>
public sealed class AvaloniaScreens : IScreenSource, IDisposable
{
    private readonly Window _probe;
    private readonly Screens? _screens;

    public AvaloniaScreens()
    {
        _probe = new Window
        {
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowDecorations = WindowDecorations.None,
            Title = "Miploo screens",
        };
        _screens = _probe.Screens;
        if (_screens is not null)
        {
            _screens.Changed += OnChanged;
        }
    }

    public event EventHandler? Changed;

    public ScreenSpace? Primary => Space(_screens?.Primary);

    /// <summary>The space for <paramref name="screen"/>: its work area (physical pixels) and its scale; null for no
    /// screen or an unusable one (empty work area, bad scale).</summary>
    public static ScreenSpace? Space(Screen? screen)
    {
        if (screen is null || screen.WorkingArea.Width <= 0 || screen.WorkingArea.Height <= 0
            || !double.IsFinite(screen.Scaling) || screen.Scaling <= 0)
        {
            return null;
        }
        return new ScreenSpace(screen.WorkingArea, screen.Scaling);
    }

    public void Dispose()
    {
        if (_screens is not null)
        {
            _screens.Changed -= OnChanged;
        }
        _probe.Close();
    }

    private void OnChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}

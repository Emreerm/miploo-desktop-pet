using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Miploo.App.Platform;
using Miploo.App.Shell;

namespace Miploo.App.Views;

/// <summary>One pet's window (Swift <c>PetWindow</c>, an <c>NSPanel</c> that is borderless, transparent, shadowless,
/// floating and never key): no decorations, a transparent background, topmost, not in the taskbar, never activated,
/// fixed size. It shows the frames its <see cref="PetController"/> decides, and forwards left-button presses on the
/// pet to it.</summary>
/// <remarks>Follows the <see cref="IWindowStyler"/> contract: every Avalonia property is set in the constructor (before
/// <c>Show</c>), <see cref="IWindowStyler.MakeOverlay"/> runs before <c>Show</c> and again on <c>Opened</c>.</remarks>
public sealed class PetWindow : Window, IPetWindow
{
    private readonly PetController _controller;
    private readonly IPlatform _platform;
    private readonly Action<Exception> _onFailure;
    private readonly PetBitmaps _bitmaps;
    private readonly PetView _view = new();
    /// <summary>The last frame applied in full; null forces the next <see cref="Apply"/> to apply everything.</summary>
    private PetFrame? _applied;
    /// <summary>Set by a press this window accepted, until its release or the capture is lost.</summary>
    private bool _pressing;
    private bool _closed;

    public PetWindow(PetController controller, IPlatform platform, Action<Exception> onFailure)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(onFailure);
        _controller = controller;
        _platform = platform;
        _onFailure = onFailure;

        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyBackgroundFallback = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        SizeToContent = SizeToContent.Manual;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = false;
        Title = "Miploo";
        // No shadow or border: none come with WindowDecorations.None on Win32. Windows 11 rounds the corners of some
        // windows; the platform's MakeOverlay turns that off for pet windows.
        Content = _view;

        try
        {
            _bitmaps = new PetBitmaps(controller.Pet);
        }
        catch
        {
            // The native window already exists (Avalonia creates it in the constructor); do not leave it behind.
            Close();
            throw;
        }
        Opened += (_, _) => Guard(() =>
        {
            _platform.Windows.MakeOverlay(this);
            // The native window may have been rebuilt or restyled while opening: apply everything again.
            _applied = null;
            Apply(_controller.Frame);
        });
        // A new monitor scale changes the DIPs a pixel size needs; apply the size again on the next frame.
        ScalingChanged += (_, _) => _applied = null;
        Closed += (_, _) => ReleaseBitmaps();
    }

    /// <summary>The frame's window size in physical pixels (it is a whole number of pixels divided by the scale).</summary>
    private PixelSize PixelSizeOf(PetFrame frame)
    {
        var scale = _controller.Space.Scale;
        return new PixelSize(Math.Max((int)Math.Round(frame.WindowSize.Width * scale), 1),
            Math.Max((int)Math.Round(frame.WindowSize.Height * scale), 1));
    }

    public void ShowPet()
    {
        // The overlay styles go on before the window shows (no taskbar flash, no activation), then the first frame
        // places and sizes it, so it appears where the pet stands.
        _platform.Windows.MakeOverlay(this);
        Apply(_controller.Frame);
        Show();
    }

    public void ClosePet()
    {
        if (_closed)
        {
            return;
        }
        Close();
        ReleaseBitmaps();
    }

    public void Apply(PetFrame frame)
    {
        if (_closed || (_applied is { } same && same == frame))
        {
            return;
        }
        var previous = _applied;
        var all = previous is null;
        var pixels = PixelSizeOf(frame);
        var resized = all || previous!.Value.WindowSize != frame.WindowSize;
        if (resized)
        {
            var scaling = RenderScaling > 0 ? RenderScaling : _controller.Space.Scale;
            Width = WindowDips.ForPixels(pixels.Width, scaling);
            Height = WindowDips.ForPixels(pixels.Height, scaling);
        }
        if (all || previous!.Value.WindowPosition != frame.WindowPosition)
        {
            Position = frame.WindowPosition;
        }
        if (resized || previous!.Value.Action != frame.Action || previous.Value.FrameIndex != frame.FrameIndex
            || previous.Value.FacingLeft != frame.FacingLeft)
        {
            // Stretched to the window's pixels here (exact nearest-neighbour), drawn one to one by the view.
            _view.Bitmap = _bitmaps.Get(frame.Action, frame.FrameIndex, frame.FacingLeft, pixels);
        }
        if (all || previous!.Value.WindowRegion != frame.WindowRegion)
        {
            _platform.Windows.SetHitArea(this, frame.WindowRegion);
        }
        if (all || previous!.Value.ClickThrough != frame.ClickThrough)
        {
            _platform.Windows.SetClickThrough(this, frame.ClickThrough);
        }
        _applied = frame;
    }

    // MARK: - Input (Swift PetView mouseDown / mouseDragged / mouseUp)

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Guard(() =>
        {
            Observe(e);
            var point = e.GetCurrentPoint(this);
            if (_pressing || point.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
            {
                return;
            }
            var cursor = _platform.Pointer.Position;
            // Only presses on the pet's opaque pixels count (on the Mac the window ignores the others); a region-shaped
            // window can receive presses on transparent pixels near the pet.
            if (!PetMetrics.Contains(_controller.HitRect, _controller.Space.CursorPoint(cursor)))
            {
                return;
            }
            _pressing = true;
            e.Pointer.Capture(this);
            e.Handled = true;
            Apply(_controller.PointerPressed(cursor));
        });
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Guard(() =>
        {
            Observe(e);
            if (!_pressing)
            {
                return;
            }
            e.Handled = true;
            Apply(_controller.PointerMoved(_platform.Pointer.Position));
        });
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        Guard(() =>
        {
            Observe(e);
            if (!_pressing || e.InitialPressMouseButton != MouseButton.Left)
            {
                return;
            }
            _pressing = false;
            e.Handled = true;
            Apply(_controller.PointerReleased(_platform.Pointer.Position));
            e.Pointer.Capture(null);
        });
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Guard(() =>
        {
            if (!_pressing)
            {
                return;
            }
            // Capture taken away mid-press (another window, Alt-Tab, a system dialog): end it without a drop.
            _pressing = false;
            _controller.CancelInteraction();
            Apply(_controller.Frame);
        });
    }

    /// <summary>The fallback platform (macOS, development) has no global cursor: tell it what this window saw. On
    /// Windows the pointer is read from the system (<c>GetCursorPos</c>) and this does nothing.</summary>
    private void Observe(PointerEventArgs e)
    {
        if (_platform.Pointer is not FallbackPointer fallback)
        {
            return;
        }
        var properties = e.GetCurrentPoint(this).Properties;
        fallback.Observe(this.PointToScreen(e.GetPosition(this)),
            properties.IsLeftButtonPressed || properties.IsRightButtonPressed || properties.IsMiddleButtonPressed);
    }

    private void Guard(Action action)
    {
        if (_closed)
        {
            return;
        }
        try
        {
            action();
        }
        catch (Exception error)
        {
            _onFailure(error);
        }
    }

    private void ReleaseBitmaps()
    {
        _closed = true;
        _view.Bitmap = null;
        _bitmaps.Dispose();
    }
}

/// <summary>Makes <see cref="PetWindow"/>s for the coordinator.</summary>
public sealed class PetWindowFactory(IPlatform platform) : IPetWindowFactory
{
    public IPetWindow Create(PetController controller, Action<Exception> onFailure) =>
        new PetWindow(controller, platform, onFailure);
}

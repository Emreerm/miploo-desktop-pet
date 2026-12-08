using Avalonia;
using Avalonia.Media.Imaging;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Views;

/// <summary>One pet's speech bubble window (Swift <c>BubbleWindow</c>, a borderless, transparent, non-activating
/// <c>NSPanel</c> at the pet's level that always ignores the mouse, showing its image through a nearest-neighbour
/// layer). A dumb view: it shows the <see cref="BubbleFrame"/> the pet's <see cref="PetSpeech"/> decides, or hides for
/// none. It is created on the pet's first bubble, hidden (not closed) between lines and closed with its pet.</summary>
/// <remarks>
/// <para>Overlay contract (<see cref="IWindowStyler"/>): properties in the constructor (<see cref="OverlayWindow"/>),
/// <see cref="IWindowStyler.MakeOverlay"/> before every <c>Show</c> and again on <c>Opened</c>, then
/// <see cref="IWindowStyler.SetClickThrough"/>(true) once: always click-through, no hit region. Calling
/// <c>MakeOverlay</c> before each show also puts the bubble on top of the topmost windows, so above its pet, which was
/// shown earlier.</para>
/// <para>The bitmap is the bubble's pixels at one bitmap pixel per physical pixel (<see cref="PetSpeech.Render"/>),
/// drawn one to one: the window is sized to the frame's physical pixel size at its own render scaling.</para>
/// <para>Bitmaps are made only when the frame's <see cref="BubbleFrame.Image"/> key changes (a typed character, the
/// pop-in ending, a new tail position); moving with the pet reuses the bitmap. At most
/// <see cref="CachedBitmaps"/> are kept: the one shown and the one it replaced, which a render pass started before the
/// swap may still be drawing. A key never comes back within one line (the visible count only grows), so a larger
/// cache would only hold memory.</para>
/// </remarks>
public sealed class BubbleWindow : OverlayWindow, IBubbleWindow
{
    protected override OverlayKind Kind => OverlayKind.Bubble;

    /// <summary>Bitmaps kept alive at once (see the remarks).</summary>
    public const int CachedBitmaps = 2;

    private readonly string _label;
    private readonly Func<BubbleImageKey, RgbaImage?> _render;
    private readonly Func<double> _fallbackScaling;
    private readonly Action<Exception> _onFailure;
    private readonly Action<string>? _log;
    private readonly PetView _view = new();
    /// <summary>The last frame applied in full; null forces the next frame to apply everything.</summary>
    private BubbleFrame? _applied;
    private (BubbleImageKey Key, Bitmap Bitmap)? _current;
    private Bitmap? _previous;
    private bool _shown;
    private bool _clickThroughSet;
    private bool _closed;
    private bool _sizeLogged;

    /// <param name="label">The pet's id, for the log.</param>
    /// <param name="render">The bubble's pixels for a key (<see cref="PetSpeech.Render"/>); null when there is no
    /// art.</param>
    /// <param name="fallbackScaling">The primary screen's scale, used before the window has its own.</param>
    /// <param name="log">Gets one line after the first layout: wanted against real pixel size.</param>
    public BubbleWindow(string label, IPlatform platform, Func<BubbleImageKey, RgbaImage?> render,
                        Func<double> fallbackScaling, Action<Exception> onFailure, Action<string>? log = null)
        : base(platform)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(render);
        ArgumentNullException.ThrowIfNull(fallbackScaling);
        ArgumentNullException.ThrowIfNull(onFailure);
        _label = label;
        _render = render;
        _fallbackScaling = fallbackScaling;
        _onFailure = onFailure;
        _log = log;
        Content = _view;
        Opened += (_, _) => Guard(() =>
        {
            MakeOverlay();
            // The native window may have been rebuilt or restyled while opening: apply everything again.
            if (_applied is { } frame)
            {
                _applied = null;
                ApplyFrame(frame);
            }
        });
        // A new monitor scale changes the DIPs a pixel size needs; apply the size again with the next frame.
        ScalingChanged += (_, _) => _applied = null;
        Closed += (_, _) => ReleaseBitmaps();
        LayoutUpdated += OnLayoutUpdated;
    }

    /// <summary>The window is shown (between <see cref="Apply"/> with a frame and with null).</summary>
    public bool IsBubbleShown => _shown;

    /// <summary>Bitmaps made so far (tests: no bitmap per tick while the image is unchanged).</summary>
    internal int BitmapsMade { get; private set; }

    /// <summary>The key of the bitmap shown.</summary>
    internal BubbleImageKey? ShownKey => _current?.Key;

    public void Apply(BubbleFrame? frame)
    {
        if (_closed)
        {
            return;
        }
        if (frame is not { } next)
        {
            if (_shown)
            {
                _shown = false;
                HideAfterAnEmptyFrame();
            }
            return;
        }
        if (_shown)
        {
            ApplyFrame(next);
            return;
        }
        // Hidden: overlay styles first (and on top of the pet), then size, place and draw, then show without
        // activating, so the bubble appears where and as it should.
        MakeOverlay();
        if (!_clickThroughSet)
        {
            _clickThroughSet = true;
            Platform.Windows.SetClickThrough(this, true);
        }
        ApplyFrame(next);
        _shown = true;
        Show();
    }

    public void CloseBubble()
    {
        if (_closed)
        {
            return;
        }
        _shown = false;
        Close();
        ReleaseBitmaps();
    }

    /// <summary>Hides the window once it has shown nothing for a frame, so the last frame the compositor keeps for it
    /// is empty and showing it again can never flash the previous line. The bitmap is cleared now; the window hides
    /// on the frame after the next one (an animation-frame callback runs before its frame is rendered), unless a new
    /// line showed it again meanwhile.</summary>
    private void HideAfterAnEmptyFrame()
    {
        _view.Bitmap = null;
        // Re-show applies everything again, bitmap included.
        _applied = null;
        RequestAnimationFrame(_ => Guard(() => RequestAnimationFrame(_ => Guard(() =>
        {
            if (!_shown && IsVisible)
            {
                Hide();
            }
        }))));
    }

    private void ApplyFrame(BubbleFrame frame)
    {
        if (_applied is { } same && same == frame)
        {
            return;
        }
        // The new bitmap first, then size and place: no render can show the old line at the new size or place.
        if (_current is not { } current || current.Key != frame.Image)
        {
            ShowBitmap(frame.Image);
        }
        else if (!ReferenceEquals(_view.Bitmap, current.Bitmap))
        {
            _view.Bitmap = current.Bitmap;
        }
        var previous = _applied;
        var resized = previous is null || previous.Value.WindowPixelSize != frame.WindowPixelSize;
        if (resized)
        {
            SizeToPixels(frame.WindowPixelSize, _fallbackScaling());
            if (_shown)
            {
                // Resize now rather than at the next layout pass, so the new size and the new position below reach
                // the native window in this same call (a bubble resizes only for a new line or a new scale).
                UpdateLayout();
            }
        }
        if (previous is null || previous.Value.WindowPosition != frame.WindowPosition)
        {
            Position = frame.WindowPosition;
        }
        _applied = frame;
    }

    private void ShowBitmap(BubbleImageKey key)
    {
        var image = _render(key) ?? throw new InvalidOperationException("The bubble art is not available.");
        var bitmap = FrameBitmaps.ToBitmap(image);
        BitmapsMade++;
        _previous?.Dispose();
        _previous = _current?.Bitmap;
        _current = (key, bitmap);
        _view.Bitmap = bitmap;
    }

    /// <summary>Once per window, after the first layout that follows showing it: wanted against real pixel size.</summary>
    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (_sizeLogged || !_shown || _applied is not { } frame || _log is null)
        {
            return;
        }
        _sizeLogged = true;
        LayoutUpdated -= OnLayoutUpdated;
        Guard(() => _log(DescribeFirstLayout($"bubble window {_label}", frame.WindowPixelSize)));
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
        _previous?.Dispose();
        _previous = null;
        _current?.Bitmap.Dispose();
        _current = null;
    }
}

/// <summary>Makes <see cref="BubbleWindow"/>s for the coordinator.</summary>
public sealed class BubbleWindowFactory(IPlatform platform, AppLog? log = null) : IBubbleWindowFactory
{
    public IBubbleWindow Create(PetSpeech speech, Action<Exception> onFailure)
    {
        ArgumentNullException.ThrowIfNull(speech);
        return new BubbleWindow(speech.Label, platform, speech.Render, () => speech.Scale, onFailure,
            log is null ? null : log.Write);
    }
}

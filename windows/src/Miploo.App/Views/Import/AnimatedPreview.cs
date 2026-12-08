using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Miploo.Core;

namespace Miploo.App.Views.Import;

/// <summary>What drives the import window's animations: something that ticks while running.</summary>
internal interface IPreviewTimer
{
    event Action? Tick;

    bool IsRunning { get; }

    void Start();

    void Stop();
}

/// <summary>A <see cref="DispatcherTimer"/> on the UI thread at 30 ticks a second, enough for every action's fps.</summary>
internal sealed class DispatcherPreviewTimer : IPreviewTimer
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(1.0 / 30) };

    public DispatcherPreviewTimer()
    {
        _timer.Tick += (_, _) => Tick?.Invoke();
    }

    public event Action? Tick;

    public bool IsRunning => _timer.IsEnabled;

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();
}

/// <summary>The one clock every animation of an import window follows (Swift <c>TimelineView(.periodic)</c>): which frame
/// shows is a function of the clock's time alone, so previews of the same action stay in step. The timer runs only
/// while an animation is on screen and the window is not hidden or minimised.</summary>
internal sealed class PreviewClock
{
    private readonly IPreviewTimer _timer;
    private readonly Func<double> _seconds;
    private int _watchers;
    private bool _paused;

    /// <param name="timer">Ticks while running.</param>
    /// <param name="seconds">The time in seconds (any origin).</param>
    public PreviewClock(IPreviewTimer timer, Func<double> seconds)
    {
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        _seconds = seconds ?? throw new ArgumentNullException(nameof(seconds));
        _timer.Tick += () => Tick?.Invoke();
    }

    /// <summary>Raised on every timer tick while an animation is shown.</summary>
    public event Action? Tick;

    public double Now => _seconds();

    /// <summary>The timer is running (tests).</summary>
    public bool IsRunning => _timer.IsRunning;

    /// <summary>The window is hidden or minimised: no ticks until it is shown again.</summary>
    public bool IsPaused
    {
        get => _paused;
        set
        {
            _paused = value;
            Update();
        }
    }

    /// <summary>The app's clock: a dispatcher timer and a stopwatch.</summary>
    public static PreviewClock Real()
    {
        var watch = Stopwatch.StartNew();
        return new PreviewClock(new DispatcherPreviewTimer(), () => watch.Elapsed.TotalSeconds);
    }

    /// <summary>Frame <c>index</c> of <paramref name="count"/> shown <paramref name="seconds"/> into a loop at
    /// <paramref name="fps"/> (the core's <see cref="ActionTiming"/>).</summary>
    public static int FrameAt(double seconds, int count, double fps) =>
        ActionTiming.FrameIndex(seconds, new ActionTiming(count, fps), loops: true);

    public void Watch()
    {
        _watchers++;
        Update();
    }

    public void Unwatch()
    {
        _watchers = Math.Max(0, _watchers - 1);
        Update();
    }

    private void Update()
    {
        var run = _watchers > 0 && !_paused;
        if (run && !_timer.IsRunning)
        {
            _timer.Start();
        }
        else if (!run && _timer.IsRunning)
        {
            _timer.Stop();
        }
    }
}

/// <summary>Frames playing in a loop at <c>fps</c>, nearest-neighbour, fitted to the control (Swift
/// <c>LoopingSprite</c> and the preview's animated frame). Follows its clock only while it is in a window.</summary>
internal sealed class LoopingSprite : Control
{
    private readonly PreviewClock _clock;
    private readonly IReadOnlyList<RgbaImage> _frames;
    private readonly double _fps;
    private int _shown = -1;

    public LoopingSprite(PreviewClock clock, IReadOnlyList<RgbaImage> frames, double fps)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _frames = frames ?? throw new ArgumentNullException(nameof(frames));
        _fps = fps;
        IsHitTestVisible = false;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    /// <summary>The frame drawn now (tests); -1 with no frames.</summary>
    public int ShownIndex => _frames.Count == 0 ? -1 : PreviewClock.FrameAt(_clock.Now, _frames.Count, _fps);

    /// <summary>The image drawn now (tests).</summary>
    public RgbaImage? ShownFrame => ShownIndex is var index and >= 0 ? _frames[index] : null;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _clock.Tick += OnTick;
        _clock.Watch();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _clock.Tick -= OnTick;
        _clock.Unwatch();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        if (ShownFrame is not { } frame)
        {
            return;
        }
        _shown = ShownIndex;
        var bitmap = ImportBitmaps.For(frame);
        context.DrawImage(bitmap, new Rect(bitmap.Size), Fit(frame.Width, frame.Height, Bounds.Size));
    }

    /// <summary>A <paramref name="width"/> × <paramref name="height"/> image fitted into <paramref name="box"/>,
    /// keeping its aspect, centred.</summary>
    internal static Rect Fit(int width, int height, Size box)
    {
        if (width <= 0 || height <= 0 || box.Width <= 0 || box.Height <= 0)
        {
            return default;
        }
        var scale = Math.Min(box.Width / width, box.Height / height);
        var size = new Size(width * scale, height * scale);
        return new Rect(new Point((box.Width - size.Width) / 2, (box.Height - size.Height) / 2), size);
    }

    private void OnTick()
    {
        if (ShownIndex != _shown)
        {
            InvalidateVisual();
        }
    }
}

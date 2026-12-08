using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.App.Views;
using Miploo.Core;
using PixelRect = Avalonia.PixelRect;

namespace Miploo.App.Tests;

/// <summary>The real <see cref="BubbleWindow"/>, made by the app's <see cref="BubbleWindowFactory"/>, on Avalonia's
/// headless platform with Skia drawing: its pixel size, its pixels against <c>BubbleRaster</c>'s, what it tells the
/// styler, and how it is shown, hidden and reused.</summary>
/// <remarks>As <see cref="PetWindowTests"/>: headless sizes a window in DIPs × render scaling without Win32's truncation,
/// so this covers the app's arithmetic and drawing, not <c>WindowImpl.Resize</c>, z-order or click-through on a real
/// desktop.</remarks>
public sealed class BubbleWindowTests : IDisposable
{
    private readonly BubbleResources _bubbles = SpeechBubbles.Bundled();
    private readonly RecordingPlatform _platform = new();
    private readonly TempDirectory _logRoot = new("miploo-bubblewindow-log");
    private readonly AppLog _appLog = new();

    public BubbleWindowTests()
    {
        _appLog.Start(_logRoot.Path);
    }

    public void Dispose()
    {
        _bubbles.Dispose();
        _logRoot.Dispose();
    }

    private string[] LogLines()
    {
        var path = Path.Combine(_logRoot.Path, AppLog.FileName);
        return File.Exists(path)
            ? File.ReadAllLines(path).Select(line => line[(line.IndexOf(' ', StringComparison.Ordinal) + 1)..]).ToArray()
            : [];
    }

    /// <summary>A standing pet on a <paramref name="scale"/> screen saying <paramref name="text"/>, and its bubble
    /// window from the app's factory at the same scale (not shown yet).</summary>
    private (SpeechDriver Driver, BubbleWindow Window) Make(double scale, string text = "Selam Boncuk! Nereye?")
    {
        var driver = new SpeechDriver(_bubbles, scale: scale,
            area: new PixelRect(0, 0, (int)(1600 * scale), (int)(900 * scale)));
        driver.Stand();
        Assert.NotNull(driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: [text]));
        var window = (BubbleWindow)new BubbleWindowFactory(_platform, _appLog).Create(driver.Speech, error => throw error);
        HeadlessWindowExtensions.SetRenderScaling(window, scale);
        return (driver, window);
    }

    /// <summary>The window's pixels must be the raster's output for this frame, byte for byte.</summary>
    private void AssertShows(BubbleWindow window, BubbleFrame frame)
    {
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(frame.WindowPixelSize, window.ClientPixelSize);
        Assert.Equal(frame.WindowPosition, window.Position);
        using var captured = HeadlessWindowExtensions.CaptureRenderedFrame(window)
            ?? throw new InvalidOperationException("No frame was rendered.");
        var shown = new ReadBack(captured);
        // Headless sizes its frame buffer with a plain ceiling of DIPs × scale (see PetWindowTests.AssertShows): one
        // extra column or row where the DIPs carry a rounding error upwards, and it must be empty.
        var headless = PixelSize.FromSize(window.ClientSize, window.RenderScaling);
        Assert.Equal(headless, new PixelSize(shown.Width, shown.Height));
        for (var y = 0; y < shown.Height; y++)
        {
            for (var x = 0; x < shown.Width; x++)
            {
                if (x >= frame.WindowPixelSize.Width || y >= frame.WindowPixelSize.Height)
                {
                    Assert.True(shown[x, y].A == 0, $"headless extra pixel ({x},{y}) is {shown[x, y]}");
                }
            }
        }
        shown = shown.Crop(frame.WindowPixelSize.Width, frame.WindowPixelSize.Height);
        var expected = FrameBitmaps.ToPremultipliedBgra(frame.Image.Render(_bubbles.Raster!));
        Assert.Equal(expected.Length, shown.Width * shown.Height * 4);
        for (var y = 0; y < shown.Height; y++)
        {
            for (var x = 0; x < shown.Width; x++)
            {
                var pixel = shown[x, y];
                var i = (y * shown.Width + x) * 4;
                Assert.True(pixel.B == expected[i] && pixel.G == expected[i + 1] && pixel.R == expected[i + 2]
                    && pixel.A == expected[i + 3],
                    $"{frame.Image} at {window.RenderScaling}: ({x},{y}) is {pixel}, expected B={expected[i]} " +
                    $"G={expected[i + 1]} R={expected[i + 2]} A={expected[i + 3]}");
            }
        }
    }

    /// <summary>Runs render frames until the deferred hide has happened.</summary>
    private static void FinishHiding(BubbleWindow window)
    {
        for (var frame = 0; frame < 10 && window.IsVisible; frame++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
        Assert.False(window.IsVisible, "The bubble window did not hide.");
    }

    /// <summary>The window draws nothing.</summary>
    private static void AssertEmpty(BubbleWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        using var captured = HeadlessWindowExtensions.CaptureRenderedFrame(window)
            ?? throw new InvalidOperationException("No frame was rendered.");
        var shown = new ReadBack(captured);
        for (var y = 0; y < shown.Height; y++)
        {
            for (var x = 0; x < shown.Width; x++)
            {
                Assert.True(shown[x, y].A == 0, $"({x},{y}) is {shown[x, y]} after the bubble was cleared.");
            }
        }
    }

    [Fact]
    public void ANewLineOfAnotherWidthWhileShownResizesAndShowsOnlyTheNewLine()
    {
        HeadlessApp.Run(() =>
        {
            var (driver, window) = Make(1.5, "Hi!");
            try
            {
                window.Apply(driver.Speech.Frame);
                driver.Run(0.5, frame => window.Apply(frame));
                var first = driver.Speech.Frame!.Value;
                AssertShows(window, first);

                // Petting replaces the pet's own bubble at once with a longer line: same window, new size.
                Assert.NotNull(driver.Speech.Say(SpeechEvent.Petted, driver.Now, driver.Context,
                    pool: ["A much longer line here"]));
                var second = driver.Speech.Frame!.Value;
                Assert.NotEqual(first.WindowPixelSize, second.WindowPixelSize);
                window.Apply(second);
                AssertShows(window, second);
                driver.Run(1.5, frame => window.Apply(frame));
                AssertShows(window, driver.Speech.Frame!.Value);
            }
            finally
            {
                window.CloseBubble();
            }
        });
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    public void TheWindowIsTheFramesPixelSizeAndShowsTheRastersPixels(double scale)
    {
        HeadlessApp.Run(() =>
        {
            var (driver, window) = Make(scale);
            try
            {
                var popIn = driver.Speech.Frame!.Value;
                Assert.True(popIn.PopIn);
                window.Apply(popIn);
                AssertShows(window, popIn);

                // Typing, then the whole line, as ticks apply them.
                BubbleFrame? typing = null;
                for (var tick = 0; tick < 10; tick++)
                {
                    typing = driver.Tick();
                }
                Assert.False(typing!.Value.PopIn);
                Assert.InRange(typing.Value.Image.Visible, 1, 20);
                window.Apply(typing);
                AssertShows(window, typing.Value);

                driver.Run(1.5);
                var whole = driver.Speech.Frame!.Value;
                Assert.Equal(21, whole.Image.Visible);
                window.Apply(whole);
                AssertShows(window, whole);
            }
            finally
            {
                window.CloseBubble();
            }
        });
    }

    [Fact]
    public void TheStylerIsAskedForAnAlwaysClickThroughOverlayAndNoHitRegion()
    {
        HeadlessApp.Run(() =>
        {
            var (driver, window) = Make(1.25);
            try
            {
                window.Apply(driver.Speech.Frame);
                Dispatcher.UIThread.RunJobs();
                // A bubble overlay, then click-through, both before Show; the overlay again on Opened.
                Assert.Equal(
                    [("overlay Bubble", false), ("click-through True", false), ("overlay Bubble", true)],
                    _platform.Styler.Calls);

                window.Apply(null);
                FinishHiding(window);
                _platform.Styler.Calls.Clear();
                window.Apply(driver.Tick());
                driver.Run(0.5, frame => window.Apply(frame));

                // Again before the second Show (on top of the pet again) and on its Opened; click-through is never
                // asked again, and no hit area ever.
                Assert.Equal([("overlay Bubble", false), ("overlay Bubble", true)], _platform.Styler.Calls);
                Assert.False(window.ShowActivated);
                Assert.False(window.ShowInTaskbar);
                Assert.True(window.Topmost);
                Assert.False(window.Focusable);
            }
            finally
            {
                window.CloseBubble();
            }
        });
    }

    [Fact]
    public void HiddenBetweenLinesAndReusedNotRecreated()
    {
        HeadlessApp.Run(() =>
        {
            var (driver, window) = Make(1.5, "Hi!");
            try
            {
                window.Apply(driver.Speech.Frame);
                Assert.True(window.IsVisible);
                var session = driver.Speech.Session!.Value;

                driver.Run(session.End - driver.Now + 0.1, frame => window.Apply(frame));
                Assert.Null(driver.Speech.Frame);
                Assert.False(window.IsBubbleShown);
                // The bubble is cleared at once, so the last frame shown before hiding is empty (no old line flashes
                // when the window shows again), and the window hides a frame later.
                AssertEmpty(window);
                FinishHiding(window);
                Assert.False(window.IsVisible);

                driver.Run(SpeechRules.MinimumGap);
                Assert.NotNull(driver.Speech.Say(SpeechEvent.Greeting, driver.Now, driver.Context, pool: ["Again!"]));
                window.Apply(driver.Speech.Frame);
                AssertShows(window, driver.Speech.Frame!.Value);
                Assert.True(window.IsVisible);
            }
            finally
            {
                window.CloseBubble();
            }
        });
    }

    [Fact]
    public void ABitmapIsMadeOnlyWhenTheImageChanges()
    {
        HeadlessApp.Run(() =>
        {
            var (driver, window) = Make(1.25, "Hello there!");
            try
            {
                var keys = new HashSet<BubbleImageKey>();
                var frames = 0;
                window.Apply(driver.Speech.Frame);
                keys.Add(driver.Speech.Frame!.Value.Image);
                driver.Run(driver.Speech.Session!.Value.End - driver.Now - 0.1, frame =>
                {
                    window.Apply(frame);
                    keys.Add(frame!.Value.Image);
                    frames++;
                });

                Assert.True(frames > keys.Count, "The line held no unchanged ticks.");
                Assert.Equal(keys.Count, window.BitmapsMade);
                Assert.Equal(driver.Speech.Frame!.Value.Image, window.ShownKey);
            }
            finally
            {
                window.CloseBubble();
            }
        });
    }

    [Fact]
    public void AScaleChangeOfTheWindowKeepsThePixelSize()
    {
        HeadlessApp.Run(() =>
        {
            var (driver, window) = Make(1.0);
            try
            {
                var frame = driver.Speech.Frame!.Value;
                window.Apply(frame);
                AssertShows(window, frame);

                HeadlessWindowExtensions.SetRenderScaling(window, 1.75);
                Dispatcher.UIThread.RunJobs();
                window.Apply(frame);
                AssertShows(window, frame);
            }
            finally
            {
                window.CloseBubble();
            }
        });
    }

    [Fact]
    public void TheFirstLayoutIsLoggedOnceAndClosingIsFinal()
    {
        HeadlessApp.Run(() =>
        {
            var (driver, window) = Make(1.5);
            window.Apply(driver.Speech.Frame);
            Dispatcher.UIThread.RunJobs();
            using (HeadlessWindowExtensions.CaptureRenderedFrame(window))
            {
            }
            var frame = driver.Speech.Frame!.Value;
            var line = Assert.Single(LogLines());
            Assert.Equal(
                $"bubble window pet-1: wanted {frame.WindowPixelSize.Width}x{frame.WindowPixelSize.Height} px, " +
                $"client {frame.WindowPixelSize.Width}x{frame.WindowPixelSize.Height} px at scale 1.5 (ok); native: recorded",
                line);

            window.CloseBubble();
            window.CloseBubble();
            window.Apply(frame);
            Assert.False(window.IsVisible);
        });
    }

    private sealed class RecordingPlatform : IPlatform
    {
        public RecordingStyler Styler { get; } = new();
        public IWindowStyler Windows => Styler;
        public IPointer Pointer { get; } = new StillPointer();
        public IMonotonicClock Clock { get; } = new ManualClock();
        public ISingleInstance SingleInstance => throw new NotSupportedException();
        public IReadOnlyList<string> PreferredUiLanguages() => [];
        public string DescribeGraphics() => "";
    }

    private sealed class StillPointer : IPointer
    {
        public PixelPoint? Position => new PixelPoint(-10_000, -10_000);
        public bool AnyButtonDown => false;
    }

    private sealed class RecordingStyler : IWindowStyler
    {
        /// <summary>Every call, with whether the window was visible then.</summary>
        public List<(string Call, bool Visible)> Calls { get; } = [];

        public void MakeOverlay(Window window, OverlayKind kind) => Calls.Add(($"overlay {kind}", window.IsVisible));

        public void SetClickThrough(Window window, bool passThrough) =>
            Calls.Add(($"click-through {passThrough}", window.IsVisible));

        public void SetHitArea(Window window, PixelRect? area) => Calls.Add(($"hit area {area}", window.IsVisible));

        public string? DescribeNativeBounds(Window window) => "native: recorded";
    }
}

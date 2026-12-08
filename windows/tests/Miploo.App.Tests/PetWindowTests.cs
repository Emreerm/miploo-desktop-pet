using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.App.Views;
using Miploo.Core;
using Miploo.Core.Tests;
using PixelRect = Avalonia.PixelRect;

namespace Miploo.App.Tests;

/// <summary>The real <see cref="PetWindow"/>, made by the app's <see cref="PetWindowFactory"/>, on Avalonia's headless
/// platform with Skia drawing: its client size in pixels, the pixels it shows, and what it tells the styler.</summary>
/// <remarks>Headless sizes a window in DIPs × render scaling without Win32's truncation, so this covers the app's
/// arithmetic (pixel size → DIPs at the window's own scale → pixels) and drawing, not <c>WindowImpl.Resize</c>.</remarks>
public sealed class PetWindowTests : IDisposable
{
    /// <summary>Boncuk, loaded once: real art, eight actions, 191 x 124 canvases.</summary>
    private static readonly Lazy<LoadedPet> Boncuk = new(() =>
    {
        using var library = new TestLibrary("miploo-petwindow");
        SamplePet.InstallIfLibraryEmpty(library.Library);
        return PetLoader.Load(library.Library.Store(library.Library.Pets()[0].Id))
            ?? throw new InvalidOperationException("Boncuk did not load.");
    });

    private readonly RecordingPlatform _platform = new();
    private readonly TempDirectory _logRoot = new("miploo-petwindow-log");
    private readonly AppLog _appLog = new();

    public PetWindowTests()
    {
        _appLog.Start(_logRoot.Path);
    }

    public void Dispose() => _logRoot.Dispose();

    /// <summary>The log lines without their time stamps.</summary>
    private string[] LogLines()
    {
        var path = System.IO.Path.Combine(_logRoot.Path, AppLog.FileName);
        return File.Exists(path)
            ? File.ReadAllLines(path).Select(line => line[(line.IndexOf(' ', StringComparison.Ordinal) + 1)..]).ToArray()
            : [];
    }

    private PetWindow Show(double screenScale, double windowScale, PetSize size = PetSize.Medium)
    {
        var space = new ScreenSpace(new PixelRect(0, 0, (int)(1600 * screenScale), (int)(900 * screenScale)), screenScale);
        var controller = new PetController(Boncuk.Value, size, space, 400, new SplitMix64(5));
        // The app's factory, wired to an AppLog as PetRuntime wires it.
        var window = (PetWindow)new PetWindowFactory(_platform, _appLog).Create(controller, error => throw error);
        HeadlessWindowExtensions.SetRenderScaling(window, windowScale);
        window.ShowPet();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static PetController ControllerOf(PetWindow window) => window.Controller;

    /// <summary>The window's pixels must be FrameBitmaps.Scaled's output for this frame, exactly.</summary>
    private static void AssertShows(PetWindow window, PetFrame frame)
    {
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(frame.WindowPixelSize, window.ClientPixelSize);
        using var captured = HeadlessWindowExtensions.CaptureRenderedFrame(window)
            ?? throw new InvalidOperationException("No frame was rendered.");
        var shown = new ReadBack(captured);
        // Headless sizes its frame buffer with PixelSize.FromSize (plain ceiling of DIPs × scale); the Win32
        // composition target uses PixelSize.FromSizeCeiling (ceiling with a 1e-6 tolerance), which ClientPixelSize
        // matches. Where the DIPs carry a rounding error upwards, headless adds one column or row.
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
        var action = Boncuk.Value.Actions[frame.Action];
        var source = (frame.FacingLeft ? action.Flipped : action.Frames)[frame.FrameIndex];
        var expected = FrameBitmaps.ToPremultipliedBgra(
            FrameBitmaps.Scaled(source, frame.WindowPixelSize.Width, frame.WindowPixelSize.Height));
        for (var y = 0; y < shown.Height; y++)
        {
            for (var x = 0; x < shown.Width; x++)
            {
                var pixel = shown[x, y];
                var i = (y * shown.Width + x) * 4;
                Assert.True(pixel.B == expected[i] && pixel.G == expected[i + 1] && pixel.R == expected[i + 2]
                    && pixel.A == expected[i + 3],
                    $"{frame.Action} frame {frame.FrameIndex} {(frame.FacingLeft ? "left" : "right")} at " +
                    $"{window.RenderScaling}: ({x},{y}) is {pixel}, expected B={expected[i]} G={expected[i + 1]} R={expected[i + 2]} A={expected[i + 3]}");
            }
        }
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    public void TheWindowIsTheFramesPixelSizeAndShowsItsScaledPixels(double scale)
    {
        HeadlessApp.Run(() =>
        {
            var window = Show(scale, scale);
            try
            {
                var controller = ControllerOf(window);
                var first = controller.Frame;
                AssertShows(window, first);

                // Other frames, the other facing, and a size change, applied the way ticks apply them.
                foreach (var action in new[] { PetAction.Walk, PetAction.Sleep, PetAction.Petted })
                {
                    var frame = first with { Action = action, FrameIndex = 3, FacingLeft = !first.FacingLeft };
                    window.Apply(frame);
                    AssertShows(window, frame);
                }
                var large = controller.SetSize(PetSize.Large);
                Assert.NotEqual(first.WindowPixelSize, large.WindowPixelSize);
                window.Apply(large);
                AssertShows(window, large);
            }
            finally
            {
                window.ClosePet();
            }
        });
    }

    /// <summary>A pet dragged onto a monitor with another scale keeps its physical size: the window converts the
    /// frame's pixels with its own scale, not the primary screen's.</summary>
    [Theory]
    [InlineData(1.0, 1.5)]
    [InlineData(1.5, 1.0)]
    [InlineData(1.25, 1.75)]
    public void OnAMonitorWithAnotherScaleThePixelSizeHolds(double screenScale, double windowScale)
    {
        HeadlessApp.Run(() =>
        {
            var window = Show(screenScale, windowScale);
            try
            {
                AssertShows(window, ControllerOf(window).Frame);

                HeadlessWindowExtensions.SetRenderScaling(window, screenScale);
                Dispatcher.UIThread.RunJobs();
                var frame = ControllerOf(window).Frame;
                window.Apply(frame);
                AssertShows(window, frame);
            }
            finally
            {
                window.ClosePet();
            }
        });
    }

    [Fact]
    public void TheStylerHearsOnlyChanges()
    {
        HeadlessApp.Run(() =>
        {
            var window = Show(1.25, 1.25);
            try
            {
                var frame = ControllerOf(window).Frame;
                // Shown, then opened: each applies everything once.
                Assert.Equal(2, _platform.Styler.HitAreas.Count);
                Assert.Equal(2, _platform.Styler.ClickThroughs.Count);
                Assert.All(_platform.Styler.HitAreas, area => Assert.Equal(frame.WindowRegion, area));
                _platform.Styler.Clear();

                window.Apply(frame);
                window.Apply(frame with { WindowPosition = frame.WindowPosition + new PixelVector(3, 0) });
                Assert.Empty(_platform.Styler.HitAreas);
                Assert.Empty(_platform.Styler.ClickThroughs);

                var region = new PixelRect(1, 2, 30, 40);
                window.Apply(frame with { WindowRegion = region });
                Assert.Equal([(PixelRect?)region], _platform.Styler.HitAreas);
                Assert.Empty(_platform.Styler.ClickThroughs);

                window.Apply(frame with { WindowRegion = region, ClickThrough = !frame.ClickThrough });
                Assert.Single(_platform.Styler.HitAreas);
                Assert.Equal([!frame.ClickThrough], _platform.Styler.ClickThroughs);

                window.Apply(frame with { WindowRegion = null, ClickThrough = !frame.ClickThrough });
                Assert.Equal([(PixelRect?)region, null], _platform.Styler.HitAreas);
                Assert.Single(_platform.Styler.ClickThroughs);
            }
            finally
            {
                window.ClosePet();
            }
        });
    }

    /// <summary>Out of the way of a full-screen app: the window hides (not closed) and shows again where it was, with
    /// the same pixels.</summary>
    [Fact]
    public void HidingAndShowingAgainKeepsTheWindowWhereItWas()
    {
        HeadlessApp.Run(() =>
        {
            var window = Show(1.25, 1.25);
            try
            {
                var frame = ControllerOf(window).Frame;
                var position = window.Position;

                window.HidePet();
                Dispatcher.UIThread.RunJobs();
                Assert.False(window.IsVisible);
                window.HidePet(); // Twice changes nothing.

                window.ShowPet();
                Dispatcher.UIThread.RunJobs();
                Assert.True(window.IsVisible);
                Assert.Equal(position, window.Position);
                AssertShows(window, frame);
            }
            finally
            {
                window.ClosePet();
            }
            // After closing, hiding does nothing.
            window.HidePet();
        });
    }

    /// <summary>p3-5 review I3(a): when the platform cannot read the cursor, a press, a move and a release on the
    /// window use the event's own position on the screen.</summary>
    [Fact]
    public void WithThePointerUnknownTheEventsOwnPositionIsUsed()
    {
        HeadlessApp.Run(() =>
        {
            var window = Show(1.0, 1.0);
            try
            {
                _platform.Still.Position = null;
                var controller = ControllerOf(window);
                var hit = controller.Space.ToWindowPixels(controller.HitRect, controller.Window);
                var onPet = new Point(hit.X + hit.Width / 2.0, hit.Y + hit.Height / 2.0);

                window.MouseDown(onPet, Avalonia.Input.MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.True(controller.IsPressed);

                window.MouseMove(onPet + new Vector(60, -80));
                Dispatcher.UIThread.RunJobs();
                Assert.True(controller.IsDragging);

                window.MouseUp(onPet + new Vector(60, -80), Avalonia.Input.MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.False(controller.IsDragging);
                Assert.Equal(BehaviorMode.Falling, controller.Snapshot.Mode);
            }
            finally
            {
                window.ClosePet();
            }
        });
    }

    [Fact]
    public void TheFirstLayoutIsLoggedOnce()
    {
        HeadlessApp.Run(() =>
        {
            var window = Show(1.5, 1.5);
            try
            {
                var frame = ControllerOf(window).Frame;
                window.Apply(ControllerOf(window).SetSize(PetSize.Small));
                Dispatcher.UIThread.RunJobs();
                using var _ = HeadlessWindowExtensions.CaptureRenderedFrame(window);

                var line = Assert.Single(LogLines());
                Assert.Equal(
                    $"pet window {ControllerOf(window).Pet.Id}: wanted {frame.WindowPixelSize.Width}x{frame.WindowPixelSize.Height} px, " +
                    $"client {frame.WindowPixelSize.Width}x{frame.WindowPixelSize.Height} px at scale 1.5 (ok); native: recorded",
                    line);
            }
            finally
            {
                window.ClosePet();
            }
        });
    }

    private sealed class RecordingPlatform : IPlatform
    {
        public RecordingStyler Styler { get; } = new();
        public IWindowStyler Windows => Styler;
        public StillPointer Still { get; } = new();
        public IPointer Pointer => Still;
        public IMonotonicClock Clock { get; } = new ManualClock();
        public ISingleInstance SingleInstance => throw new NotSupportedException();
        public IReadOnlyList<string> PreferredUiLanguages() => [];
        public string DescribeGraphics() => "";
    }

    internal sealed class StillPointer : IPointer
    {
        public PixelPoint? Position { get; set; } = new PixelPoint(-10_000, -10_000);
        public bool AnyButtonDown => false;
    }

    private sealed class RecordingStyler : IWindowStyler
    {
        public List<PixelRect?> HitAreas { get; } = [];
        public List<bool> ClickThroughs { get; } = [];

        public void Clear()
        {
            HitAreas.Clear();
            ClickThroughs.Clear();
        }

        public void MakeOverlay(Window window, OverlayKind kind)
        {
        }

        public void SetClickThrough(Window window, bool passThrough) => ClickThroughs.Add(passThrough);

        public void SetHitArea(Window window, PixelRect? area) => HitAreas.Add(area);

        public string? DescribeNativeBounds(Window window) => "native: recorded";
    }
}

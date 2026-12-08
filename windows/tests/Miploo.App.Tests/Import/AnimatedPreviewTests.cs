using Avalonia;
using Avalonia.Controls;
using Miploo.App.Shell.Import;
using Miploo.App.Views.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>A timer the test ticks by hand.</summary>
internal sealed class ScriptedPreviewTimer : IPreviewTimer
{
    public event Action? Tick;

    public bool IsRunning { get; private set; }

    public int Starts { get; private set; }

    public void Start()
    {
        IsRunning = true;
        Starts++;
    }

    public void Stop() => IsRunning = false;

    public void Fire() => Tick?.Invoke();
}

/// <summary>Part 5 Task 4: which frame an animation shows is a function of the clock's time and the action's timing
/// alone (the core's <see cref="ActionTiming"/>); the one clock of a window runs only while an animation is on screen
/// and the window is not hidden. A scripted timer and a settable time: nothing waits.</summary>
public sealed class AnimatedPreviewTests
{
    private double _now;
    private readonly ScriptedPreviewTimer _timer = new();

    private PreviewClock Clock() => new(_timer, () => _now);

    private static IReadOnlyList<RgbaImage> Frames(int count) =>
        [.. Enumerable.Range(0, count).Select(index => new RgbaImage(4 + index, 6, fill: (10, 20, 30, 255)))];

    [Theory]
    [InlineData(0.0, 4, 8.0, 0)]
    [InlineData(0.124, 4, 8.0, 0)]
    [InlineData(0.125, 4, 8.0, 1)]
    [InlineData(0.49, 4, 8.0, 3)]
    [InlineData(0.5, 4, 8.0, 0)]
    [InlineData(10.3, 3, 6.0, 1)]
    [InlineData(1.0, 0, 8.0, 0)]
    public void TheFrameIsTheCoresLoopingFrameForTheTime(double seconds, int count, double fps, int expected)
    {
        Assert.Equal(expected, PreviewClock.FrameAt(seconds, count, fps));
        Assert.Equal(ActionTiming.FrameIndex(seconds, new ActionTiming(count, fps), loops: true),
            PreviewClock.FrameAt(seconds, count, fps));
    }

    [Fact]
    public void TheTimerRunsOnlyWhileSomethingWatches()
    {
        var clock = Clock();
        Assert.False(clock.IsRunning);

        clock.Watch();
        clock.Watch();
        Assert.True(clock.IsRunning);
        clock.Unwatch();
        Assert.True(clock.IsRunning);
        clock.Unwatch();
        Assert.False(clock.IsRunning);
        clock.Unwatch();
        clock.Watch();
        Assert.True(clock.IsRunning);
    }

    [Fact]
    public void AHiddenWindowStopsTheTimerAndShowingItStartsItAgain()
    {
        var clock = Clock();
        clock.Watch();

        clock.IsPaused = true;
        Assert.False(clock.IsRunning);
        clock.IsPaused = false;

        Assert.True(clock.IsRunning);
        Assert.Equal(2, _timer.Starts);
    }

    [Fact]
    public void ALoopingSpriteFollowsTheClock()
    {
        HeadlessApp.Run(() =>
        {
            var clock = Clock();
            var frames = Frames(4);
            var sprite = new LoopingSprite(clock, frames, PetAction.Walk.DefaultFps);
            var fps = PetAction.Walk.DefaultFps;

            Assert.Equal(0, sprite.ShownIndex);
            _now = 2.5 / fps;
            Assert.Equal(2, sprite.ShownIndex);
            Assert.Same(frames[2], sprite.ShownFrame);
            _now = 5.5 / fps;
            Assert.Equal(1, sprite.ShownIndex);
            Assert.Equal(-1, new LoopingSprite(clock, [], fps).ShownIndex);
        });
    }

    [Fact]
    public void ASpriteWatchesOnlyWhileInAWindow()
    {
        HeadlessApp.Run(() =>
        {
            var clock = Clock();
            var sprite = new LoopingSprite(clock, Frames(2), 8);
            var window = new Window { Content = sprite };
            Assert.False(clock.IsRunning);

            window.Show();
            Assert.True(clock.IsRunning);
            window.Content = null;
            Assert.False(clock.IsRunning);
            window.Close();
        });
    }

    [Fact]
    public void ASpriteIsFittedKeepingItsAspect()
    {
        Assert.Equal(new Rect(0, 12, 48, 24), LoopingSprite.Fit(20, 10, new Size(48, 48)));
        Assert.Equal(new Rect(14, 0, 20, 48), LoopingSprite.Fit(5, 12, new Size(48, 48)));
        Assert.Equal(default, LoopingSprite.Fit(0, 10, new Size(48, 48)));
        Assert.Equal(default, LoopingSprite.Fit(10, 10, new Size(0, 48)));
    }

    [Fact]
    public void TheReferenceStandsAtItsShareOfTheStage()
    {
        var reference = new SpriteMetrics(40, 60, 10);

        Assert.Equal(184 * PreviewStage.ReferenceShare / 50, PreviewStage.PointsPerPixel(184, reference), 9);
        Assert.Equal(184 * PreviewStage.ReferenceShare, PreviewStage.PointsPerPixel(184, new SpriteMetrics(4, 0, 0)), 9);
    }

    [Fact]
    public void ASpriteStandsCentredOnTheFloorLine()
    {
        var stage = new Size(300, 184);
        var metrics = new SpriteMetrics(40, 60, 10);

        var rect = PreviewStage.SpriteRect(stage, metrics, 2);

        Assert.Equal(new Rect(110, 184 - PreviewStage.FloorInset + 20 - 120, 80, 120), rect);
        // Its feet (the bottom inset above the image's bottom) touch the floor line.
        Assert.Equal(184 - PreviewStage.FloorInset, rect.Bottom - metrics.BottomInset * 2, 9);
    }
}

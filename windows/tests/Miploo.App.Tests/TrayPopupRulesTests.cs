using Avalonia;
using Miploo.App.Platform;
using Miploo.App.Shell;

namespace Miploo.App.Tests;

/// <summary>The left-click popup's placement and open/close rules, without a window.</summary>
public sealed class TrayPopupPlacementTests
{
    // A 1920x1080 primary display at 100 %, taskbar 40 px at the bottom.
    private static readonly PopupScreen Primary =
        new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 1, IsPrimary: true);

    private static readonly Size Menu = new(200, 300);

    private static PixelRect Place(PixelPoint? pointer, Size size, params PopupScreen[] screens) =>
        TrayPopupPlacement.Place(pointer, size, screens)!.Value;

    [Fact]
    public void TaskbarAtTheBottomOpensAboveThePointer()
    {
        Assert.Equal(new PixelRect(1700, 740, 200, 300), Place(new PixelPoint(1700, 1060), Menu, Primary));
    }

    [Fact]
    public void ThePointerAtTheRightEdgeOpensToTheLeftInsideTheWorkArea()
    {
        Assert.Equal(new PixelRect(1719, 740, 200, 300), Place(new PixelPoint(1919, 1079), Menu, Primary));
    }

    [Fact]
    public void TaskbarAtTheTopOpensBelowTheTaskbar()
    {
        var screen = Primary with { WorkArea = new PixelRect(0, 48, 1920, 1032) };
        Assert.Equal(new PixelRect(1700, 48, 200, 300), Place(new PixelPoint(1700, 20), Menu, screen));
    }

    [Fact]
    public void TaskbarOnTheLeftOpensBesideIt()
    {
        var screen = Primary with { WorkArea = new PixelRect(62, 0, 1858, 1080) };
        Assert.Equal(new PixelRect(62, 700, 200, 300), Place(new PixelPoint(30, 1000), Menu, screen));
    }

    [Fact]
    public void TaskbarOnTheRightOpensBesideIt()
    {
        var screen = Primary with { WorkArea = new PixelRect(0, 0, 1858, 1080) };
        Assert.Equal(new PixelRect(1658, 400, 200, 300), Place(new PixelPoint(1890, 400), Menu, screen));
    }

    [Theory]
    [InlineData(1.25, 250, 375)]
    [InlineData(1.5, 300, 450)]
    [InlineData(1.75, 350, 525)]
    [InlineData(2, 400, 600)]
    public void TheSizeIsInPhysicalPixelsAtTheDisplaysScale(double scale, int width, int height)
    {
        var screen = new PopupScreen(new PixelRect(0, 0, 3840, 2160), new PixelRect(0, 0, 3840, 2100), scale, true);
        var placed = Place(new PixelPoint(3700, 2140), Menu, screen);
        Assert.Equal(new PixelSize(width, height), placed.Size);
        Assert.Equal(3700, placed.Right);
        Assert.Equal(2100 - height, placed.Y);
    }

    [Fact]
    public void AFractionalSizeIsRoundedUp()
    {
        var screen = Primary with { Scaling = 1.25 };
        Assert.Equal(new PixelSize(126, 2), Place(new PixelPoint(10, 10), new Size(100.4, 1.2), screen).Size);
    }

    [Fact]
    public void TheDisplayUnderThePointerIsUsedWithItsScale()
    {
        var right = new PopupScreen(new PixelRect(1920, -200, 2560, 1440), new PixelRect(1920, -200, 2560, 1400), 2, false);
        var placed = Place(new PixelPoint(4400, 1220), Menu, Primary, right);
        Assert.Equal(new PixelRect(4400 - 400, 1200 - 600, 400, 600), placed);
    }

    [Fact]
    public void APointerOffEveryDisplayUsesTheNearest()
    {
        var right = new PopupScreen(new PixelRect(1920, 0, 1920, 1080), new PixelRect(1920, 0, 1920, 1040), 1, false);
        var placed = Place(new PixelPoint(5000, 500), Menu, Primary, right);
        Assert.Equal(new PixelRect(3640, 500, 200, 300), placed);
    }

    [Fact]
    public void AnUnknownPointerOpensAtThePrimaryWorkAreasBottomRight()
    {
        var left = new PopupScreen(new PixelRect(-1920, 0, 1920, 1080), new PixelRect(-1920, 0, 1920, 1040), 1, false);
        Assert.Equal(new PixelRect(1720, 740, 200, 300), Place(null, Menu, left, Primary));
    }

    [Fact]
    public void APopupLargerThanTheWorkAreaKeepsItsTopLeftVisible()
    {
        var placed = Place(new PixelPoint(1000, 1000), new Size(2500, 1500), Primary);
        Assert.Equal(new PixelPoint(0, 0), placed.Position);
    }

    [Fact]
    public void AnEmptyWorkAreaFallsBackToTheDisplay()
    {
        var screen = Primary with { WorkArea = default };
        Assert.Equal(new PixelRect(1720, 780, 200, 300), Place(null, Menu, screen));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(0)]
    [InlineData(-1)]
    public void ABadScaleCountsAsOne(double scale)
    {
        Assert.Equal(new PixelSize(200, 300), Place(null, Menu, Primary with { Scaling = scale }).Size);
    }

    [Fact]
    public void NoDisplayGivesNoPlace()
    {
        Assert.Null(TrayPopupPlacement.Place(new PixelPoint(1, 1), Menu, []));
    }

    [Fact]
    public void TheResultIsAlwaysInsideTheWorkArea()
    {
        var screens = new[]
        {
            Primary,
            new PopupScreen(new PixelRect(1920, 0, 1280, 1024), new PixelRect(1920, 30, 1280, 994), 1.5, false),
        };
        for (var x = -100; x < 3300; x += 37)
        {
            for (var y = -100; y < 1200; y += 41)
            {
                var pointer = new PixelPoint(x, y);
                var placed = Place(pointer, Menu, screens);
                var area = TrayPopupPlacement.ScreenFor(pointer, screens)!.Value.WorkArea;
                Assert.True(placed.X >= area.X && placed.Right <= area.Right && placed.Y >= area.Y && placed.Bottom <= area.Bottom,
                    $"{pointer} -> {placed} outside {area}");
            }
        }
    }
}

public sealed class TrayPopupStateTests
{
    private sealed class Clock : IMonotonicClock
    {
        public double Seconds { get; set; } = 100;
    }

    private readonly Clock _clock = new();

    private TrayPopupState Open()
    {
        var state = new TrayPopupState(_clock);
        Assert.Equal(PopupClick.Open, state.Click());
        Assert.True(state.IsOpen);
        return state;
    }

    [Fact]
    public void ASecondClickWhileOpenCloses()
    {
        var state = Open();
        Assert.Equal(PopupClick.Close, state.Click());
        Assert.False(state.IsOpen);
        Assert.Equal(PopupClick.Open, state.Click());
    }

    [Theory]
    [InlineData(PopupDismissal.FocusLost)]
    [InlineData(PopupDismissal.PressOutside)]
    public void TheClickThatDismissedItDoesNotOpenItAgain(PopupDismissal reason)
    {
        var state = Open();
        Assert.True(state.Dismiss(reason));
        _clock.Seconds += 0.2;

        Assert.Equal(PopupClick.Ignore, state.Click());
        Assert.False(state.IsOpen);
        Assert.Equal(PopupClick.Open, state.Click());
    }

    [Fact]
    public void ALaterClickOpensAgain()
    {
        var state = Open();
        state.Dismiss(PopupDismissal.FocusLost);
        _clock.Seconds += TrayPopupState.ReclickWindow.TotalSeconds;

        Assert.Equal(PopupClick.Open, state.Click());
    }

    [Theory]
    [InlineData(PopupDismissal.Chosen)]
    [InlineData(PopupDismissal.Escape)]
    [InlineData(PopupDismissal.Stopped)]
    public void AfterAChoiceOrEscapeTheNextClickOpens(PopupDismissal reason)
    {
        var state = Open();
        state.Dismiss(reason);

        Assert.Equal(PopupClick.Open, state.Click());
    }

    [Fact]
    public void DismissingAClosedPopupDoesNothing()
    {
        var state = new TrayPopupState(_clock);
        Assert.False(state.Dismiss(PopupDismissal.FocusLost));
        Assert.Equal(PopupClick.Open, state.Click());
    }

    [Fact]
    public void APressOutsideDismissesAndAPressInsideDoesNot()
    {
        var state = Open();
        Assert.False(state.Poll(anyButtonDown: false, overPopup: false));
        Assert.False(state.Poll(anyButtonDown: true, overPopup: true));
        Assert.False(state.Poll(anyButtonDown: false, overPopup: false));
        Assert.True(state.Poll(anyButtonDown: true, overPopup: false));
        Assert.False(state.IsOpen);
        Assert.Equal(PopupClick.Ignore, state.Click());
    }

    [Fact]
    public void AButtonHeldSinceTheOpeningClickIsNotAPress()
    {
        var state = Open();
        Assert.False(state.Poll(anyButtonDown: true, overPopup: false));
        Assert.True(state.IsOpen);
        Assert.False(state.Poll(anyButtonDown: false, overPopup: false));
        Assert.True(state.Poll(anyButtonDown: true, overPopup: false));
    }

    [Fact]
    public void AHeldButtonMovedOutsideIsNotANewPress()
    {
        var state = Open();
        state.Poll(anyButtonDown: false, overPopup: true);
        state.Poll(anyButtonDown: true, overPopup: true);
        Assert.False(state.Poll(anyButtonDown: true, overPopup: false));
        Assert.True(state.IsOpen);
    }

    [Fact]
    public void PollingAClosedPopupDoesNothing()
    {
        var state = new TrayPopupState(_clock);
        Assert.False(state.Poll(anyButtonDown: true, overPopup: false));
    }

    [Fact]
    public void ReopeningResetsTheHeldButton()
    {
        var state = Open();
        state.Poll(anyButtonDown: false, overPopup: false);
        state.Dismiss(PopupDismissal.Chosen);
        Assert.Equal(PopupClick.Open, state.Click());
        Assert.False(state.Poll(anyButtonDown: true, overPopup: false));
    }
}

namespace Miploo.Core.Tests;

public class WindowFitTests
{
    private const double Ideal = 764.0;
    private const double Minimum = 480.0;

    [Fact]
    public void FitsKeepsTheIdealHeight()
    {
        // 13-inch MacBook Air: 900 pt screen, ~869 visible below the menu bar, 28 pt title bar.
        Assert.Equal(Ideal, WindowFit.ContentHeight(ideal: Ideal, minimum: Minimum, visibleHeight: 869, titleBarHeight: 28));
        Assert.Equal(Ideal, WindowFit.ContentHeight(ideal: Ideal, minimum: Minimum, visibleHeight: 1400, titleBarHeight: 28));
    }

    [Fact]
    public void ExactFitKeepsTheIdealHeight()
    {
        var visible = Ideal + 28 + WindowFit.ScreenMargin;
        Assert.Equal(Ideal, WindowFit.ContentHeight(ideal: Ideal, minimum: Minimum, visibleHeight: visible, titleBarHeight: 28));
    }

    [Fact]
    public void ShortScreenIsCappedToVisibleHeightLessTitleBarAndMargin()
    {
        var height = WindowFit.ContentHeight(ideal: Ideal, minimum: Minimum, visibleHeight: 700, titleBarHeight: 28);
        Assert.Equal(700 - 28 - WindowFit.ScreenMargin, height);
        Assert.True(height < Ideal);
    }

    [Fact]
    public void NeverBelowTheMinimum()
    {
        Assert.Equal(Minimum, WindowFit.ContentHeight(ideal: Ideal, minimum: Minimum, visibleHeight: 300, titleBarHeight: 28));
        Assert.Equal(Minimum, WindowFit.ContentHeight(ideal: Ideal, minimum: Minimum, visibleHeight: 0, titleBarHeight: 28));
    }

    [Fact]
    public void UnknownScreenKeepsTheIdealHeight()
    {
        Assert.Equal(Ideal, WindowFit.ContentHeight(ideal: Ideal, minimum: Minimum, visibleHeight: null, titleBarHeight: 28));
        Assert.Equal(Ideal, WindowFit.ContentHeight(ideal: Ideal, minimum: Minimum, visibleHeight: double.NaN, titleBarHeight: 28));
    }
}

using Miploo.App.Shell.Import;
using Miploo.Core;

namespace Miploo.App.Tests.Import;

/// <summary>Part 5 Task 3: the import window's size and place on the display it opens on (Swift
/// <c>ImportWindowController.fittedContentSize</c>, through the core's <see cref="WindowFit"/>): the Mac's ideal
/// 720 × 819 when it fits above the taskbar, shorter on a short work area, never shorter than 480 (the steps then
/// scroll); centred in the work area, its title bar never above or left of it.</summary>
public sealed class WindowFitTests
{
    [Fact]
    public void TheIdealSizeIsTheMacs()
    {
        Assert.Equal(720, ImportWindowFit.IdealWidth);
        Assert.Equal(819, ImportWindowFit.IdealHeight);
        Assert.Equal(480, ImportWindowFit.MinimumHeight);
    }

    [Fact]
    public void ATallWorkAreaGetsTheIdealSize()
    {
        // 1920 × 1080 at 100 %, taskbar 48 px: 1032 DIPs high.
        var size = ImportWindowFit.ContentSize(new PixelRect(0, 0, 1920, 1032), 1.0, titleBarHeight: 32);

        Assert.Equal(720, size.Width);
        Assert.Equal(819, size.Height);
    }

    [Theory]
    // 1366 × 768 at 100 %: 720 DIPs high; 720 - 32 - 16 = 672.
    [InlineData(720, 1.0, 32, 672)]
    // 1366 × 768 at 125 %: 576 DIPs; 576 - 32 - 16 = 528.
    [InlineData(720, 1.25, 32, 528)]
    // 1920 × 1080 at 150 %: 688 DIPs; 688 - 32 - 16 = 640.
    [InlineData(1032, 1.5, 32, 640)]
    // 1920 × 1080 at 175 %: 589.71 DIPs; 589.71 - 32 - 16 = 541.71, rounded down.
    [InlineData(1032, 1.75, 32, 541)]
    // A taller title bar takes its height off the content.
    [InlineData(720, 1.0, 40, 664)]
    public void AShortWorkAreaGetsWhatFitsRoundedDown(int workAreaPixels, double scaling, double titleBar, double expected)
    {
        var size = ImportWindowFit.ContentSize(new PixelRect(0, 0, 1366, workAreaPixels), scaling, titleBar);

        Assert.Equal(720, size.Width);
        Assert.Equal(expected, size.Height);
    }

    /// <summary>M-6: 1366 × 768 with a 48-DIP taskbar (work area 768 − 48 × scale pixels high). At 125 % the Mac's
    /// rule fits; at 150 % and 175 % its 480 floor would push the footer under the taskbar, so the whole frame is
    /// held inside the work area instead and the steps scroll.</summary>
    [Theory]
    // 708 px / 1.25 = 566.4 DIPs; 566.4 − 32 − 16 = 518.4.
    [InlineData(708, 1.25, 518)]
    // 696 px / 1.5 = 464 DIPs; 464 − 32 = 432 (the Mac's floor of 480 would not fit).
    [InlineData(696, 1.5, 432)]
    // 684 px / 1.75 = 390.86 DIPs; 390.86 − 32 = 358.86.
    [InlineData(684, 1.75, 358)]
    // The review's case: a 40-px taskbar at 150 %, 480 DIPs of work area.
    [InlineData(720, 1.5, 448)]
    public void TheWholeFrameFitsTheWorkAreaAtAnyScale(int workAreaPixels, double scaling, double expected)
    {
        var area = new PixelRect(0, 0, 1366, workAreaPixels);

        var size = ImportWindowFit.ContentSize(area, scaling, titleBarHeight: 32);
        var frame = ImportWindowFit.FramePixels(size, 32, scaling);
        var place = ImportWindowFit.Centered(area, frame.Width, frame.Height);

        Assert.Equal(expected, size.Height);
        Assert.True(size.Height + 32 <= workAreaPixels / scaling, $"{size.Height} + 32 > {workAreaPixels / scaling}");
        Assert.True(frame.Height <= workAreaPixels, $"{frame.Height} > {workAreaPixels}");
        Assert.True(place.Y + frame.Height <= area.Y + area.Height);
    }

    [Theory]
    // A work area taller than the minimum plus the title bar still gets the Mac's floor.
    [InlineData(520, 1.0, 480)]
    // Shorter ones give it up: the frame stays inside.
    [InlineData(500, 1.0, 468)]
    [InlineData(720, 2.0, 328)]
    public void TheMinimumGivesWayToTheWorkArea(int workAreaPixels, double scaling, double expected)
    {
        var size = ImportWindowFit.ContentSize(new PixelRect(0, 0, 1024, workAreaPixels), scaling, titleBarHeight: 32);

        Assert.Equal(expected, size.Height);
    }

    /// <summary>A work area that cannot hold even the title bar is not believed: the Mac's minimum stands.</summary>
    [Theory]
    [InlineData(1, 1.0)]
    [InlineData(32, 1.0)]
    public void AWorkAreaTooShortForTheTitleBarKeepsTheMinimum(int workAreaPixels, double scaling)
    {
        var size = ImportWindowFit.ContentSize(new PixelRect(0, 0, 1024, workAreaPixels), scaling, titleBarHeight: 32);

        Assert.Equal(480, size.Height);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AnUnknownScaleCountsAsOne(double scaling)
    {
        var size = ImportWindowFit.ContentSize(new PixelRect(0, 0, 1366, 720), scaling, titleBarHeight: 32);

        Assert.Equal(672, size.Height);
    }

    [Fact]
    public void NoKnownWorkAreaKeepsTheIdealHeight()
    {
        Assert.Equal(819, ImportWindowFit.ContentSize(null, 1.0, 32).Height);
        Assert.Equal(819, ImportWindowFit.ContentSize(new PixelRect(0, 0, 0, 0), 1.0, 32).Height);
        Assert.Equal(819, ImportWindowFit.ContentSize(new PixelRect(0, 0, 1366, -5), 1.0, 32).Height);
    }

    [Fact]
    public void ANegativeTitleBarCountsAsNone()
    {
        Assert.Equal(704, ImportWindowFit.ContentSize(new PixelRect(0, 0, 1366, 720), 1.0, -10).Height);
    }

    [Theory]
    // 1366 × 768 at 200 %: 683 DIPs wide, so the window is 683 wide and the steps scroll sideways.
    [InlineData(1366, 2.0, 683)]
    // 1366 at 175 %: 780.57 DIPs, the ideal fits.
    [InlineData(1366, 1.75, 720)]
    // Exactly 720 DIPs wide fits.
    [InlineData(1440, 2.0, 720)]
    // 1280 at 200 %: 640.
    [InlineData(1280, 2.0, 640)]
    // 1366 at 250 %: 546.4, rounded down.
    [InlineData(1366, 2.5, 546)]
    public void ANarrowWorkAreaClampsTheWidth(int workAreaPixels, double scaling, double expected)
    {
        var size = ImportWindowFit.ContentSize(new PixelRect(0, 0, workAreaPixels, 2000), scaling, titleBarHeight: 32);

        Assert.Equal(expected, size.Width);
    }

    [Fact]
    public void NoKnownWorkAreaKeepsTheIdealWidth()
    {
        Assert.Equal(720, ImportWindowFit.ContentSize(null, 1.0, 32).Width);
        Assert.Equal(720, ImportWindowFit.ContentSize(new PixelRect(0, 0, 0, 900), 1.0, 32).Width);
        Assert.Equal(720, ImportWindowFit.ContentSize(new PixelRect(0, 0, -3, 900), 1.0, 32).Width);
    }

    [Fact]
    public void TheStepsAreLaidOutAtTheIdealWidthWhateverTheWindowWidth()
    {
        Assert.Equal(720, ImportWindowFit.LayoutWidth);
        Assert.True(ImportWindowFit.ScrollsSideways(new ImportWindowSize(683, 600)));
        Assert.False(ImportWindowFit.ScrollsSideways(new ImportWindowSize(720, 600)));
    }

    [Fact]
    public void TheFrameIsCentredInTheWorkArea()
    {
        // A second display to the right, taskbar on its left edge (the work area starts 48 px in).
        var place = ImportWindowFit.Centered(new PixelRect(1968, 0, 1872, 1080), frameWidth: 1080, frameHeight: 1280);

        Assert.Equal(1968 + (1872 - 1080) / 2, place.X);
        Assert.Equal(0, place.Y);
    }

    [Fact]
    public void AFrameLargerThanTheWorkAreaKeepsItsTitleBarInside()
    {
        // A taskbar on top: the work area starts 40 px down. The window is taller and wider than the work area.
        var place = ImportWindowFit.Centered(new PixelRect(0, 40, 1000, 600), frameWidth: 1260, frameHeight: 900);

        Assert.Equal(0, place.X);
        Assert.Equal(40, place.Y);
    }

    [Fact]
    public void ACentredFrameFitsWhenItCan()
    {
        var place = ImportWindowFit.Centered(new PixelRect(-1920, 100, 1920, 1000), frameWidth: 720, frameHeight: 851);

        Assert.Equal(-1920 + 600, place.X);
        Assert.Equal(100 + 74, place.Y);
    }

    [Fact]
    public void TheFrameInPixelsAddsTheTitleBarAtTheScale()
    {
        var frame = ImportWindowFit.FramePixels(new ImportWindowSize(720, 819), titleBarHeight: 32, scaling: 1.5);

        Assert.Equal(1080, frame.Width);
        Assert.Equal((int)Math.Ceiling((819 + 32) * 1.5), frame.Height);
    }
}

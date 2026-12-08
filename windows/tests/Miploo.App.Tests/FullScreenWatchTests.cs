using Avalonia;
using Miploo.App.Platform;

namespace Miploo.App.Tests;

/// <summary>The full-screen decision over a snapshot of what Windows reports (<see cref="FullScreenRules"/>): the
/// P/Invoke only fills the snapshot, so the whole rule is checked here, off Windows.</summary>
public sealed class FullScreenWatchTests
{
    private static readonly PixelRect Primary = new(0, 0, 2560, 1440);
    private static readonly PixelRect PrimaryWork = new(0, 0, 2560, 1392);
    private static readonly PixelRect Second = new(2560, 0, 1920, 1080);

    /// <summary>A borderless window exactly over the primary monitor, from another process: a full-screen video.</summary>
    private static ForegroundWindowInfo Video => new(
        ClassName: "Chrome_WidgetWin_1", IsOwnProcess: false, IsVisible: true, IsMinimized: false, IsCloaked: false,
        HasCaption: false, Bounds: Primary, MonitorBounds: Primary, MonitorIsPrimary: true);

    private static FullScreenCover Cover(ForegroundWindowInfo? window, UserNotificationState? state = UserNotificationState.AcceptsNotifications) =>
        FullScreenRules.Cover(new FullScreenSnapshot(window, state));

    public static TheoryData<string, ForegroundWindowInfo?, UserNotificationState?, FullScreenCover> Table => new()
    {
        { "full-screen video on the primary monitor", Video, UserNotificationState.AcceptsNotifications, FullScreenCover.ForegroundCoversMonitor },
        { "a game's window larger than the monitor", Video with { Bounds = new PixelRect(-8, -8, 2576, 1456) }, UserNotificationState.AcceptsNotifications, FullScreenCover.ForegroundCoversMonitor },
        { "the same on the second monitor", Video with { Bounds = Second, MonitorBounds = Second, MonitorIsPrimary = false }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "a maximised window with a caption", Video with { HasCaption = true }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "a maximised window filling the work area", Video with { Bounds = PrimaryWork }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "a window one pixel short of the monitor", Video with { Bounds = new PixelRect(0, 0, 2560, 1439) }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "the desktop (Progman)", Video with { ClassName = "Progman" }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "the desktop (WorkerW)", Video with { ClassName = "WorkerW" }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "the taskbar", Video with { ClassName = "Shell_TrayWnd" }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "one of our own windows", Video with { IsOwnProcess = true }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "minimised", Video with { IsMinimized = true }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "invisible", Video with { IsVisible = false }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "cloaked (another virtual desktop, a suspended app)", Video with { IsCloaked = true }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "an empty monitor rectangle", Video with { MonitorBounds = default }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "no foreground window, nothing busy", null, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "exclusive full screen where the window query failed", null, UserNotificationState.RunningD3DFullScreen, FullScreenCover.NotificationState },
        { "busy (a full-screen app)", null, UserNotificationState.Busy, FullScreenCover.NotificationState },
        { "presentation mode", Video with { HasCaption = true }, UserNotificationState.PresentationMode, FullScreenCover.NotificationState },
        { "quiet time is not full screen", null, UserNotificationState.QuietTime, FullScreenCover.None },
        { "a Store app is not full screen", null, UserNotificationState.App, FullScreenCover.None },
        { "nobody signed in", null, UserNotificationState.NotPresent, FullScreenCover.None },
        { "both queries failed", null, null, FullScreenCover.None },
        { "the window wins when both say so", Video, UserNotificationState.Busy, FullScreenCover.ForegroundCoversMonitor },
        { "our own window full screen, the shell busy", Video with { IsOwnProcess = true }, UserNotificationState.Busy, FullScreenCover.NotificationState },
    };

    [Theory]
    [MemberData(nameof(Table))]
    public void DecidesFromTheSnapshot(string why, ForegroundWindowInfo? window, UserNotificationState? state,
                                       FullScreenCover expected)
    {
        Assert.True(expected == Cover(window, state), why);
    }

    [Fact]
    public void AnUnknownNotificationStateIsNotFullScreen()
    {
        Assert.Equal(FullScreenCover.None, Cover(null, (UserNotificationState)42));
    }

    [Fact]
    public void TheStatesHaveTheirWin32Values()
    {
        // QUERY_USER_NOTIFICATION_STATE, shellapi.h.
        Assert.Equal(1, (int)UserNotificationState.NotPresent);
        Assert.Equal(2, (int)UserNotificationState.Busy);
        Assert.Equal(3, (int)UserNotificationState.RunningD3DFullScreen);
        Assert.Equal(4, (int)UserNotificationState.PresentationMode);
        Assert.Equal(5, (int)UserNotificationState.AcceptsNotifications);
        Assert.Equal(6, (int)UserNotificationState.QuietTime);
        Assert.Equal(7, (int)UserNotificationState.App);
    }

    [Fact]
    public void ThePlatformDefaultNeverCovers()
    {
        Assert.Equal(FullScreenCover.None, NoFullScreenWatch.Instance.Cover);
        Assert.False(((IFullScreenWatch)NoFullScreenWatch.Instance).PrimaryMonitorIsCovered);
        Assert.Same(NoFullScreenWatch.Instance, ((IPlatform)new FallbackPlatform()).FullScreen);
    }

    [Fact]
    public void ReasonsHaveLogNames()
    {
        Assert.Equal("foreground-covers-monitor", FullScreenCover.ForegroundCoversMonitor.LogName());
        Assert.Equal("notification-state", FullScreenCover.NotificationState.LogName());
        Assert.Equal("demo-fullscreen", FullScreenCover.Demo.LogName());
        Assert.Equal("none", FullScreenCover.None.LogName());
    }
}

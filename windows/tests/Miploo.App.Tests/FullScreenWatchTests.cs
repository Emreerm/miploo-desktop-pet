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
        { "a captioned window the monitor's size", Video with { HasCaption = true }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "a captionless window filling the work area", Video with { Bounds = PrimaryWork }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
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
        // p3-6 review I1: busy is per session, not per monitor, so it counts only as a fallback.
        { "our own window in front, the shell busy (a full screen elsewhere)", Video with { IsOwnProcess = true }, UserNotificationState.Busy, FullScreenCover.None },
        { "a full screen on the second monitor, the shell busy", Video with { Bounds = Second, MonitorBounds = Second, MonitorIsPrimary = false }, UserNotificationState.Busy, FullScreenCover.None },
        { "a captioned window in the work area, the shell busy", Video with { HasCaption = true, Bounds = PrimaryWork }, UserNotificationState.Busy, FullScreenCover.None },
        { "a full screen that keeps its caption, the shell busy", Video with { HasCaption = true }, UserNotificationState.Busy, FullScreenCover.NotificationState },
        { "a full screen that keeps its caption, the shell not busy", Video with { HasCaption = true }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "exclusive full screen while the foreground is on the second monitor", Video with { Bounds = Second, MonitorBounds = Second, MonitorIsPrimary = false }, UserNotificationState.RunningD3DFullScreen, FullScreenCover.NotificationState },
        { "presentation mode while the foreground is on the second monitor", Video with { Bounds = Second, MonitorBounds = Second, MonitorIsPrimary = false }, UserNotificationState.PresentationMode, FullScreenCover.NotificationState },
        // p3-6 review I2: a maximised window is never a full screen (with an auto-hidden taskbar it is the monitor's size).
        { "a captionless maximised window the monitor's size (auto-hidden taskbar)", Video with { IsZoomed = true }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "the same, the shell busy", Video with { IsZoomed = true }, UserNotificationState.Busy, FullScreenCover.None },
        { "the same with a caption, the shell busy", Video with { IsZoomed = true, HasCaption = true }, UserNotificationState.Busy, FullScreenCover.None },
        // p3-6 review I3(a): transient shell surfaces that fill the monitor.
        { "Alt-Tab, Task View (Windows 10)", Video with { ClassName = "MultitaskingViewFrame" }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "Alt-Tab, Snap Assist (Windows 11)", Video with { ClassName = "XamlExplorerHostIslandWindow" }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "Start, Search, Action Center", Video with { ClassName = "Windows.UI.Core.CoreWindow" }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "ScreenClippingHost (listed in case it is a window class; the Windows 10 clip overlay is a CoreWindow)", Video with { ClassName = "ScreenClippingHost" }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "a secondary taskbar", Video with { ClassName = "Shell_SecondaryTrayWnd" }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "the foreground staging window", Video with { ClassName = "ForegroundStaging" }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "the tray overflow", Video with { ClassName = "NotifyIconOverflowWindow" }, UserNotificationState.AcceptsNotifications, FullScreenCover.None },
        { "Alt-Tab while the shell is busy", Video with { ClassName = "XamlExplorerHostIslandWindow" }, UserNotificationState.Busy, FullScreenCover.None },
    };

    /// <summary>p3-6 review I4: the reading names the window that decided (so a hide needs two samples of the same
    /// window) and the log detail: class, exe name, style bits, rectangles, primary flag and the shell state; never a
    /// title (the snapshot has none).</summary>
    [Fact]
    public void TheReadingCarriesTheDecidingWindowAndTheLogDetail()
    {
        var video = Video with { Handle = 0x1234, IsPopup = true, HasThickFrame = false, WorkBounds = PrimaryWork, ExeName = "chrome.exe" };
        var reading = FullScreenRules.Read(new FullScreenSnapshot(video, UserNotificationState.Busy));
        Assert.Equal(FullScreenCover.ForegroundCoversMonitor, reading.Cover);
        Assert.Equal(0x1234, reading.Window);
        Assert.Equal("class=Chrome_WidgetWin_1 exe=chrome.exe style=popup rect=0,0 2560x1440 monitor=0,0 2560x1440 primary "
            + "work=0,0 2560x1392 quns=busy", reading.Detail);

        var exclusive = FullScreenRules.Read(new FullScreenSnapshot(null, UserNotificationState.RunningD3DFullScreen));
        Assert.Equal(new FullScreenReading(FullScreenCover.NotificationState, null, "foreground=unknown quns=d3d-full-screen",
            ForegroundUnknown: true, Notification: UserNotificationState.RunningD3DFullScreen), exclusive);
        // p3-6 re-review R1: the lock's reading carries what Visibility needs to call it "no information".
        var locked = FullScreenRules.Read(new FullScreenSnapshot(null, UserNotificationState.NotPresent));
        Assert.Equal(FullScreenCover.None, locked.Cover);
        Assert.True(locked.ForegroundUnknown);
        Assert.Equal(UserNotificationState.NotPresent, locked.Notification);
        Assert.True(locked.SeesNothing(locked: false));
        Assert.True(FullScreenRules.Read(new FullScreenSnapshot(null, UserNotificationState.AcceptsNotifications)).SeesNothing(locked: true));
        Assert.False(FullScreenRules.Read(new FullScreenSnapshot(null, UserNotificationState.AcceptsNotifications)).SeesNothing(locked: false));
        // p3-6 re-review R2: whatever the foreground (here a known, uncovering window; while locked it may be LockApp).
        Assert.True(FullScreenRules.Read(new FullScreenSnapshot(Video with { IsMinimized = true }, UserNotificationState.NotPresent)).SeesNothing(locked: false));
        Assert.True(FullScreenRules.Read(new FullScreenSnapshot(Video with { ClassName = "Windows.UI.Core.CoreWindow" }, UserNotificationState.AcceptsNotifications)).SeesNothing(locked: true));
        Assert.False(FullScreenRules.Read(new FullScreenSnapshot(Video with { ClassName = "Windows.UI.Core.CoreWindow" }, UserNotificationState.AcceptsNotifications)).SeesNothing(locked: false));
        Assert.False(FullScreenRules.Read(new FullScreenSnapshot(Video, UserNotificationState.NotPresent)).SeesNothing(locked: true));
        Assert.False(FullScreenRules.Read(new FullScreenSnapshot(null, UserNotificationState.RunningD3DFullScreen)).SeesNothing(locked: true));

        var keepsCaption = FullScreenRules.Read(new FullScreenSnapshot(
            Video with { Handle = 7, HasCaption = true, HasThickFrame = true, IsZoomed = false, MonitorIsPrimary = true },
            UserNotificationState.Busy));
        Assert.Equal(FullScreenCover.NotificationState, keepsCaption.Cover);
        Assert.Null(keepsCaption.Window);
        Assert.Equal("class=Chrome_WidgetWin_1 exe=? style=caption,thickframe rect=0,0 2560x1440 monitor=0,0 2560x1440 primary "
            + "work=? quns=busy", keepsCaption.Detail);

        var zoomedSecond = FullScreenRules.Read(new FullScreenSnapshot(
            Video with { IsZoomed = true, IsCloaked = true, IsOwnProcess = true, MonitorIsPrimary = false }, null));
        Assert.Equal(FullScreenCover.None, zoomedSecond.Cover);
        Assert.Equal("class=Chrome_WidgetWin_1 exe=? style=maximize rect=0,0 2560x1440 monitor=0,0 2560x1440 secondary "
            + "work=? cloaked own quns=unknown", zoomedSecond.Detail);
    }

    /// <summary>A watch that only knows the reason reads as that reason with no window and no detail.</summary>
    [Fact]
    public void AWatchWithoutASnapshotReadsAsItsCover()
    {
        Assert.Equal(new FullScreenReading(FullScreenCover.None), ((IFullScreenWatch)NoFullScreenWatch.Instance).Read());
        var watch = new FakeFullScreenWatch { Value = FullScreenCover.NotificationState };
        Assert.Equal(new FullScreenReading(FullScreenCover.NotificationState), watch.Read() with { Notification = null });
    }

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

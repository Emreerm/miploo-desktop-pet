using Miploo.App.Platform;

namespace Miploo.App.Shell;

/// <summary>Why the left-click tray popup closed.</summary>
public enum PopupDismissal
{
    /// <summary>An item was chosen (its command runs).</summary>
    Chosen,
    /// <summary>Escape, or the menu's own keyboard handling closed it.</summary>
    Escape,
    /// <summary>Another window took the focus (a click on the taskbar, the desktop or another app).</summary>
    FocusLost,
    /// <summary>A mouse button went down outside the popup and its submenus. Clicking a pet does not move the focus
    /// (pet windows never activate), so this is what closes the popup there.</summary>
    PressOutside,
    /// <summary>The app is stopping, or the tray is no longer wired.</summary>
    Stopped,
}

/// <summary>What a click on the tray icon does to the popup.</summary>
public enum PopupClick
{
    Open,
    Close,
    /// <summary>The click that just closed the popup (its press took the focus away or was outside the popup):
    /// it stays closed, so a second click on the icon closes the popup rather than opening it again.</summary>
    Ignore,
}

/// <summary>The left-click tray popup's open and close rules, without a window. On Windows a click on the tray icon
/// while the popup is open first presses outside it (the popup closes: <see cref="PopupDismissal.PressOutside"/> or
/// <see cref="PopupDismissal.FocusLost"/>) and only then raises the click, on the button's release; that click must
/// not open it again. Call on the UI thread.</summary>
public sealed class TrayPopupState
{
    /// <summary>How long after a dismissal by a press or a focus change a click on the icon still counts as the click
    /// that dismissed it (a click is pressed and released well within this).</summary>
    public static readonly TimeSpan ReclickWindow = TimeSpan.FromSeconds(0.5);

    private readonly IMonotonicClock _clock;
    private double? _dismissedByPressAt;
    private bool _buttonWasDown;

    public TrayPopupState(IMonotonicClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
    }

    public bool IsOpen { get; private set; }

    /// <summary>A click on the tray icon. <see cref="PopupClick.Open"/> and <see cref="PopupClick.Close"/> are
    /// already applied to <see cref="IsOpen"/>; the caller shows or closes the window.</summary>
    public PopupClick Click()
    {
        if (IsOpen)
        {
            IsOpen = false;
            _dismissedByPressAt = null;
            return PopupClick.Close;
        }
        if (_dismissedByPressAt is { } at && _clock.Seconds - at < ReclickWindow.TotalSeconds)
        {
            _dismissedByPressAt = null;
            return PopupClick.Ignore;
        }
        _dismissedByPressAt = null;
        IsOpen = true;
        // The opening click's button is reported up by now; until a release is seen, a held button is not a new press.
        _buttonWasDown = true;
        return PopupClick.Open;
    }

    /// <summary>The popup closed (or must close) for <paramref name="reason"/>. Returns false when it was not
    /// open (a window's close after the state already closed it).</summary>
    public bool Dismiss(PopupDismissal reason)
    {
        if (!IsOpen)
        {
            return false;
        }
        IsOpen = false;
        _dismissedByPressAt = reason is PopupDismissal.FocusLost or PopupDismissal.PressOutside ? _clock.Seconds : null;
        return true;
    }

    /// <summary>The polled mouse state while open: a button that goes down with the pointer outside the popup and
    /// its submenus dismisses it (<see cref="PopupDismissal.PressOutside"/>). Returns true when it did.</summary>
    /// <param name="anyButtonDown">A mouse button is down (<see cref="IPointer.AnyButtonDown"/>).</param>
    /// <param name="overPopup">The pointer is over the popup or one of its open submenus; false when the pointer
    /// position is unknown.</param>
    public bool Poll(bool anyButtonDown, bool overPopup)
    {
        if (!IsOpen)
        {
            return false;
        }
        var pressed = anyButtonDown && !_buttonWasDown;
        _buttonWasDown = anyButtonDown;
        return pressed && !overPopup && Dismiss(PopupDismissal.PressOutside);
    }
}

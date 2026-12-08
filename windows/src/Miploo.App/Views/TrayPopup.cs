using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Miploo.App.Platform;
using IPointer = Miploo.App.Platform.IPointer;
using Miploo.App.Shell;

namespace Miploo.App.Views;

/// <summary>The menu a left click on the tray icon opens (Avalonia on Windows raises only <see cref="TrayIcon.Clicked"/>
/// for it and opens its own menu only on a right click). Built from the same <see cref="TrayMenuItem"/> model as
/// the right-click menu (texts, checks, enabled states, submenus, separators, commands), drawn by the same Fluent
/// menu presenter Avalonia uses for the right-click menu, so the two look alike and follow the system's light or
/// dark theme the same way.</summary>
/// <remarks>
/// <para>The host is a borderless, topmost window kept out of the taskbar (Avalonia then owns it by a hidden window,
/// which also keeps it out of Alt-Tab) that is activated, so the keyboard works: arrows, Enter, Escape. It opens at
/// the pointer, kept inside the work area of the display under it (<see cref="TrayPopupPlacement"/>), and closes
/// on a choice, on Escape, when it loses the focus, and on a press outside it and its submenus (a pet window never
/// takes the focus, so a click on a pet is seen by polling the pointer while open). The open and close rules are
/// <see cref="TrayPopupState"/>. Pet windows are not touched; a pet or bubble window shown while the popup is open puts
/// the popup back on top.</para>
/// <para>Call everything on the UI thread.</para>
/// </remarks>
internal sealed class TrayPopup : IDisposable
{
    /// <summary>How often the pointer is read while the popup is open.</summary>
    internal static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(30);

    private readonly IPointer _pointer;
    private readonly TrayPopupState _state;
    private IReadOnlyList<TrayMenuItem> _items = [];
    private Action<TrayCommand>? _run;
    private PopupWindow? _window;
    private DispatcherTimer? _poll;
    private IDisposable? _overlaysShown;
    private bool _raisePosted;
    private bool _disposed;

    public TrayPopup(IPointer pointer, IMonotonicClock clock)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        _pointer = pointer;
        _state = new TrayPopupState(clock);
    }

    /// <summary>The open popup's window (tests).</summary>
    internal Window? Window => _window;

    internal bool IsOpen => _state.IsOpen;

    /// <summary>The menu to show from now on; an open popup shows it at once (any open submenu closes).</summary>
    public void Show(IReadOnlyList<TrayMenuItem> items, Action<TrayCommand> run)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(run);
        _items = items;
        _run = run;
        if (_window is { } window)
        {
            window.MenuPresenter.ItemsSource = Build(items, Choose);
        }
    }

    /// <summary>A click on the tray icon: opens the popup, or closes it when open (see
    /// <see cref="TrayPopupState.Click"/>). Nothing opens before a menu was given.</summary>
    public void Click()
    {
        if (_disposed || _run is null)
        {
            return;
        }
        switch (_state.Click())
        {
            case PopupClick.Open:
                Open();
                break;
            case PopupClick.Close:
                CloseWindow();
                break;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        Dismiss(PopupDismissal.Stopped);
        CloseWindow();
    }

    /// <summary>Closes the popup for <paramref name="reason"/> (the view's events; tests).</summary>
    internal void Dismiss(PopupDismissal reason)
    {
        if (_state.Dismiss(reason))
        {
            CloseWindow();
        }
    }

    private void Open()
    {
        CloseWindow();
        var window = new PopupWindow(_pointer, Build(_items, Choose));
        // The presenter closes on its own when its interaction handler sees the window deactivated or the platform
        // focus lost (the user pressed elsewhere, often on the tray icon to close it), possibly before our
        // Deactivated handler: a focus loss, which arms the re-click guard. A chosen item and Escape are reported
        // before the presenter hears of them (Choose, the tunnelling key handler), so this close then finds the
        // popup closed already.
        window.MenuPresenter.CloseRequested += () => Dismiss(PopupDismissal.FocusLost);
        window.Deactivated += (_, _) =>
        {
            if (ReferenceEquals(_window, window))
            {
                Dismiss(PopupDismissal.FocusLost);
            }
        };
        // Escape with no submenu open closes the popup, seen before the presenter (which would close it as a
        // focus loss); with a submenu open the presenter closes that submenu only.
        window.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && !window.MenuPresenter.GetVisualDescendants().OfType<MenuItem>().Any(item => item.IsSubMenuOpen))
            {
                e.Handled = true;
                Dismiss(PopupDismissal.Escape);
            }
        }, RoutingStrategies.Tunnel);
        window.Closed += (_, _) =>
        {
            // Closed by something else (the system): the state follows.
            if (ReferenceEquals(_window, window))
            {
                _window = null;
                StopFollowing();
                _state.Dismiss(PopupDismissal.Stopped);
            }
        };
        window.Opened += (_, _) =>
        {
            window.MenuPresenter.Focus(NavigationMethod.Directional);
            KeepOnTop();
        };
        _window = window;
        window.Show();
        _poll = new DispatcherTimer(PollInterval, DispatcherPriority.Input, (_, _) => Poll());
        _poll.Start();
        // A pet or bubble window shown later goes on top of the topmost windows (the styler's MakeOverlay, before
        // Show and again on Opened): put the popup back above it once that show is done.
        _overlaysShown = Visual.IsVisibleProperty.Changed.AddClassHandler<OverlayWindow>((_, e) =>
        {
            if (e.NewValue is true && _window is not null && !_raisePosted)
            {
                _raisePosted = true;
                Dispatcher.UIThread.Post(() =>
                {
                    _raisePosted = false;
                    KeepOnTop();
                }, DispatcherPriority.Background);
            }
        });
    }

    /// <summary>Puts the open popup on top of the topmost windows again, without activating anything (Avalonia's
    /// Win32 window moves to the top of the topmost band, with its submenus, owned by it, when Topmost is set).</summary>
    private void KeepOnTop()
    {
        if (_window is { } window)
        {
            window.Topmost = false;
            window.Topmost = true;
        }
    }

    internal void Poll()
    {
        if (_window is not { } window)
        {
            StopFollowing();
            return;
        }
        var over = _pointer.Position is { } at && Areas(window).Any(area => area.Contains(at));
        if (_state.Poll(_pointer.AnyButtonDown, over))
        {
            CloseWindow();
        }
    }

    /// <summary>A chosen item: its command runs, then the popup closes (the presenter's own close after a click,
    /// when it comes, finds it closed already).</summary>
    private void Choose(TrayCommand command)
    {
        _run?.Invoke(command);
        Dismiss(PopupDismissal.Chosen);
    }

    private void CloseWindow()
    {
        StopFollowing();
        if (_window is { } window)
        {
            _window = null;
            window.Close();
        }
    }

    /// <summary>Stops the pointer poll and the watch for pet and bubble windows shown.</summary>
    private void StopFollowing()
    {
        _poll?.Stop();
        _poll = null;
        _overlaysShown?.Dispose();
        _overlaysShown = null;
    }

    /// <summary>The popup's window and every open submenu, in physical pixels.</summary>
    internal static IEnumerable<PixelRect> Areas(Window window)
    {
        yield return Area(window);
        foreach (var area in SubmenuAreas(window.MenuPresenter()))
        {
            yield return area;
        }
    }

    private static IEnumerable<PixelRect> SubmenuAreas(Visual root)
    {
        foreach (var item in root.GetVisualDescendants().OfType<MenuItem>().Where(item => item.IsSubMenuOpen))
        {
            foreach (var popup in item.GetVisualDescendants().OfType<Popup>())
            {
                if (popup.Child is { } child && TopLevel.GetTopLevel(child) is { } host && !ReferenceEquals(host, TopLevel.GetTopLevel(item)))
                {
                    yield return Area(host);
                    foreach (var area in SubmenuAreas(child))
                    {
                        yield return area;
                    }
                }
            }
        }
    }

    private static PixelRect Area(TopLevel top) =>
        new(top.PointToScreen(default), PixelSize.FromSize(top.ClientSize, top.RenderScaling));

    /// <summary>The model as menu items for the presenter. Headers always escape <c>_</c>: the Fluent menu item
    /// draws its header through an access-key text on every platform.</summary>
    internal static IReadOnlyList<Control> Build(IReadOnlyList<TrayMenuItem> items, Action<TrayCommand> run)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(run);
        return [.. items.Select(item => BuildItem(item, run))];
    }

    private static Control BuildItem(TrayMenuItem item, Action<TrayCommand> run)
    {
        if (item.IsSeparator)
        {
            return new Separator();
        }
        var built = new MenuItem
        {
            Header = TrayView.EscapeAccessKeys(item.Text),
            IsEnabled = item.Enabled,
            ToggleType = item.Checked is null ? MenuItemToggleType.None : MenuItemToggleType.CheckBox,
            IsChecked = item.Checked ?? false,
        };
        if (item.Children.Count > 0)
        {
            built.ItemsSource = Build(item.Children, run);
        }
        if (item.Command is { } command)
        {
            built.Command = new TrayView.ItemCommand(() => run(command), item.Enabled);
        }
        return built;
    }

    /// <summary>The borderless host. Placed at each layout pass, when its size is known, as Avalonia places its own
    /// tray menu.</summary>
    private sealed class PopupWindow : Window
    {
        private readonly IPointer _pointer;
        private PixelPoint? _anchor;

        public PopupWindow(IPointer pointer, IReadOnlyList<Control> items)
        {
            _pointer = pointer;
            WindowDecorations = WindowDecorations.None;
            SizeToContent = SizeToContent.WidthAndHeight;
            CanResize = false;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = true;
            Background = null;
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
            MenuPresenter = new PopupPresenter { ItemsSource = items };
            Content = MenuPresenter;
        }

        public PopupPresenter MenuPresenter { get; }

        protected override void ArrangeCore(Rect finalRect)
        {
            base.ArrangeCore(finalRect);
            // The pointer where the popup opened: a later layout (a rebuild) keeps the popup where it is anchored.
            _anchor ??= _pointer.Position;
            var screens = (Screens?.All ?? [])
                .Select(screen => new PopupScreen(screen.Bounds, screen.WorkingArea, screen.Scaling, screen.IsPrimary))
                .ToList();
            if (TrayPopupPlacement.Place(_anchor, finalRect.Size, screens) is { } placed && placed.Position != Position)
            {
                Position = placed.Position;
            }
        }
    }

    /// <summary>The Fluent menu presenter, closing its host window instead of a flyout (Avalonia's own tray menu does
    /// the same). Its interaction handler calls <see cref="Close"/> on a chosen item and on Escape.</summary>
    internal sealed class PopupPresenter : MenuFlyoutPresenter
    {
        public event Action? CloseRequested;

        protected override Type StyleKeyOverride => typeof(MenuFlyoutPresenter);

        public override void Close()
        {
            SelectedIndex = -1;
            CloseRequested?.Invoke();
        }
    }
}

/// <summary>Reaching the presenter of a popup window.</summary>
internal static class TrayPopupWindowExtensions
{
    public static TrayPopup.PopupPresenter MenuPresenter(this Window window) =>
        window.GetLogicalDescendants().OfType<TrayPopup.PopupPresenter>().First();
}

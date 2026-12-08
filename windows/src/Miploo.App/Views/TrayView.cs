using Avalonia.Controls;
using Miploo.App.Shell;

namespace Miploo.App.Views;

/// <summary>The tray icon's menu and picture, built from the menu model (<see cref="TrayMenu"/>).</summary>
/// <remarks>
/// <para>Avalonia 12.2.1 on Windows (known, read in <c>Avalonia.Win32.TrayIconImpl</c>): a right click
/// (<c>WM_RBUTTONUP</c>) shows the menu as an Avalonia popup window whose items are this <see cref="NativeMenu"/>'s
/// items at that moment, each drawn as a <see cref="MenuItem"/>; a left click (<c>WM_LBUTTONUP</c>) only raises
/// <see cref="TrayIcon.Clicked"/>, and no public API opens the menu. No opening event is raised for a tray menu on
/// Windows (the Win32 exporter only stores the menu), so the menu is rebuilt whenever what it shows changes, not
/// before it opens.</para>
/// <para>A rebuild replaces the items of the same menu; a popup that is open follows the new items.</para>
/// <para>A <see cref="MenuItem"/> header treats <c>_</c> as an access-key marker (the Fluent theme's header uses an
/// <c>AccessText</c>), so a pet named <c>Mi_ploo</c> would show as <c>Miploo</c>: texts are escaped (<c>__</c>)
/// wherever the menu is drawn by Avalonia. macOS draws the tray menu natively from the raw title, so nothing is
/// escaped there.</para>
/// </remarks>
internal sealed class TrayView
{
    private readonly TrayIcon _tray;
    private readonly bool _escapeAccessKeys;
    private readonly Lazy<WindowIcon> _paw = new(PawIcon.Create);
    private readonly Lazy<WindowIcon> _check = new(CheckIcon.Create);

    /// <param name="escapeAccessKeys">Whether headers are drawn through an access-key text (every platform but
    /// macOS).</param>
    public TrayView(TrayIcon tray, bool escapeAccessKeys)
    {
        ArgumentNullException.ThrowIfNull(tray);
        _tray = tray;
        _escapeAccessKeys = escapeAccessKeys;
        _tray.Menu ??= new NativeMenu();
    }

    /// <summary>The menu the tray icon shows.</summary>
    public NativeMenu Menu => _tray.Menu!;

    /// <summary>A click on the icon (a left click on Windows; the right click raises nothing there), on the UI
    /// thread.</summary>
    public event EventHandler? Clicked
    {
        add => _tray.Clicked += value;
        remove => _tray.Clicked -= value;
    }

    /// <summary>Replaces the menu's items with <paramref name="items"/>; choosing one calls <paramref name="run"/>
    /// with its command. Call on the UI thread.</summary>
    public void Show(IReadOnlyList<TrayMenuItem> items, Action<TrayCommand> run)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(run);
        var menu = Menu;
        menu.Items.Clear();
        foreach (var item in items)
        {
            menu.Items.Add(Convert(item, run, _escapeAccessKeys));
        }
    }

    /// <summary>The check mark (after a copy) or the paw.</summary>
    public void ShowCheck(bool check) => _tray.Icon = check ? _check.Value : _paw.Value;

    /// <summary>One model item as a native menu item, with its submenu.</summary>
    internal static NativeMenuItemBase Convert(TrayMenuItem item, Action<TrayCommand> run, bool escapeAccessKeys)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(run);
        if (item.IsSeparator)
        {
            return new NativeMenuItemSeparator();
        }
        var native = new NativeMenuItem
        {
            Header = escapeAccessKeys ? EscapeAccessKeys(item.Text) : item.Text,
            IsEnabled = item.Enabled,
            ToggleType = item.Checked is null ? MenuItemToggleType.None : MenuItemToggleType.CheckBox,
            IsChecked = item.Checked ?? false,
        };
        if (item.Children.Count > 0)
        {
            var submenu = new NativeMenu();
            foreach (var child in item.Children)
            {
                submenu.Items.Add(Convert(child, run, escapeAccessKeys));
            }
            native.Menu = submenu;
        }
        if (item.Command is { } command)
        {
            native.Command = new ItemCommand(() => run(command), item.Enabled);
        }
        return native;
    }

    /// <summary>A menu item's action. Its <see cref="CanExecute"/> is the item's enabled state, because a native
    /// menu item takes its enabled state from its command once it has one.</summary>
    internal sealed class ItemCommand(Action run, bool enabled) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => enabled;

        public void Execute(object? parameter)
        {
            if (enabled)
            {
                run();
            }
        }
    }

    /// <summary>Every <c>_</c> doubled, so an access-key text shows it as typed and takes no access key from it.</summary>
    internal static string EscapeAccessKeys(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Replace("_", "__", StringComparison.Ordinal);
    }
}

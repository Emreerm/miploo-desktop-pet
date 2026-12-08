using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.App.Views;
using Miploo.Core;
using IPointer = Miploo.App.Platform.IPointer;
using PixelRect = Avalonia.PixelRect;

namespace Miploo.App.Tests;

/// <summary>The left-click popup on the headless platform: built from the model like the right-click menu, and its
/// open and close paths that do not depend on the system's focus handling.</summary>
public sealed class TrayPopupViewTests
{
    private sealed class FakePointer : IPointer
    {
        public PixelPoint? Position { get; set; } = new PixelPoint(300, 300);

        public bool AnyButtonDown { get; set; }
    }

    private sealed class Clock : IMonotonicClock
    {
        public double Seconds { get; set; } = 50;
    }

    private static TrayMenuState State(StartState start = StartState.Off) => new(
        new TrayMenuPets.Readable([new PetRecord("pet-aaaaaaaa", "Mi_ploo", false), new PetRecord("pet-bbbbbbbb", "Pamuk", true)]),
        new HashSet<PetAction> { PetAction.Walk },
        PetSize.Medium,
        SpeechBubbles: true,
        AppLanguage.System,
        IsHidden: false,
        start,
        TourRunning: false,
        TrayMenuFeatures.None);

    private static void AssertSame(IReadOnlyList<TrayMenuItem> model, IEnumerable<object?> built)
    {
        var controls = built.ToList();
        Assert.Equal(model.Count, controls.Count);
        for (var index = 0; index < model.Count; index++)
        {
            var item = model[index];
            if (item.IsSeparator)
            {
                Assert.IsType<Separator>(controls[index]);
                continue;
            }
            var menuItem = Assert.IsType<MenuItem>(controls[index]);
            Assert.Equal(TrayView.EscapeAccessKeys(item.Text), menuItem.Header);
            Assert.Equal(item.Enabled, menuItem.IsEnabled);
            Assert.Equal(item.Checked is null ? MenuItemToggleType.None : MenuItemToggleType.CheckBox, menuItem.ToggleType);
            Assert.Equal(item.Checked ?? false, menuItem.IsChecked);
            Assert.Equal(item.Command is not null, menuItem.Command is not null);
            if (item.Children.Count == 0)
            {
                Assert.Null(menuItem.ItemsSource);
            }
            else
            {
                AssertSame(item.Children, menuItem.ItemsSource!.Cast<object?>());
            }
        }
    }

    private static IEnumerable<MenuItem> All(IEnumerable<object?> items) =>
        items.OfType<MenuItem>().SelectMany(item =>
            new[] { item }.Concat(item.ItemsSource is { } children ? All(children.Cast<object?>()) : []));

    private static IEnumerable<object?> Shown(TrayPopup popup) =>
        popup.Window!.MenuPresenter().ItemsSource!.Cast<object?>();

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void ThePopupHasTheModelsTextsChecksEnabledStatesAndNesting(string language)
    {
        HeadlessApp.Run(() =>
        {
            var model = TrayMenu.Build(State(), language == "tr" ? AppLanguage.Turkish : AppLanguage.English);
            using var popup = new TrayPopup(new FakePointer(), new Clock());
            popup.Show(model, _ => { });

            popup.Click();

            Assert.True(popup.IsOpen);
            Assert.NotNull(popup.Window);
            Assert.False(popup.Window!.ShowInTaskbar);
            Assert.True(popup.Window.Topmost);
            AssertSame(model, Shown(popup));
        });
    }

    [Fact]
    public void ChoosingAnItemRunsItsCommandAndCloses()
    {
        HeadlessApp.Run(() =>
        {
            var ran = new List<TrayCommand>();
            var model = TrayMenu.Build(State(), AppLanguage.English);
            using var popup = new TrayPopup(new FakePointer(), new Clock());
            popup.Show(model, ran.Add);
            popup.Click();
            var window = popup.Window!;
            var closed = false;
            window.Closed += (_, _) => closed = true;

            var bubbles = All(Shown(popup)).Single(item => item.Header as string == L10n.String(L10n.Key.SpeechBubbles, "en"));
            bubbles.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

            Assert.Equal([TrayCommand.ToggleSpeechBubbles.Instance], ran);
            Assert.False(popup.IsOpen);
            Assert.True(closed);
            Assert.Null(popup.Window);
        });
    }

    [Fact]
    public void ADisabledItemRunsNothing()
    {
        HeadlessApp.Run(() =>
        {
            var ran = new List<TrayCommand>();
            using var popup = new TrayPopup(new FakePointer(), new Clock());
            popup.Show(TrayMenu.Build(State(StartState.Unavailable), AppLanguage.English), ran.Add);
            popup.Click();

            var start = All(Shown(popup)).Single(item => item.Header as string == L10n.String(L10n.Key.LaunchAtLogin, "en"));
            Assert.False(start.IsEffectivelyEnabled);
            start.Command!.Execute(null);

            Assert.Empty(ran);
        });
    }

    [Fact]
    public void EscapeCloses()
    {
        HeadlessApp.Run(() =>
        {
            using var popup = new TrayPopup(new FakePointer(), new Clock());
            popup.Show(TrayMenu.Build(State(), AppLanguage.English), _ => { });
            popup.Click();

            popup.Window!.MenuPresenter().RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });

            Assert.False(popup.IsOpen);
            Assert.Null(popup.Window);
            popup.Click();
            Assert.True(popup.IsOpen);
        });
    }

    /// <summary>The menu's own keyboard handling (Avalonia's menu interaction handler): arrows move, Enter chooses.
    /// Whether the window really gets the keyboard focus on Windows is a checklist item.</summary>
    [Fact]
    public void ArrowsAndEnterChooseAnItem()
    {
        HeadlessApp.Run(() =>
        {
            var ran = new List<TrayCommand>();
            using var popup = new TrayPopup(new FakePointer(), new Clock());
            popup.Show(TrayMenu.Build(State(), AppLanguage.English), ran.Add);
            popup.Click();
            var presenter = popup.Window!.MenuPresenter();

            void Press(Key key)
            {
                // The selected item has the focus on a real desktop; headless the event goes to it directly.
                var target = (Interactive?)(presenter.SelectedItem as MenuItem) ?? presenter;
                target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });
            }

            Press(Key.Down);
            var first = presenter.SelectedItem;
            Press(Key.Down);
            Assert.NotNull(presenter.SelectedItem);
            Assert.NotSame(first, presenter.SelectedItem);
            // On to the first item without a submenu (disabled items are skipped by the handler).
            for (var step = 0; step < 30 && (presenter.SelectedItem as MenuItem)?.ItemsSource is not null; step++)
            {
                Press(Key.Down);
            }
            var chosen = Assert.IsType<MenuItem>(presenter.SelectedItem);
            Assert.Null(chosen.ItemsSource);
            Assert.True(chosen.IsEffectivelyEnabled);
            Press(Key.Enter);

            Assert.Single(ran);
            Assert.False(popup.IsOpen);
        });
    }

    /// <summary>Escape with the focus on the window but not in the menu (the menu did not take the focus) still
    /// closes it.</summary>
    [Fact]
    public void EscapeOnTheWindowCloses()
    {
        HeadlessApp.Run(() =>
        {
            using var popup = new TrayPopup(new FakePointer(), new Clock());
            popup.Show(TrayMenu.Build(State(), AppLanguage.English), _ => { });
            popup.Click();

            popup.Window!.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });

            Assert.False(popup.IsOpen);
        });
    }

    [Fact]
    public void ASecondClickCloses()
    {
        HeadlessApp.Run(() =>
        {
            using var popup = new TrayPopup(new FakePointer(), new Clock());
            popup.Show(TrayMenu.Build(State(), AppLanguage.English), _ => { });

            popup.Click();
            popup.Click();

            Assert.False(popup.IsOpen);
            Assert.Null(popup.Window);
        });
    }

    [Fact]
    public void APressOutsideClosesAndTheSameClickDoesNotReopen()
    {
        HeadlessApp.Run(() =>
        {
            var pointer = new FakePointer();
            using var popup = new TrayPopup(pointer, new Clock());
            popup.Show(TrayMenu.Build(State(), AppLanguage.English), _ => { });
            popup.Click();
            popup.Poll();

            pointer.Position = new PixelPoint(-5000, -5000);
            pointer.AnyButtonDown = true;
            popup.Poll();

            Assert.False(popup.IsOpen);
            popup.Click();
            Assert.False(popup.IsOpen);
        });
    }

    [Fact]
    public void APressInsideKeepsItOpen()
    {
        HeadlessApp.Run(() =>
        {
            var pointer = new FakePointer();
            using var popup = new TrayPopup(pointer, new Clock());
            popup.Show(TrayMenu.Build(State(), AppLanguage.English), _ => { });
            popup.Click();
            popup.Poll();
            var window = popup.Window!;
            pointer.Position = window.PointToScreen(new Point(5, 5));
            pointer.AnyButtonDown = true;

            popup.Poll();

            Assert.True(popup.IsOpen);
        });
    }

    [Fact]
    public void ARebuildWhileOpenUpdatesIt()
    {
        HeadlessApp.Run(() =>
        {
            using var popup = new TrayPopup(new FakePointer(), new Clock());
            popup.Show(TrayMenu.Build(State(StartState.Off), AppLanguage.English), _ => { });
            popup.Click();
            var window = popup.Window;
            var turkish = TrayMenu.Build(State(StartState.On), AppLanguage.Turkish);

            popup.Show(turkish, _ => { });

            Assert.Same(window, popup.Window);
            Assert.True(popup.IsOpen);
            AssertSame(turkish, Shown(popup));
        });
    }

    [Fact]
    public void NothingOpensBeforeAMenuWasGiven()
    {
        HeadlessApp.Run(() =>
        {
            using var popup = new TrayPopup(new FakePointer(), new Clock());

            popup.Click();

            Assert.False(popup.IsOpen);
            Assert.Null(popup.Window);
        });
    }

    [Fact]
    public void DisposeClosesAndNothingOpensAfter()
    {
        HeadlessApp.Run(() =>
        {
            var popup = new TrayPopup(new FakePointer(), new Clock());
            popup.Show(TrayMenu.Build(State(), AppLanguage.English), _ => { });
            popup.Click();

            popup.Dispose();
            popup.Click();

            Assert.False(popup.IsOpen);
            Assert.Null(popup.Window);
        });
    }

    [Fact]
    public void ItOpensInsideTheWorkAreaAtThePointer()
    {
        HeadlessApp.Run(() =>
        {
            var pointer = new FakePointer();
            using var popup = new TrayPopup(pointer, new Clock());
            popup.Show(TrayMenu.Build(State(), AppLanguage.English), _ => { });

            popup.Click();
            var window = popup.Window!;
            var screens = window.Screens!.All;

            var area = new PixelRect(window.Position, PixelSize.FromSize(window.ClientSize, window.RenderScaling));
            Assert.Contains(screens, screen => screen.WorkingArea.Contains(area));
            Assert.Equal(TrayPopupPlacement.Place(pointer.Position, window.ClientSize,
                [.. screens.Select(screen => new PopupScreen(screen.Bounds, screen.WorkingArea, screen.Scaling, screen.IsPrimary))])!.Value.Position,
                window.Position);
        });
    }
}

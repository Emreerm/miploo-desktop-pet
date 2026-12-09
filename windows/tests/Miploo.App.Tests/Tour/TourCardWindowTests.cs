using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Miploo.App.Bubbles;
using Miploo.App.Platform;
using Miploo.App.Shell.Tour;
using Miploo.App.Views.Tour;
using Miploo.Core;
using PixelRect = Avalonia.PixelRect;

namespace Miploo.App.Tests.Tour;

/// <summary>The card window on Avalonia's headless platform (Swift TourCard.swift): where it opens, what its buttons
/// do, the "Copied" feedback on a scripted clock, and the keys that close it. What only Windows can show (the
/// overlay styles, taking the first click without activating the app, the tray icon's place) is in the report.</summary>
public sealed class TourCardWindowTests : IDisposable
{
    private readonly BubbleRaster _raster = BubbleRaster.LoadBundled();
    private readonly ScriptedScheduler _scheduler = new();
    private readonly FakeTrayIcon _tray = new();
    private readonly List<string> _log = [];
    private string _language = "en";
    private CardScreen? _screen = new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1032), 1.0);
    private int _copies;
    private int _imports;
    private int _dones;
    private PixelFont? _font;

    public TourCardWindowTests() => _font = _raster.Font;

    public void Dispose() => _raster.Dispose();

    private sealed class FakeTrayIcon : ITrayIconBounds
    {
        public PixelRect? Bounds { get; set; }
    }

    private TourCardWindow NewCard() =>
        new(new FakePlatform(), _tray, () => _screen, () => _language, () => _font, _scheduler, _log.Add);

    private void Show(TourCardWindow card) => card.Show(() => _copies++, () => _imports++, () => _dones++);

    private static void Click(PixelButton button) => button.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));

    private static void Press(TourCardWindow card, Key key) =>
        card.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

    private static void Run(Action<TourCardWindow> body, Func<TourCardWindow> make)
    {
        HeadlessApp.Run(() =>
        {
            var card = make();
            try
            {
                body(card);
            }
            finally
            {
                card.Close();
            }
        });
    }

    private void Run(Action<TourCardWindow> body) => Run(body, NewCard);

    [Fact]
    public void ShowOpensTheCardWithoutActivatingItAtTheTrayCorner()
    {
        Run(card =>
        {
            Assert.False(card.IsShowing);

            Show(card);

            Assert.True(card.IsShowing);
            Assert.True(card.IsVisible);
            Assert.False(card.ShowActivated);
            Assert.True(card.Topmost);
            Assert.False(card.ShowInTaskbar);
            var screen = _screen!.Value;
            var expected = TourCardPlacement.Place(screen.WorkArea, TaskbarEdge.Bottom, null, TourCardLayout.Columns,
                card.Layout.Rows.Rows - TourCardArt.TailHeight, unit: 2);
            Assert.Equal(expected, card.Placement);
            Assert.Equal(expected.Position, card.Position);
            Assert.Equal(TailSide.Bottom, card.Placement.Tail.Side);
        });
    }

    [Fact]
    public void AKnownTrayIconIsWhereTheTailPoints()
    {
        _tray.Bounds = new PixelRect(1500, 1040, 24, 32);
        Run(card =>
        {
            Show(card);

            // The icon's middle is 1512; the tail's column starts within one card pixel to its left.
            var unit = 2;
            Assert.Equal(TailSide.Bottom, card.Placement.Tail.Side);
            Assert.InRange(card.Position.X + card.Placement.Tail.At * unit, 1512 - unit, 1512);
        });
    }

    [Fact]
    public void TheWindowIsTheLayersSizeAndTheLayerIsTheArtForThePlacement()
    {
        _screen = new CardScreen(new PixelRect(0, 0, 2880, 1620), new PixelRect(0, 72, 2880, 1548), 1.5);
        Run(card =>
        {
            Show(card);

            // 150 %: three device pixels per card pixel; the taskbar at the top, so the tail points up.
            Assert.Equal(3, card.Unit);
            Assert.Equal(TailSide.Top, card.Placement.Tail.Side);
            var expected = TourCardArt.Layer(card.Layout.Rows, card.Placement.Tail,
                L10n.String(L10n.TourKey.CardTitle, "en"), _raster.Font, 3);
            Assert.Equal(expected, card.LayerImage);
            Assert.Equal(new PixelSize(expected.Width, expected.Height), card.WantedPixelSize);
        });
    }

    [Fact]
    public void HideHidesTheCardAndShowOpensItAgain()
    {
        Run(card =>
        {
            Show(card);
            card.Hide();
            Assert.False(card.IsShowing);
            Assert.False(card.IsVisible);

            Show(card);
            Assert.True(card.IsShowing);
            Click(card.DoneButton);
            Assert.Equal(1, _dones);
        });
    }

    [Fact]
    public void CopyPromptCopiesAndShowsCopiedForOneAndAHalfSeconds()
    {
        Run(card =>
        {
            Show(card);
            Assert.Equal("Copy Prompt", card.CopyButton.Title);

            Click(card.CopyButton);
            Assert.Equal(1, _copies);
            Assert.Equal("Copied", card.CopyButton.Title);

            _scheduler.Advance(TimeSpan.FromMilliseconds(1499));
            Assert.Equal("Copied", card.CopyButton.Title);
            _scheduler.Advance(TimeSpan.FromMilliseconds(1));
            Assert.Equal("Copy Prompt", card.CopyButton.Title);
            Assert.Equal(0, _imports + _dones);
        });
    }

    [Fact]
    public void ASecondCopyKeepsCopiedUntilOneAndAHalfSecondsAfterIt()
    {
        Run(card =>
        {
            Show(card);
            Click(card.CopyButton);
            _scheduler.Advance(TimeSpan.FromSeconds(1));
            Click(card.CopyButton);

            _scheduler.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal("Copied", card.CopyButton.Title);
            _scheduler.Advance(TimeSpan.FromSeconds(0.5));
            Assert.Equal("Copy Prompt", card.CopyButton.Title);
            Assert.Equal(2, _copies);
        });
    }

    [Fact]
    public void AHiddenCardsCopiedFeedbackDoesNotComeBack()
    {
        Run(card =>
        {
            Show(card);
            Click(card.CopyButton);
            card.Hide();
            Show(card);

            Assert.Equal("Copy Prompt", card.CopyButton.Title);
            _scheduler.Advance(TimeSpan.FromSeconds(2));
            Assert.Equal("Copy Prompt", card.CopyButton.Title);
        });
    }

    [Fact]
    public void ImportAndDoneCallTheTour()
    {
        Run(card =>
        {
            Show(card);

            Click(card.ImportButton);
            Assert.Equal((1, 0), (_imports, _dones));
            Click(card.DoneButton);
            Assert.Equal((1, 1), (_imports, _dones));
        });
    }

    [Theory]
    [InlineData(Key.Escape)]
    [InlineData(Key.Enter)]
    public void EscapeAndReturnAreDone(Key key)
    {
        Run(card =>
        {
            Show(card);

            Press(card, key);

            Assert.Equal(1, _dones);
            Assert.Equal(0, _imports);
        });
    }

    [Fact]
    public void OtherKeysDoNothing()
    {
        Run(card =>
        {
            Show(card);
            Press(card, Key.A);
            Assert.Equal(0, _dones + _imports + _copies);
        });
    }

    [Fact]
    public void ALanguageChangeLaysTheCardOutAgainOnlyWhenTheLanguageDiffers()
    {
        Run(card =>
        {
            Show(card);
            var english = card.Layout;

            card.LanguageMayHaveChanged();
            Assert.Same(english, card.Layout);

            _language = "tr";
            card.LanguageMayHaveChanged();
            Assert.Equal("Prompt Kopyala", card.CopyButton.Title);
            Assert.Equal("İçe Aktar…", card.ImportButton.Title);
            Assert.Equal("Bitir", card.DoneButton.Title);
            Assert.Equal(L10n.String(L10n.TourKey.CardTitle, "tr"), card.Title);
            Assert.True(card.IsShowing);
        });
    }

    [Fact]
    public void AScreenChangePlacesTheCardAgain()
    {
        Run(card =>
        {
            Show(card);
            _screen = new CardScreen(new PixelRect(0, 0, 1920, 1080), new PixelRect(48, 0, 1872, 1080), 1.0);

            card.ScreensChanged();

            Assert.Equal(TailSide.Left, card.Placement.Tail.Side);
            Assert.True(new PixelRect(48, 0, 1872, 1080).Contains(new PixelRect(card.Position, card.WantedPixelSize)));
        });
    }

    [Fact]
    public void WithoutAScreenTheCardUsesTheMacsDefaultScreen()
    {
        _screen = null;
        Run(card =>
        {
            Show(card);

            // Swift rebuild: visible frame (0, 0, 1440, 900) when there is no screen, backing 2 → here scale 1.
            Assert.True(new PixelRect(0, 0, 1440, 900).Contains(new PixelRect(card.Position, card.WantedPixelSize)));
            Assert.Equal(2, card.Unit);
        });
    }

    [Fact]
    public void ChangesWhileHiddenDoNothingUntilShown()
    {
        Run(card =>
        {
            _language = "tr";
            card.LanguageMayHaveChanged();
            card.ScreensChanged();
            Assert.False(card.IsVisible);

            Show(card);
            Assert.Equal("Prompt Kopyala", card.CopyButton.Title);
        });
    }

    [Fact]
    public void TheLogSaysWhereTheCardOpened()
    {
        Run(card =>
        {
            Show(card);
            Assert.Contains(_log, line => line.StartsWith("tour card: at ", StringComparison.Ordinal)
                && line.Contains("tray icon unknown", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void WithoutThePixelFontTheCardOpensWithItsArtAndNoPixelText()
    {
        _font = null;
        Run(card =>
        {
            Show(card);
            Assert.True(card.IsShowing);
            Assert.Equal(TourCardArt.Layer(card.Layout.Rows, card.Placement.Tail, card.Title ?? "", null, card.Unit),
                card.LayerImage);
            card.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Assert.Equal(1, _dones);
        });
    }

    [Fact]
    public void TheCardsScreenIsTheScreensBoundsWorkAreaAndScale()
    {
        Assert.Null(TourCardWindow.CardScreenOf(null));
        Run(card =>
        {
            var primary = card.Screens.Primary;
            var expected = primary is null ? (CardScreen?)null
                : new CardScreen(primary.Bounds, primary.WorkingArea, primary.Scaling);
            Assert.Equal(expected, TourCardWindow.CardScreenOf(primary));
        });
    }

    [Fact]
    public void WithoutAScreenSourceTheCardReadsItsOwnScreens()
    {
        Run(_ =>
        {
            var card = new TourCardWindow(new FakePlatform(), _tray, screen: null, () => _language, () => _font,
                _scheduler, _log.Add);
            try
            {
                Show(card);
                var expected = TourCardWindow.CardScreenOf(card.Screens.Primary)?.WorkArea
                    ?? new PixelRect(0, 0, 1440, 900);
                var edge = TourCardPlacement.EdgeOf(TourCardWindow.CardScreenOf(card.Screens.Primary)?.Bounds ?? expected,
                    expected);
                Assert.Equal(TourCardPlacement.Place(expected, edge, null, TourCardLayout.Columns,
                    card.Layout.Rows.Rows - TourCardArt.TailHeight, card.Unit), card.Placement);
            }
            finally
            {
                card.Close();
            }
        });
    }

    [Fact]
    public void AnUnusableScreenIsNone()
    {
        var bounds = new PixelRect(0, 0, 1920, 1080);
        Assert.Null(TourCardWindow.CardScreenOf(bounds, new PixelRect(0, 0, 0, 1032), 1.0));
        Assert.Null(TourCardWindow.CardScreenOf(bounds, new PixelRect(0, 0, 1920, 0), 1.0));
        Assert.Null(TourCardWindow.CardScreenOf(bounds, new PixelRect(0, 0, 1920, 1032), 0));
        Assert.Null(TourCardWindow.CardScreenOf(bounds, new PixelRect(0, 0, 1920, 1032), double.NaN));
        Assert.Equal(new CardScreen(bounds, new PixelRect(0, 40, 1920, 1040), 1.25),
            TourCardWindow.CardScreenOf(bounds, new PixelRect(0, 40, 1920, 1040), 1.25));
    }

    [Fact]
    public void AHiddenCardIsNotLaidOutAgainAndIgnoresKeys()
    {
        Run(card =>
        {
            Show(card);
            card.Hide();
            var layout = card.Layout;
            var placement = card.Placement;
            var lines = _log.Count;

            _language = "tr";
            card.LanguageMayHaveChanged();
            _screen = new CardScreen(new PixelRect(0, 0, 1920, 1080), new PixelRect(60, 0, 1860, 1080), 1.0);
            card.ScreensChanged();
            card.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });

            Assert.Same(layout, card.Layout);
            Assert.Equal(placement, card.Placement);
            Assert.Equal(lines, _log.Count);
            Assert.Equal(0, _dones);
        });
    }

    // Review p5 M-2: Alt+F4 (any close the user asks of the system) is Done; the window stays for the next tour.

    [Theory]
    [InlineData(WindowCloseReason.WindowClosing, false, true)]
    [InlineData(WindowCloseReason.WindowClosing, true, false)]
    [InlineData(WindowCloseReason.ApplicationShutdown, false, false)]
    [InlineData(WindowCloseReason.OSShutdown, false, false)]
    [InlineData(WindowCloseReason.OwnerWindowClosing, false, false)]
    [InlineData(WindowCloseReason.Undefined, false, false)]
    public void OnlyAUsersCloseIsTurnedIntoDone(WindowCloseReason reason, bool programmatic, bool keeps)
    {
        Assert.Equal(keeps, TourCardWindow.KeepsOpenOnClose(reason, programmatic));
    }

    [Fact]
    public void AUsersCloseOnAShownCardIsDoneAndTheCardStaysUsable()
    {
        Run(card =>
        {
            Show(card);

            card.UserAskedToClose();

            Assert.Equal(1, _dones);
            card.Hide();
            Show(card);
            Assert.True(card.IsShowing);
            Assert.True(card.IsVisible);
        });
    }

    [Fact]
    public void AUsersCloseOnAHiddenCardDoesNothing()
    {
        Run(card =>
        {
            Show(card);
            card.Hide();

            card.UserAskedToClose();

            Assert.Equal(0, _dones);
        });
    }

    [Fact]
    public void ACardClosedAnywayIsNotShownAgainAndSaysSo()
    {
        Run(card =>
        {
            Show(card);
            card.Close();

            Show(card);

            Assert.False(card.IsShowing);
            Assert.Contains(_log, line => line.StartsWith("tour card: closed", StringComparison.Ordinal));
        });
    }
}

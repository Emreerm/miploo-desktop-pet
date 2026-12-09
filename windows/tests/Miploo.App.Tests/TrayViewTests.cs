using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.App.Views;
using Miploo.Core;

namespace Miploo.App.Tests;

/// <summary>The native menu built from the model, on the headless platform.</summary>
public sealed class TrayViewTests
{
    private static TrayMenuState State(bool unreadable = false) => new(
        unreadable
            ? TrayMenuPets.Unreadable.Instance
            : new TrayMenuPets.Readable([new PetRecord("pet-aaaaaaaa", "Mi_ploo", false), new PetRecord("pet-bbbbbbbb", "Pamuk", true)]),
        new HashSet<PetAction> { PetAction.Walk },
        PetSize.Medium,
        SpeechBubbles: true,
        AppLanguage.System,
        IsHidden: false,
        StartState.Unavailable,
        TourRunning: false,
        TrayMenuFeatures.None);

    private static void AssertSame(IReadOnlyList<TrayMenuItem> model, IList<NativeMenuItemBase> native, bool escaped)
    {
        Assert.Equal(model.Count, native.Count);
        for (var index = 0; index < model.Count; index++)
        {
            var item = model[index];
            if (item.IsSeparator)
            {
                Assert.IsType<NativeMenuItemSeparator>(native[index]);
                continue;
            }
            var built = Assert.IsType<NativeMenuItem>(native[index]);
            Assert.Equal(escaped ? item.Text.Replace("_", "__", StringComparison.Ordinal) : item.Text, built.Header);
            Assert.Equal(item.Enabled, built.IsEnabled);
            Assert.Equal(item.Checked is null ? MenuItemToggleType.None : MenuItemToggleType.CheckBox, built.ToggleType);
            Assert.Equal(item.Checked ?? false, built.IsChecked);
            if (item.Children.Count == 0)
            {
                Assert.Null(built.Menu);
            }
            else
            {
                AssertSame(item.Children, built.Menu!.Items, escaped);
            }
            Assert.Equal(item.Command is not null, built.Command is not null);
        }
    }

    private static IEnumerable<NativeMenuItem> All(IEnumerable<NativeMenuItemBase> items) =>
        items.OfType<NativeMenuItem>().SelectMany(item => new[] { item }.Concat(item.Menu is { } menu ? All(menu.Items) : []));

    [Theory]
    [InlineData("en", false)]
    [InlineData("tr", true)]
    public void TheMenuHasTheModelsTextsChecksEnabledStatesAndNesting(string language, bool unreadable)
    {
        HeadlessApp.Run(() =>
        {
            var model = TrayMenu.Build(State(unreadable), language == "tr" ? AppLanguage.Turkish : AppLanguage.English);
            using var tray = new TrayIcon();
            var view = new TrayView(tray, escapeAccessKeys: true);

            view.Show(model, _ => { });

            AssertSame(model, view.Menu.Items, escaped: true);
        });
    }

    [Fact]
    public void ARebuildReplacesTheItems()
    {
        HeadlessApp.Run(() =>
        {
            using var tray = new TrayIcon();
            var view = new TrayView(tray, escapeAccessKeys: true);
            var english = TrayMenu.Build(State(), AppLanguage.English);
            var turkish = TrayMenu.Build(State(unreadable: true), AppLanguage.Turkish);

            view.Show(english, _ => { });
            var menu = view.Menu;
            view.Show(turkish, _ => { });

            Assert.Same(menu, tray.Menu);
            AssertSame(turkish, view.Menu.Items, escaped: true);
        });
    }

    [Fact]
    public void ChoosingAnItemRunsItsCommandAndADisabledItemRunsNothing()
    {
        HeadlessApp.Run(() =>
        {
            using var tray = new TrayIcon();
            var view = new TrayView(tray, escapeAccessKeys: true);
            var ran = new List<TrayCommand>();
            var model = TrayMenu.Build(State(), AppLanguage.English);
            view.Show(model, ran.Add);

            var large = All(view.Menu.Items).Single(item => item.Header == L10n.String(L10n.Key.SizeLarge, "en"));
            large.Command!.Execute(null);
            var start = All(view.Menu.Items).Single(item => item.Header == L10n.String(L10n.Key.LaunchAtLogin, "en"));
            Assert.False(start.IsEnabled);
            Assert.False(start.Command!.CanExecute(null));
            start.Command.Execute(null);

            Assert.Equal([new TrayCommand.SetSize(PetSize.Large)], ran);
        });
    }

    [Fact]
    public void WithoutAccessKeysTextsAreAsTyped()
    {
        HeadlessApp.Run(() =>
        {
            using var tray = new TrayIcon();
            var view = new TrayView(tray, escapeAccessKeys: false);
            var model = TrayMenu.Build(State(), AppLanguage.English);

            view.Show(model, _ => { });

            AssertSame(model, view.Menu.Items, escaped: false);
            Assert.Contains(All(view.Menu.Items), item => item.Header == "Mi_ploo");
        });
    }

    [Theory]
    [InlineData("Mi_ploo", "Mi__ploo")]
    [InlineData("a__b", "a____b")]
    [InlineData("Pamuk", "Pamuk")]
    [InlineData("", "")]
    public void UnderscoresAreDoubled(string text, string escaped)
    {
        Assert.Equal(escaped, TrayView.EscapeAccessKeys(text));
    }

    /// <summary>What an access text draws (its laid-out runs).</summary>
    private static string Shown(AccessText text) =>
        string.Concat(text.TextLayout.TextLines.SelectMany(line => line.TextRuns).Select(run => run.Text.ToString()))
            .TrimEnd('\r', '\n', '\u2029');

    /// <summary>Why the escape: a Fluent <see cref="MenuItem"/> (what the Windows tray popup draws each item with)
    /// takes the letter after a single <c>_</c> as its access key and hides the underscore; a doubled one is drawn as
    /// one underscore.</summary>
    [Fact]
    public void AMenuItemHeaderTreatsAnUnderscoreAsAnAccessKey()
    {
        HeadlessApp.Run(() =>
        {
            var plain = new MenuItem { Header = "Mi_ploo" };
            var escaped = new MenuItem { Header = TrayView.EscapeAccessKeys("Mi_ploo") };
            var window = new Window { Content = new Menu { ItemsSource = new[] { plain, escaped } } };
            window.Show();
            try
            {
                var texts = window.GetVisualDescendants().OfType<AccessText>().ToList();
                var plainText = texts.Single(text => ReferenceEquals(text.FindAncestorOfType<MenuItem>(), plain));
                var escapedText = texts.Single(text => ReferenceEquals(text.FindAncestorOfType<MenuItem>(), escaped));

                Assert.Equal("p", plainText.AccessKey?.ToString().ToLowerInvariant());
                Assert.Equal("Miploo", Shown(plainText));
                Assert.Equal("Mi_ploo", Shown(escapedText));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void TheCheckReplacesThePawAndBack()
    {
        HeadlessApp.Run(() =>
        {
            using var tray = new TrayIcon { Icon = PawIcon.Create() };
            var view = new TrayView(tray, escapeAccessKeys: true);

            view.ShowCheck(true);
            var check = tray.Icon;
            view.ShowCheck(false);
            var paw = tray.Icon;
            view.ShowCheck(true);

            Assert.NotNull(check);
            Assert.NotNull(paw);
            Assert.NotSame(check, paw);
            Assert.Same(check, tray.Icon);
        });
    }
}

public sealed class CheckIconTests
{
    [Fact]
    public void TheCheckIsAThirtyTwoPixelImageWithClearCornersAndALightStroke()
    {
        var image = CheckIcon.CreateImage();

        Assert.Equal((PawIcon.Size, PawIcon.Size), (image.Width, image.Height));
        Assert.Equal(0, image.Pixel(0, 0).A);
        Assert.Equal(0, image.Pixel(31, 31).A);
        Assert.Equal(0, image.Pixel(26, 26).A);
        // On the stroke's corner: light and opaque; just outside the stroke: the dark outline.
        Assert.Equal(255, image.Pixel(13, 22).A);
        Assert.True(image.Pixel(13, 22).R > 200);
        Assert.True(image.Pixel(13, 27).R < 120);
        Assert.True(image.Pixel(13, 27).A > 0);
    }
}

/// <summary>The clipboard behind <see cref="IClipboardText"/>: failures are logged, never thrown. The headless
/// platform's clipboard is in memory, never the machine's.</summary>
public sealed class AvaloniaClipboardTextTests
{
    private readonly List<string> _warnings = [];

    [Fact]
    public void TextReachesTheClipboard()
    {
        HeadlessApp.Run(() =>
        {
            var window = new Window();
            var clipboard = window.Clipboard!;
            var text = new AvaloniaClipboardText(() => clipboard, _warnings.Add);

            text.SetText("Miploo prompt ı İ");

            var read = clipboard.TryGetTextAsync();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal("Miploo prompt ı İ", read.Result);
            Assert.Empty(_warnings);
        });
    }

    [Fact]
    public void TheAppsOwnWindowlessClipboardWorks()
    {
        HeadlessApp.Run(() =>
        {
            var text = new AvaloniaClipboardText(_warnings.Add);

            text.SetText("grid");

            Assert.Empty(_warnings);
        });
    }

    [Fact]
    public void NoClipboardIsLogged()
    {
        new AvaloniaClipboardText(() => null, _warnings.Add).SetText("x");
        Assert.Single(_warnings);
    }

    [Fact]
    public void AClipboardThatThrowsIsLogged()
    {
        new AvaloniaClipboardText(() => throw LeakyErrors.Bug(), _warnings.Add).SetText("x");
        // Part 6 task 1: the kind, never the message.
        LeakyErrors.AssertKindOnly(Assert.Single(_warnings), nameof(InvalidOperationException));
    }

    [Fact]
    public void AFailedCopyIsLoggedWhenItFails()
    {
        HeadlessApp.Run(() =>
        {
            var clipboard = new Window().Clipboard!;
            var failed = new AvaloniaClipboardText(() => clipboard, _warnings.Add,
                (_, _) => Task.FromException(new System.ComponentModel.Win32Exception(5, $"OpenClipboard failed for {LeakyErrors.FilePath}")));

            failed.SetText("x");

            LeakyErrors.AssertKindOnly(Assert.Single(_warnings), "Win32Exception");
        });
    }

    [Fact]
    public void TheFallbackCopiesNothing()
    {
        NoClipboardText.Instance.SetText("x");
    }
}

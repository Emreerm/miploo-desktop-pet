using Miploo.App.Shell;
using Miploo.App.Views;
using Miploo.Core;

namespace Miploo.App.Tests;

/// <summary>The menu built from the real state, and the rebuilds.</summary>
public sealed class TrayMenuSourceTests : IDisposable
{
    private readonly TempDirectory _root = new("miploo-tray-source");
    private readonly TestLibrary _pets = new("miploo-tray-source-lib");
    private readonly SettingsStore _settings;
    private readonly FakeStart _start = new();
    private readonly List<string> _warnings = [];
    private IReadOnlyList<string> _system = ["en-US"];

    public TrayMenuSourceTests()
    {
        Directory.CreateDirectory(_root.Path);
        _settings = TestSettings.Open(_root.Path, _warnings.Add);
    }

    public void Dispose()
    {
        _settings.Flush();
        _root.Dispose();
        _pets.Dispose();
    }

    private TrayMenuSource Make(PetLibrary? library = null) =>
        new(library ?? _pets.Library, _settings, _start, () => _system, () => false, TrayMenuFeatures.None, _warnings.Add);

    private string AddPet(params PetAction[] actions) =>
        _pets.AddPet(store =>
        {
            foreach (var action in actions)
            {
                TestFrames.Save(store, action,
                    Enumerable.Range(0, 6).Select(_ => TestFrames.Canvas(16, 16, new PixelRect(4, 4, 8, 8))).ToList());
            }
        });

    [Fact]
    public void TheStateComesFromTheLibraryTheSettingsAndTheStartEntry()
    {
        var first = AddPet(PetAction.Walk, PetAction.Sleep);
        AddPet(PetAction.Walk);
        _pets.Library.SetHidden(true, first);
        _settings.PetSize = PetSize.Large;
        _settings.SpeechBubbles = false;
        _settings.IsHidden = true;
        _settings.Language = AppLanguage.Turkish;
        _start.State = StartState.On;

        var state = Make().ReadState();

        var records = Assert.IsType<TrayMenuPets.Readable>(state.Pets).Records;
        Assert.Equal(2, records.Count);
        Assert.True(records[0].Hidden);
        Assert.Equal(new HashSet<PetAction> { PetAction.Walk, PetAction.Sleep }, state.DefaultPetActions);
        Assert.Equal(
            (PetSize.Large, false, AppLanguage.Turkish, true, StartState.On, false, TrayMenuFeatures.None),
            (state.PetSize, state.SpeechBubbles, state.Language, state.IsHidden, state.StartWithWindows, state.TourRunning, state.Features));
    }

    [Theory]
    [InlineData("tr-TR", "tr")]
    [InlineData("en-GB", "en")]
    public void TheMenuIsInTheLanguageInForce(string system, string expected)
    {
        AddPet(PetAction.Walk);
        _system = [system];
        var source = Make();

        var items = source.Build();

        Assert.Equal(TrayMenu.Build(source.ReadState(), expected == "tr" ? AppLanguage.Turkish : AppLanguage.English), items);
    }

    [Fact]
    public void AChosenLanguageWinsOverTheSystems()
    {
        _system = ["en-US"];
        _settings.Language = AppLanguage.Turkish;
        var source = Make();

        Assert.Equal(TrayMenu.Build(source.ReadState(), AppLanguage.Turkish), source.Build());
    }

    /// <summary>An unreadable pet list gives the notice and is logged once while it stays unreadable.</summary>
    [Fact]
    public void AnUnreadableListGivesTheNoticeAndOneLogLine()
    {
        using var broken = new TempDirectory("miploo-tray-source-broken");
        Directory.CreateDirectory(broken.Path);
        // An index written by a newer version: the library refuses to read it (UnsupportedVersion).
        var newerRoot = Path.Combine(broken.Path, "library");
        Directory.CreateDirectory(newerRoot);
        File.WriteAllText(Path.Combine(newerRoot, "pets.json"), "{ \"version\": 99, \"pets\": [] }");
        var source = Make(new PetLibrary(newerRoot, new NoRecycle(), new NoSignal(), TimeSpan.FromSeconds(1)));

        var state = source.ReadState();
        source.ReadState();

        Assert.Same(TrayMenuPets.Unreadable.Instance, state.Pets);
        Assert.Empty(state.DefaultPetActions);
        Assert.Single(_warnings, line => line.StartsWith("menu: the pet list could not be read", StringComparison.Ordinal));
        Assert.Contains(source.Build(), item => item.Text == L10n.String(L10n.Key.PetLibraryUnreadable, "en") && !item.Enabled);
    }

    private sealed class NoRecycle : IRecycleBin
    {
        public void MoveToRecycleBin(string folderPath) => throw new InvalidOperationException("not in this test");
    }

    private sealed class NoSignal : IChangeSignal
    {
        public void Post()
        {
        }
    }
}

/// <summary>Rebuilds run off the UI thread, fold together, and apply on the UI thread.</summary>
public sealed class TrayMenuRefreshTests
{
    private readonly ManualWork _work = new();
    private readonly ManualUi _ui = new();
    private readonly List<IReadOnlyList<TrayMenuItem>> _applied = [];
    private readonly List<string> _warnings = [];
    private int _builds;
    private string _text = "A";

    private TrayMenuRefresh Make(Func<IReadOnlyList<TrayMenuItem>>? build = null) =>
        new(build ?? (() =>
        {
            _builds++;
            return [TrayMenuItem.Item(_text, TrayCommand.Quit.Instance)];
        }), _applied.Add, _work, _ui, _warnings.Add);

    [Fact]
    public void ARequestBuildsInTheBackgroundAndAppliesOnTheUiThread()
    {
        var refresh = Make();

        refresh.Request();
        Assert.Equal(0, _builds);
        _work.RunAll();
        Assert.Equal(1, _builds);
        Assert.Empty(_applied);
        _ui.RunAll();

        Assert.Equal("A", Assert.Single(_applied)[0].Text);
    }

    /// <summary>Requests during a build fold into one more build (a burst costs at most two).</summary>
    [Fact]
    public void RequestsDuringABuildFoldIntoOneMore()
    {
        TrayMenuRefresh? refresh = null;
        var inside = 0;
        refresh = Make(() =>
        {
            _builds++;
            var text = _text;
            if (inside++ == 0)
            {
                refresh!.Request();
                refresh.Request();
                refresh.Request();
                _text = "B";
            }
            return [TrayMenuItem.Item(text, TrayCommand.Quit.Instance)];
        });

        refresh.Request();
        _work.RunAll();
        _ui.RunAll();

        Assert.Equal(2, _builds);
        Assert.Equal(["A", "B"], _applied.Select(items => items[0].Text));
    }

    [Fact]
    public void AMenuEqualToTheOneShownIsNotAppliedAgain()
    {
        var refresh = Make();

        refresh.Request();
        _work.RunAll();
        _ui.RunAll();
        refresh.Request();
        _work.RunAll();
        _ui.RunAll();
        _text = "B";
        refresh.Request();
        _work.RunAll();
        _ui.RunAll();

        Assert.Equal(3, _builds);
        Assert.Equal(["A", "B"], _applied.Select(items => items[0].Text));
    }

    [Fact]
    public void AFailedBuildIsLoggedAndLaterRequestsStillBuild()
    {
        var fail = true;
        var refresh = Make(() =>
        {
            _builds++;
            return fail ? throw LeakyErrors.Bug() : [TrayMenuItem.Item("ok", TrayCommand.Quit.Instance)];
        });

        refresh.Request();
        _work.RunAll();
        fail = false;
        refresh.Request();
        _work.RunAll();
        _ui.RunAll();

        // Part 6 task 1: the kind, never the message.
        LeakyErrors.AssertKindOnly(Assert.Single(_warnings), nameof(InvalidOperationException));
        Assert.Equal("ok", Assert.Single(_applied)[0].Text);
    }
}

/// <summary><c>--dump-menu</c>: the menu as first built, in the log, for a known state in both languages.</summary>
public sealed class TrayMenuDumpTests : IDisposable
{
    private readonly TempDirectory _root = new("miploo-tray-dump");

    public void Dispose() => _root.Dispose();

    private static TrayMenuState Known() => new(
        new TrayMenuPets.Readable([new PetRecord("pet-aaaaaaaa", "Boncuk", false), new PetRecord("pet-bbbbbbbb", "Pamuk", true)]),
        new HashSet<PetAction> { PetAction.Walk, PetAction.Idle },
        PetSize.Medium,
        SpeechBubbles: true,
        AppLanguage.System,
        IsHidden: false,
        StartState.Off,
        TourRunning: false,
        TrayMenuFeatures.None);

    private string[] Dump(AppLanguage language)
    {
        var log = new AppLog();
        log.Start(_root.Path);
        TrayWiring.DumpMenu(log, TrayMenu.Build(Known(), language));
        // Each line: "<UTC time> <message>".
        return File.ReadAllLines(Path.Combine(_root.Path, AppLog.FileName)).Select(line => line[(line.IndexOf(' ', StringComparison.Ordinal) + 1)..]).ToArray();
    }

    [Fact]
    public void English()
    {
        Assert.Equal(ExpectedEnglish, Dump(AppLanguage.English));
    }

    [Fact]
    public void Turkish()
    {
        Assert.Equal(ExpectedTurkish, Dump(AppLanguage.Turkish));
    }

    private static readonly string[] ExpectedEnglish =
    [
        "menu (--dump-menu):",
        "menu: (disabled) Import Sprite Sheet…",
        "menu: ---",
        "menu: Copy Prompt >",
        "menu:     All Actions (One Image)",
        "menu:     ---",
        "menu:     [x] Walk",
        "menu:     [x] Walk (Full Prompt)",
        "menu:     ---",
        "menu:     [ ] Run",
        "menu:     [ ] Run (Full Prompt)",
        "menu:     [x] Idle",
        "menu:     [x] Idle (Full Prompt)",
        "menu:     [ ] Sit",
        "menu:     [ ] Sit (Full Prompt)",
        "menu:     [ ] Stretch",
        "menu:     [ ] Stretch (Full Prompt)",
        "menu:     [ ] Sleep",
        "menu:     [ ] Sleep (Full Prompt)",
        "menu:     [ ] Fall",
        "menu:     [ ] Fall (Full Prompt)",
        "menu:     [ ] Petted",
        "menu:     [ ] Petted (Full Prompt)",
        "menu: Pet Size >",
        "menu:     [ ] Small",
        "menu:     [x] Medium",
        "menu:     [ ] Large",
        "menu: [x] Speech Bubbles",
        "menu: Language / Dil >",
        "menu:     [x] System",
        "menu:     [ ] Türkçe",
        "menu:     [ ] English",
        "menu: ---",
        "menu: (disabled) Pets",
        "menu: [x] Boncuk",
        "menu: [ ] Pamuk",
        "menu: Hide All Pets",
        "menu: ---",
        "menu: [ ] Start with Windows",
        "menu: (disabled) Show Tour",
        "menu: ---",
        "menu: Quit Miploo",
    ];

    private static readonly string[] ExpectedTurkish =
    [
        "menu (--dump-menu):",
        "menu: (disabled) Sprite Sayfası İçe Aktar…",
        "menu: ---",
        "menu: Prompt Kopyala >",
        "menu:     Tüm Hareketler (Tek Görsel)",
        "menu:     ---",
        "menu:     [x] Yürüme",
        "menu:     [x] Yürüme (Tam Prompt)",
        "menu:     ---",
        "menu:     [ ] Koşma",
        "menu:     [ ] Koşma (Tam Prompt)",
        "menu:     [x] Bekleme",
        "menu:     [x] Bekleme (Tam Prompt)",
        "menu:     [ ] Oturma",
        "menu:     [ ] Oturma (Tam Prompt)",
        "menu:     [ ] Esneme",
        "menu:     [ ] Esneme (Tam Prompt)",
        "menu:     [ ] Uyuma",
        "menu:     [ ] Uyuma (Tam Prompt)",
        "menu:     [ ] Düşme",
        "menu:     [ ] Düşme (Tam Prompt)",
        "menu:     [ ] Sevilme",
        "menu:     [ ] Sevilme (Tam Prompt)",
        "menu: Pet Boyutu >",
        "menu:     [ ] Küçük",
        "menu:     [x] Orta",
        "menu:     [ ] Büyük",
        "menu: [x] Konuşma Balonları",
        "menu: Language / Dil >",
        "menu:     [x] Sistem",
        "menu:     [ ] Türkçe",
        "menu:     [ ] English",
        "menu: ---",
        "menu: (disabled) Petler",
        "menu: [x] Boncuk",
        "menu: [ ] Pamuk",
        "menu: Tüm Petleri Gizle",
        "menu: ---",
        "menu: [ ] Windows ile Başlat",
        "menu: (disabled) Tanıtım Turu",
        "menu: ---",
        "menu: Miploo’dan Çık",
    ];
}

using System.Globalization;
using Miploo.App.Shell;
using Miploo.Core;
using static Miploo.App.Shell.TrayMenuItem;

namespace Miploo.App.Tests;

/// <summary>The tray menu model against StatusMenu.swift, item by item, in both languages. Expected menus are written
/// out with literal texts, so a wrong key, order, check or enabled state shows as a difference.</summary>
public sealed class TrayMenuTests
{
    private static readonly PetRecord Ada = new("a1", "Ada", Hidden: false);
    private static readonly PetRecord Rex = new("b2", "Rex", Hidden: false);

    internal static TrayMenuState State(
        IReadOnlyList<PetRecord>? pets = null,
        IReadOnlySet<PetAction>? actions = null,
        PetSize size = PetSize.Medium,
        bool bubbles = true,
        AppLanguage language = AppLanguage.System,
        bool hidden = false,
        StartState start = StartState.Off,
        bool tourRunning = false,
        TrayMenuFeatures? features = null) =>
        new(pets is null ? new TrayMenuPets.Readable([Ada]) : new TrayMenuPets.Readable(pets),
            actions ?? new HashSet<PetAction>(), size, bubbles, language, hidden, start, tourRunning,
            features ?? TrayMenuFeatures.None);

    private static TrayMenuState Unreadable() => State() with { Pets = TrayMenuPets.Unreadable.Instance };

    // English and Turkish texts, written out.

    private sealed record Texts(
        string Import, string CopyPrompt, string Grid, string Full, string[] Actions, string PetSize, string[] Sizes,
        string Bubbles, string Language, string System, string Pets, string HidePet, string ShowPet, string HideAll,
        string ShowAll, string Unreadable, string Start, string ShowTour, string SkipTour, string Quit);

    /// <summary>Actions in grid order: Walk, Run, Idle, Sit, Stretch, Sleep, Fall, Petted.</summary>
    private static readonly Texts English = new(
        "Import Sprite Sheet…", "Copy Prompt", "All Actions (One Image)", "(Full Prompt)",
        ["Walk", "Run", "Idle", "Sit", "Stretch", "Sleep", "Fall", "Petted"],
        "Pet Size", ["Small", "Medium", "Large"], "Speech Bubbles", "Language / Dil", "System", "Pets",
        "Hide Pet", "Show Pet", "Hide All Pets", "Show All Pets", "Can’t read the pet list", "Start with Windows",
        "Show Tour", "Skip Tour", "Quit Miploo");

    /// <summary>The dotted and dotless i as the core spells them (Konuşma Balonları, okunamıyor, Başlat, Çık).</summary>
    private static readonly Texts Turkish = new(
        "Sprite Sayfası İçe Aktar…", "Prompt Kopyala", "Tüm Hareketler (Tek Görsel)", "(Tam Prompt)",
        ["Yürüme", "Koşma", "Bekleme", "Oturma", "Esneme", "Uyuma", "Düşme", "Sevilme"],
        "Pet Boyutu", ["Küçük", "Orta", "Büyük"], "Konuşma Balonları", "Language / Dil", "Sistem", "Petler",
        "Peti Gizle", "Peti Göster", "Tüm Petleri Gizle", "Tüm Petleri Göster", "Pet listesi okunamıyor",
        "Windows ile Başlat", "Tanıtım Turu", "Turu Atla", "Miploo’dan Çık");

    private static Texts For(AppLanguage language) => language == AppLanguage.Turkish ? Turkish : English;

    private static TrayMenuItem PromptMenu(Texts t, IReadOnlySet<PetAction> imported)
    {
        var children = new List<TrayMenuItem>
        {
            Item(t.Grid, new TrayCommand.CopyPrompt(null, Full: false)),
            Separator,
        };
        var order = PetAction.GridOrder;
        for (var index = 0; index < order.Count; index++)
        {
            var action = order[index];
            var check = imported.Contains(action);
            children.Add(Item(t.Actions[index], new TrayCommand.CopyPrompt(action, Full: false), isChecked: check));
            children.Add(Item($"{t.Actions[index]} {t.Full}", new TrayCommand.CopyPrompt(action, Full: true), isChecked: check));
            if (action == PetAction.Walk)
            {
                children.Add(Separator);
            }
        }
        return Submenu(t.CopyPrompt, children);
    }

    private static TrayMenuItem SizeMenu(Texts t, PetSize size) => Submenu(t.PetSize,
    [
        Item(t.Sizes[0], new TrayCommand.SetSize(PetSize.Small), isChecked: size == PetSize.Small),
        Item(t.Sizes[1], new TrayCommand.SetSize(PetSize.Medium), isChecked: size == PetSize.Medium),
        Item(t.Sizes[2], new TrayCommand.SetSize(PetSize.Large), isChecked: size == PetSize.Large),
    ]);

    private static TrayMenuItem LanguageMenu(Texts t, AppLanguage choice) => Submenu(t.Language,
    [
        Item(t.System, new TrayCommand.SetLanguage(AppLanguage.System), isChecked: choice == AppLanguage.System),
        Item("Türkçe", new TrayCommand.SetLanguage(AppLanguage.Turkish), isChecked: choice == AppLanguage.Turkish),
        Item("English", new TrayCommand.SetLanguage(AppLanguage.English), isChecked: choice == AppLanguage.English),
    ]);

    /// <summary>The menu for one shown pet with every default: the shape most users see.</summary>
    private static List<TrayMenuItem> OnePetMenu(Texts t) =>
    [
        Item(t.Import, TrayCommand.OpenImport.Instance, enabled: false),
        Separator,
        PromptMenu(t, new HashSet<PetAction>()),
        SizeMenu(t, PetSize.Medium),
        Item(t.Bubbles, TrayCommand.ToggleSpeechBubbles.Instance, isChecked: true),
        LanguageMenu(t, AppLanguage.System),
        Item(t.HidePet, TrayCommand.ToggleHidden.Instance),
        Separator,
        Item(t.Start, new TrayCommand.SetStartWithWindows(true), isChecked: false),
        Item(t.ShowTour, TrayCommand.ShowTour.Instance, enabled: false),
        Separator,
        Item(t.Quit, TrayCommand.Quit.Instance),
    ];

    public static TheoryData<AppLanguage> Languages => [AppLanguage.English, AppLanguage.Turkish];

    [Theory]
    [MemberData(nameof(Languages))]
    public void OnePetGivesTheMacItemsInOrder(AppLanguage language)
    {
        Assert.Equal(OnePetMenu(For(language)), TrayMenu.Build(State(), language));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void TwoPetsAddThePetsSectionAndHideAllPets(AppLanguage language)
    {
        var t = For(language);
        var expected = OnePetMenu(t);
        var hide = expected.FindIndex(item => item.Text == t.HidePet);
        expected[hide] = Item(t.HideAll, TrayCommand.ToggleHidden.Instance);
        expected.InsertRange(hide,
        [
            Separator,
            Notice(t.Pets),
            Item("Ada", new TrayCommand.TogglePet("a1", Hide: true), isChecked: true),
            Item("Rex", new TrayCommand.TogglePet("b2", Hide: true), isChecked: true),
        ]);

        Assert.Equal(expected, TrayMenu.Build(State(pets: [Ada, Rex]), language));
    }

    /// <summary>A lone pet hidden on its own keeps its item, or it could never be shown again
    /// (StatusMenu.swift:86-90).</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void ALonePetHiddenOnItsOwnKeepsItsItem(AppLanguage language)
    {
        var t = For(language);
        var expected = OnePetMenu(t);
        var hide = expected.FindIndex(item => item.Text == t.HidePet);
        expected.InsertRange(hide,
        [
            Separator,
            Notice(t.Pets),
            Item("Ada", new TrayCommand.TogglePet("a1", Hide: false), isChecked: false),
        ]);

        Assert.Equal(expected, TrayMenu.Build(State(pets: [Ada with { Hidden = true }]), language));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryPetHiddenOnItsOwnListsThemAllUnchecked(AppLanguage language)
    {
        var t = For(language);
        var menu = TrayMenu.Build(State(pets: [Ada with { Hidden = true }, Rex with { Hidden = true }]), language);

        var pets = menu.Where(item => item.Command is TrayCommand.TogglePet).ToList();
        Assert.Equal(
            [
                Item("Ada", new TrayCommand.TogglePet("a1", Hide: false), isChecked: false),
                Item("Rex", new TrayCommand.TogglePet("b2", Hide: false), isChecked: false),
            ],
            pets);
        Assert.Contains(Item(t.HideAll, TrayCommand.ToggleHidden.Instance), menu);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void HiddenPetsOfferTheWayBack(AppLanguage language)
    {
        var t = For(language);

        var one = TrayMenu.Build(State(hidden: true), language);
        var two = TrayMenu.Build(State(pets: [Ada, Rex], hidden: true), language);

        Assert.Contains(Item(t.ShowPet, TrayCommand.ToggleHidden.Instance), one);
        Assert.DoesNotContain(one, item => item.Text == t.HidePet);
        Assert.Contains(Item(t.ShowAll, TrayCommand.ToggleHidden.Instance), two);
        Assert.DoesNotContain(two, item => item.Text == t.HideAll);
    }

    /// <summary>StatusMenu.swift:67-73 and 92-96: an unreadable library still gives a full menu with Import and the
    /// hide item, and a disabled notice right after the hide item.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void AnUnreadableLibrarySaysSoAndKeepsTheMenu(AppLanguage language)
    {
        var t = For(language);
        var expected = OnePetMenu(t);
        var hide = expected.FindIndex(item => item.Text == t.HidePet);
        expected.Insert(hide + 1, Notice(t.Unreadable));

        Assert.Equal(expected, TrayMenu.Build(Unreadable(), language));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void AnEmptyLibraryGivesTheOnePetMenuWithoutANotice(AppLanguage language)
    {
        Assert.Equal(OnePetMenu(For(language)), TrayMenu.Build(State(pets: []), language));
    }

    /// <summary>StatusMenu.swift:76-79 and 99-104.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void ARunningTourPutsSkipTourFirstAndDisablesShowTour(AppLanguage language)
    {
        var t = For(language);
        var features = new TrayMenuFeatures(ImportWindow: true, Tour: true);
        var expected = OnePetMenu(t);
        expected[0] = Item(t.Import, TrayCommand.OpenImport.Instance);
        expected[expected.FindIndex(item => item.Text == t.ShowTour)] = Item(t.ShowTour, TrayCommand.ShowTour.Instance, enabled: false);
        expected.InsertRange(0, [Item(t.SkipTour, TrayCommand.SkipTour.Instance), Separator]);

        Assert.Equal(expected, TrayMenu.Build(State(tourRunning: true, features: features), language));
    }

    [Fact]
    public void ShowTourAndImportAreEnabledOnceTheirWindowsExist()
    {
        var menu = TrayMenu.Build(State(features: new TrayMenuFeatures(ImportWindow: true, Tour: true)), AppLanguage.English);

        Assert.Equal(Item("Import Sprite Sheet…", TrayCommand.OpenImport.Instance), menu[0]);
        Assert.Contains(Item("Show Tour", TrayCommand.ShowTour.Instance), menu);
        Assert.DoesNotContain(menu, item => item.Command is TrayCommand.SkipTour);
    }

    [Fact]
    public void WithoutTheTourFeatureSkipTourIsShownDisabledWhileATourRuns()
    {
        var menu = TrayMenu.Build(State(tourRunning: true), AppLanguage.English);

        Assert.Equal(Item("Skip Tour", TrayCommand.SkipTour.Instance, enabled: false), menu[0]);
        Assert.Equal(Separator, menu[1]);
    }

    [Theory]
    [InlineData(StartState.On, true, true, false)]
    [InlineData(StartState.Off, false, true, true)]
    [InlineData(StartState.Unavailable, false, false, true)]
    // Review p6 M1: on and held on by policy: checked, and greyed because the app cannot turn it off.
    [InlineData(StartState.Locked, true, false, false)]
    public void StartWithWindowsShowsItsStateAndCarriesTheOppositeOfIt(StartState state, bool isChecked, bool enabled,
                                                                        bool turnsOn)
    {
        var menu = TrayMenu.Build(State(start: state), AppLanguage.English);

        Assert.Contains(Item("Start with Windows", new TrayCommand.SetStartWithWindows(turnsOn), enabled, isChecked), menu);
    }

    /// <summary>StatusMenu.swift:112-145: checks from the default pet's imported actions, an explicit full-prompt
    /// item after each action instead of the Option alternate, a separator after the Walk pair, no hint line.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void CopyPromptChecksTheImportedActionsAndListsTheFullPrompts(AppLanguage language)
    {
        var t = For(language);
        var imported = new HashSet<PetAction> { PetAction.Walk, PetAction.Sleep, PetAction.Petted };

        var menu = TrayMenu.Build(State(actions: imported), language);

        var prompts = menu.Single(item => item.Text == t.CopyPrompt);
        Assert.Equal(PromptMenu(t, imported), prompts);
        Assert.Equal(2 + 8 * 2 + 1, prompts.Children.Count);
        Assert.Equal(PetAction.GridOrder.Select(action => imported.Contains(action)),
            prompts.Children.Where(item => item.Command is TrayCommand.CopyPrompt { Action: not null, Full: false })
                .Select(item => item.Checked == true));
        Assert.DoesNotContain(prompts.Children, item => !item.IsSeparator && item.Command is null);
    }

    [Fact]
    public void ChecksFollowTheSettings()
    {
        var menu = TrayMenu.Build(State(size: PetSize.Large, bubbles: false, language: AppLanguage.Turkish), AppLanguage.English);

        Assert.Contains(SizeMenu(English, PetSize.Large), menu);
        Assert.Contains(Item("Speech Bubbles", TrayCommand.ToggleSpeechBubbles.Instance, isChecked: false), menu);
        Assert.Contains(LanguageMenu(English, AppLanguage.Turkish), menu);
    }

    /// <summary>The check is on the stored choice; "System" is translated into the language in force, the two
    /// languages are named in themselves.</summary>
    [Fact]
    public void TheLanguageMenuNamesEachLanguageInItself()
    {
        var turkish = TrayMenu.Build(State(language: AppLanguage.System), AppLanguage.Turkish);
        Assert.Contains(LanguageMenu(Turkish, AppLanguage.System), turkish);
    }

    /// <summary>Names are titles as typed: no format string, no access key, no trimming.</summary>
    [Fact]
    public void PetNamesAreShownVerbatim()
    {
        const string name = "_Fındık & %d {0} İı";
        var menu = TrayMenu.Build(State(pets: [Ada, new PetRecord("c3", name, Hidden: false)]), AppLanguage.English);

        Assert.Contains(menu, item => item.Text == name && item.Command is TrayCommand.TogglePet { Id: "c3" });
    }

    [Fact]
    public void ATurkishProcessCultureDoesNotChangeAnyText()
    {
        var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            CultureInfo.CurrentUICulture = new CultureInfo("tr-TR");
            Assert.Equal(OnePetMenu(English), TrayMenu.Build(State(), AppLanguage.English));
            Assert.Equal(OnePetMenu(Turkish), TrayMenu.Build(State(), AppLanguage.Turkish));
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = saved;
        }
    }

    [Fact]
    public void TheLanguageMustBeResolved()
    {
        Assert.Throws<ArgumentException>(() => TrayMenu.Build(State(), AppLanguage.System));
    }

    [Fact]
    public void MenusCompareByValue()
    {
        Assert.Equal(TrayMenu.Build(State(), AppLanguage.English), TrayMenu.Build(State(), AppLanguage.English));
        Assert.NotEqual(TrayMenu.Build(State(), AppLanguage.English), TrayMenu.Build(State(bubbles: false), AppLanguage.English));
        var copy = Submenu("x", [Item("a", TrayCommand.Quit.Instance)]);
        Assert.Equal(copy, Submenu("x", [Item("a", TrayCommand.Quit.Instance)]));
        Assert.Equal(copy.GetHashCode(), Submenu("x", [Item("a", TrayCommand.Quit.Instance)]).GetHashCode());
        Assert.NotEqual(copy, Submenu("x", [Item("a", TrayCommand.Quit.Instance, enabled: false)]));
    }

    [Fact]
    public void TheStateIsTakenFromTheSettings()
    {
        using var root = new TempDirectory("miploo-tray-settings");
        Directory.CreateDirectory(root.Path);
        File.WriteAllText(Path.Combine(root.Path, "settings.json"),
            "{ \"petSize\": \"small\", \"isHidden\": true, \"speechBubbles\": false, \"language\": \"en\" }");
        var settings = SettingsStore.Open(root.Path, new LaunchOptions(Size: PetSize.Large), _ => { });

        var state = TrayMenuState.From(settings, new TrayMenuPets.Readable([Ada]), new HashSet<PetAction>(),
            StartState.On, tourRunning: false, TrayMenuFeatures.None);

        Assert.Equal(PetSize.Large, state.PetSize);
        Assert.True(state.IsHidden);
        Assert.False(state.SpeechBubbles);
        Assert.Equal(AppLanguage.English, state.Language);
        Assert.Equal(StartState.On, state.StartWithWindows);
    }

    [Fact]
    public void RenderShowsTheMenuAsText()
    {
        var text = TrayMenu.Render(TrayMenu.Build(State(pets: [Ada, Rex with { Hidden = true }]), AppLanguage.English));

        Assert.Contains("Copy Prompt >", text, StringComparison.Ordinal);
        Assert.Contains("\n    [ ] Walk (Full Prompt)\n", text, StringComparison.Ordinal);
        Assert.Contains("[ ] Rex", text, StringComparison.Ordinal);
        Assert.Contains("(disabled) Pets", text, StringComparison.Ordinal);
        Assert.Contains("---", text, StringComparison.Ordinal);
    }
}

/// <summary>Which actions the default pet has imported: read from the first pet in the index, hidden or not
/// (Swift <c>pets.first</c>, StatusMenu.swift:74 and <c>defaultPet</c>, PetLibrary.swift:105-107); anything that
/// cannot be read counts as nothing imported (StatusMenu.swift:309-313).</summary>
public sealed class TrayMenuDefaultPetTests : IDisposable
{
    private readonly TestLibrary _library = new("miploo-tray-default");

    public void Dispose() => _library.Dispose();

    private static IReadOnlyList<RgbaImage> Frames() =>
        Enumerable.Range(0, 6).Select(_ => TestFrames.Canvas(16, 16, new PixelRect(4, 4, 8, 8))).ToList();

    private string AddPet(params PetAction[] actions) =>
        _library.AddPet(store =>
        {
            foreach (var action in actions)
            {
                TestFrames.Save(store, action, Frames());
            }
        });

    private IReadOnlySet<PetAction> Read() =>
        TrayMenuState.ReadDefaultPetActions(_library.Library, new TrayMenuPets.Readable(_library.Library.Pets()));

    [Fact]
    public void TheFirstPetsActionsAreRead()
    {
        AddPet(PetAction.Walk, PetAction.Sleep);
        AddPet(PetAction.Walk, PetAction.Run, PetAction.Fall);

        Assert.Equal(new HashSet<PetAction> { PetAction.Walk, PetAction.Sleep }, Read());
    }

    [Fact]
    public void AHiddenFirstPetIsStillTheDefault()
    {
        var first = AddPet(PetAction.Walk, PetAction.Idle);
        AddPet(PetAction.Walk);
        _library.Library.SetHidden(true, first);

        Assert.Equal(new HashSet<PetAction> { PetAction.Walk, PetAction.Idle }, Read());
    }

    [Fact]
    public void NoPetOrAnUnreadableListMeansNothingImported()
    {
        Assert.Empty(Read());
        Assert.Empty(TrayMenuState.ReadDefaultPetActions(_library.Library, TrayMenuPets.Unreadable.Instance));
    }

    [Fact]
    public void ACorruptManifestMeansNothingImported()
    {
        var id = AddPet(PetAction.Walk);
        File.WriteAllText(Path.Combine(_library.FolderOf(id), "pet.json"), "{ broken");

        Assert.Empty(Read());
    }

    [Fact]
    public void AnUnknownActionKeyIsSkipped()
    {
        var id = AddPet(PetAction.Walk);
        var path = Path.Combine(_library.FolderOf(id), "pet.json");
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        json["actions"]!.AsObject()["dance"] = json["actions"]!["walk"]!.DeepClone();
        File.WriteAllText(path, json.ToJsonString());

        Assert.Equal(new HashSet<PetAction> { PetAction.Walk }, Read());
    }
}

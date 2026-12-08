using System.Text.Json.Nodes;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;
using Miploo.Core.Tests;
using PixelRect = Avalonia.PixelRect;
using ScreenPixelPoint = Avalonia.PixelPoint;

namespace Miploo.App.Tests;

/// <summary>Part 4 Task 3: the library followed live (Swift <c>PetCoordinator.reload</c>, PetCoordinator.swift:92-143,
/// <c>PetController.reloadIfChanged</c>/<c>reload</c>, PetController.swift:93-128; inventory 4.14), through the real
/// coordinator, controllers, speech, encounters and presence, a real library in a temp folder, fake windows, a fake UI
/// thread, a scripted background queue, a seeded <see cref="SplitMix64"/> and scripted time. The watcher itself is
/// tested on its own (LibraryWatcherTests); here a change is announced as its callback would.</summary>
public sealed class LiveLibraryTests : IDisposable
{
    private readonly TestLibrary _library = new("miploo-live-library");
    private readonly TempDirectory _settingsRoot = new("miploo-live-library-settings");
    private readonly FakePlatform _platform = new();
    private readonly ManualTickSource _ticks = new();
    private readonly FakePetWindows _windows = new();
    private readonly FakeBubbleWindows _bubbleWindows = new();
    private readonly FakeScreens _screens = new();
    private readonly FakeUiThread _ui = new();
    private readonly FakeBackground _background = new();
    private readonly BubbleResources _bubbles = SpeechBubbles.Bundled();
    private readonly TempDirectory _logRoot = new("miploo-live-library-log");
    private readonly AppLog _log = new();
    private readonly FakeWallClock _wall = new(new DateTime(2026, 12, 8, 15, 0, 0));
    private readonly List<string> _ids = [];
    private PetCoordinator? _coordinator;
    private SettingsStore? _settings;

    public LiveLibraryTests()
    {
        _log.Start(_logRoot.Path);
        Directory.CreateDirectory(_settingsRoot.Path);
        _screens.Primary = new ScreenSpace(new PixelRect(0, 0, 1920, 1040), 1.25);
    }

    public void Dispose()
    {
        _coordinator?.Stop();
        _settings?.Dispose();
        _bubbles.Dispose();
        _library.Dispose();
        _settingsRoot.Dispose();
        _logRoot.Dispose();
    }

    private PetCoordinator Coordinator => _coordinator ?? throw new InvalidOperationException("Not started.");

    private SettingsStore Settings => _settings ?? throw new InvalidOperationException("Not started.");

    private PetLibrary Library => _library.Library;

    private double Now => _platform.Clock.Seconds;

    private string Log => CoordinatorProbe.Log(_logRoot.Path);

    private int LogCount(string text) => CoordinatorProbe.Count(Log, text);

    private bool FloorIsFree() => CoordinatorProbe.FloorIsFree(Coordinator);

    private IEnumerable<string> ShownIds => Coordinator.Controllers.Select(controller => controller.Pet.Id);

    private PetController Pet(string id) => Coordinator.Controllers.Single(controller => controller.Pet.Id == id);

    /// <summary>The open (not closed) window of pet <paramref name="id"/>.</summary>
    private FakePetWindow WindowOf(string id) =>
        _windows.Created.Single(window => !window.Closed && window.Controller.Pet.Id == id);

    private PetCoordinator Start(int count, string? demoSpeech = null, bool meet = false, int[]? hiddenOnTheirOwn = null)
    {
        for (var index = 0; index < count; index++)
        {
            _ids.Add(AddPet($"Pet {index + 1}"));
        }
        foreach (var number in hiddenOnTheirOwn ?? [])
        {
            Library.SetHidden(true, _ids[number - 1]);
        }
        _settings = new SettingsStore(Path.Combine(_settingsRoot.Path, "settings.json"), new LaunchOptions(),
            line => _log.Write(line));
        var seeds = 11UL;
        var speech = new SpeechWiring(_bubbleWindows, _bubbles, () => Settings.SpeechBubbles, () => "en", demoSpeech);
        _coordinator = new PetCoordinator(Library, _platform, PetSize.Medium, _ticks, _windows, _screens, _log,
            () => new SplitMix64(seeds++), speech, new EncounterWiring(new SplitMix64(303), meet),
            new PresenceWiring(_wall));
        _coordinator.Follow(_settings, _ui);
        _coordinator.Start(_coordinator.LoadShown());
        _coordinator.FollowLibrary(_ui, _background.Enqueue);
        return _coordinator;
    }

    private string AddPet(string name)
    {
        var record = Library.AddPet(name);
        Library.Writing(record.Id, store =>
        {
            TestFrames.Save(store, PetAction.Walk, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
            TestFrames.Save(store, PetAction.Idle, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
        });
        return record.Id;
    }

    private static RgbaImage Frame(int x, int y, int width, int height) =>
        TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(x, y, width, height));

    /// <summary>Rewrites pet <paramref name="id"/>'s <c>pet.json</c> (a new action), as an import would.</summary>
    private void Rewrite(string id) =>
        Library.Writing(id, store => TestFrames.Save(store, PetAction.Sleep, [Frame(4, 6, 12, 8), Frame(4, 6, 12, 8)]));

    /// <summary>The watcher's callback, then everything it set going: the post to the UI thread, the read in the
    /// background, the apply on the UI thread (and any reload asked for meanwhile).</summary>
    private void Changed()
    {
        Coordinator.RequestReload();
        Settle();
    }

    private void Settle()
    {
        for (var round = 0; _ui.Pending > 0 || _background.Pending > 0; round++)
        {
            Assert.True(round < 20, "The reload never settled.");
            _ui.RunPending();
            _background.RunPending();
        }
    }

    /// <summary>One 30 Hz tick; the timer stops while no pet runs (as the Mac's ticker with no owner).</summary>
    private void Tick(double step = 1.0 / 30)
    {
        _platform.Clock.Seconds += step;
        if (_ticks.IsRunning)
        {
            _ticks.Fire();
        }
    }

    private void Run(double seconds)
    {
        var ticks = (int)Math.Round(seconds * 30);
        for (var index = 0; index < ticks; index++)
        {
            Tick();
        }
    }

    private void TickUntil(Func<bool> done, double limit = 3, string what = "The condition never held.")
    {
        for (var tick = 0; !done(); tick++)
        {
            Assert.True(tick < limit * 30, what);
            Tick();
        }
    }

    private (BehaviorSnapshot Snapshot, PetFrame Frame)[] StatesOf(IEnumerable<string> ids) =>
        ids.Select(id => (Pet(id).Snapshot, Pet(id).Frame)).ToArray();

    private void Grab(PetController held)
    {
        var grab = _screens.Primary!.ToPixels(new PointD(held.HitRect.MidX, held.HitRect.MidY));
        _platform.Pointer.Position = grab;
        _platform.Pointer.AnyButtonDown = true;
        held.PointerPressed(grab);
        held.PointerMoved(new ScreenPixelPoint(grab.X + 40, grab.Y - 200));
        Assert.True(held.IsDragging);
        Tick();
    }

    private string IndexPath => Path.Combine(Library.Root, "pets.json");

    /// <summary>Edits <c>pets.json</c> by hand: <paramref name="edit"/> gets the index's JSON.</summary>
    private void EditIndex(Action<JsonObject> edit)
    {
        var json = JsonNode.Parse(File.ReadAllText(IndexPath))!.AsObject();
        edit(json);
        File.WriteAllText(IndexPath, json.ToJsonString());
    }

    private static JsonArray PetsArray(JsonObject index) =>
        index.Select(property => property.Value).OfType<JsonArray>().Single();

    /// <summary>Moves pet <paramref name="id"/>'s folder out of the library (Explorer's Delete: the Recycle Bin).
    /// </summary>
    private string MoveFolderAside(string id)
    {
        var aside = Path.Combine(_settingsRoot.Path, $"aside-{id}");
        Directory.Move(_library.FolderOf(id), aside);
        return aside;
    }

    // Unchanged pets are untouched (Swift reloadIfChanged, PetController.swift:93-96: another pet's change leaves
    // this pet as it is)

    [Fact]
    public void AReloadWithNothingChangedTouchesNoPet()
    {
        Start(3, demoSpeech: "Hello!");
        TickUntil(() => Coordinator.Speeches.Any(speech => speech.Session is not null));
        var controllers = Coordinator.Controllers.ToArray();
        var states = StatesOf(_ids);
        var line = Coordinator.Speeches.Single(speech => speech.Session is not null).Session;
        var applies = _windows.Created.Select(window => window.Applied.Count).ToArray();

        Changed();

        Assert.Equal(controllers, Coordinator.Controllers);
        Assert.Equal(states, StatesOf(_ids));
        Assert.Equal(line, Coordinator.Speeches.Single(speech => speech.Session is not null).Session);
        Assert.Equal(3, _windows.Created.Count);
        Assert.All(_windows.Created, window => Assert.False(window.Closed));
        Assert.Equal(applies, _windows.Created.Select(window => window.Applied.Count));
    }

    [Fact]
    public void AnotherPetsChangeLeavesThisPetsPositionActionSpeechAndTimers()
    {
        Start(3, demoSpeech: "Hello!");
        TickUntil(() => Coordinator.Speeches.Any(speech => speech.Session is not null));
        var speaker = Coordinator.Speeches.Single(speech => speech.Session is not null).Label;
        var other = _ids.First(id => id != speaker);
        var changed = _ids.Last(id => id != speaker);
        var kept = new[] { speaker, other };
        var states = StatesOf(kept);
        var controllers = kept.Select(Pet).ToArray();
        var rules = kept.Select(id => Coordinator.Speeches.Single(speech => speech.Label == id).Rules).ToArray();
        var line = Coordinator.Speeches.Single(speech => speech.Label == speaker).Session;

        Rewrite(changed);
        Changed();

        Assert.Equal(controllers, kept.Select(Pet));
        Assert.Equal(states, StatesOf(kept));
        Assert.Equal(rules, kept.Select(id => Coordinator.Speeches.Single(speech => speech.Label == id).Rules));
        Assert.Equal(line, Coordinator.Speeches.Single(speech => speech.Label == speaker).Session);
        Assert.All(kept, id => Assert.False(_windows.Created.Single(window => window.Controller.Pet.Id == id).Closed));
    }

    // A changed pet (pet.json fingerprint) is loaded again in place (Swift reload, PetController.swift:100-128)

    /// <summary>p4-2 review M-8: pet.json rewritten → loaded again, through the real path (fingerprints taken by the
    /// coordinator).</summary>
    [Fact]
    public void ARewrittenPetJsonLoadsThePetAgainWhereItStands()
    {
        Start(3);
        Run(3);
        var id = _ids[1];
        var old = Pet(id);
        var oldWindow = WindowOf(id);
        var x = old.Snapshot.X;
        var rules = Coordinator.Speeches[1].Rules;
        Assert.False(old.Pet.Actions.ContainsKey(PetAction.Sleep));

        Rewrite(id);
        Changed();

        var fresh = Pet(id);
        Assert.NotSame(old, fresh);
        Assert.True(fresh.Pet.Actions.ContainsKey(PetAction.Sleep));
        Assert.Equal(x, fresh.Snapshot.X);
        Assert.Equal(_ids, ShownIds);
        Assert.True(oldWindow.Closed);
        Assert.True(WindowOf(id).Visible);
        // Swift keeps speechRules on the controller across reload: the timers go on.
        Assert.Same(rules, Coordinator.Speeches[1].Rules);
        Assert.Contains($"library: pet {id} changed; loaded again", Log);
        // The others: untouched.
        Assert.Equal(2, _windows.Created.Count(window => window.Visible && window.Controller.Pet.Id != id));
    }

    [Fact]
    public void ARewrittenPetThatLostItsWalkStopsAndComesBackWhenFixed()
    {
        Start(2);
        Run(2);
        var id = _ids[0];
        var x = Pet(id).Snapshot.X;

        Library.Writing(id, store => store.RemoveAction(PetAction.Walk));
        Changed();

        Assert.Equal([_ids[1]], ShownIds);
        Assert.Contains($"pet {id}: not shown, it has no usable walk", Log);
        Changed();
        Assert.Single(Coordinator.Controllers);

        Library.Writing(id, store => TestFrames.Save(store, PetAction.Walk, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]));
        Changed();

        Assert.Equal(_ids, ShownIds);
        Assert.Equal(x, Pet(id).Snapshot.X);
    }

    [Fact]
    public void AChangedPetIsNotDecodedAgainWhenNothingElseChanged()
    {
        Start(2);
        Run(1);
        Rewrite(_ids[0]);
        Changed();
        var controller = Pet(_ids[0]);

        Changed();

        Assert.Same(controller, Pet(_ids[0]));
        Assert.Equal(1, LogCount($"library: pet {_ids[0]} changed"));
    }

    [Fact]
    public void AChangedPetMidDragIsReleasedCleanly()
    {
        Start(2);
        Run(2);
        var id = _ids[0];
        var held = Pet(id);
        var window = WindowOf(id);
        Grab(held);
        window.HeldPointer = Avalonia.Input.PointerType.Mouse;

        Rewrite(id);
        Changed();

        Assert.False(held.IsDragging);
        Assert.False(held.IsPressed);
        Assert.True(window.Closed);
        Assert.False(Pet(id).IsDragging);
        _platform.Pointer.AnyButtonDown = false;
        Run(2);
        Assert.Equal(2, Coordinator.Controllers.Count);
        Assert.Equal(0, Pet(id).Snapshot.Height, 3);
    }

    // Added pets appear as at launch (Swift :123-141)

    [Fact]
    public void AnAddedPetAppearsAwayFromThePetsOnScreen()
    {
        Start(2);
        Run(2);
        var states = StatesOf(_ids);

        var added = AddPet("Cem");
        Changed();

        Assert.Equal([.. _ids, added], ShownIds);
        var window = WindowOf(added);
        Assert.True(window.Visible);
        var visible = _screens.Primary!.VisibleFrame;
        var expected = SpawnLayout.Positions(1, states.Select(state => state.Snapshot.X), visible.MinX, visible.MaxX);
        Assert.Equal(expected[0], Pet(added).Snapshot.X);
        Assert.Contains($"pet started: id={added}", Log);
        Assert.Equal(states, StatesOf(_ids));
    }

    [Fact]
    public void AnAddedPetDoesNotRepeatTheLaunchDemoLine()
    {
        Start(1, demoSpeech: "Hello!");
        Run(SpeechSession.MaximumLife + 2);
        var added = AddPet("Cem");
        Changed();

        Run(3);

        Assert.Null(Coordinator.Speeches.Single(speech => speech.Label == added).Session);
    }

    [Fact]
    public void APetAddedWhileTheUserHidesThePetsStartsHidden()
    {
        Start(2);
        Run(1);
        Settings.IsHidden = true;

        var added = AddPet("Cem");
        Changed();

        Assert.Equal(3, Coordinator.Controllers.Count);
        Assert.Equal(0, WindowOf(added).Shows);
        Run(2);
        Assert.Equal(0, WindowOf(added).Shows);

        Settings.IsHidden = false;
        Assert.All(_windows.Created, window => Assert.True(window.Visible));
    }

    [Fact]
    public void APetAddedWhileCoveredStartsHiddenAndShowsWhenTheCoverEnds()
    {
        Start(2);
        Run(1);
        _platform.Watch.Value = FullScreenCover.NotificationState;
        Run(1.5);
        Assert.True(Coordinator.PetsHidden);

        var added = AddPet("Cem");
        Changed();

        Assert.Equal(0, WindowOf(added).Shows);
        _platform.Watch.Value = FullScreenCover.None;
        Run(3);
        Assert.All(_windows.Created, window => Assert.True(window.Visible));
    }

    // Removed pets close through the close path (Swift stopControllers, :253-262)

    [Fact]
    public void ARemovedPetClosesAndTheOthersGoOn()
    {
        Start(3);
        Run(2);
        var removed = _ids[1];
        var window = WindowOf(removed);
        var kept = new[] { _ids[0], _ids[2] };
        var states = StatesOf(kept);

        Library.Remove(removed);
        Changed();

        Assert.True(window.Closed);
        Assert.Equal(kept, ShownIds);
        Assert.Equal(states, StatesOf(kept));
        Assert.Contains($"library: pet {removed} removed", Log);
        Run(1);
        Assert.Equal(2, Coordinator.Controllers.Count);
    }

    [Fact]
    public void APetRemovedWhileDraggedIsReleasedCleanly()
    {
        Start(2);
        Run(2);
        var held = Pet(_ids[0]);
        var window = WindowOf(_ids[0]);
        Grab(held);

        Library.Remove(_ids[0]);
        Changed();

        Assert.False(held.IsDragging);
        Assert.False(held.IsPressed);
        Assert.True(window.Closed);
        Run(1);
        Assert.Equal([_ids[1]], ShownIds);
    }

    [Fact]
    public void APetRemovedWhileSpeakingEndsItsLineAndFreesTheFloor()
    {
        Start(2, demoSpeech: "Hello!");
        TickUntil(() => Coordinator.Speeches.Any(speech => speech.Session is not null));
        var speaker = Coordinator.Speeches.Single(speech => speech.Session is not null).Label;
        var bubble = _bubbleWindows.Created.Single(window => window.Label == speaker);

        Library.Remove(speaker);
        Changed();

        Assert.True(bubble.Closed);
        Assert.True(FloorIsFree());
        Assert.DoesNotContain(speaker, ShownIds);
    }

    [Fact]
    public void APetRemovedWhileGreetingEndsTheGreetingAtOnceAndReleasesTheOther()
    {
        Start(2, meet: true);
        TickUntil(() => Coordinator.Encounters!.Session is not null, limit: 30, what: "No encounter.");
        var session = Coordinator.Encounters!.Session!;
        var other = Pet(session.Right);

        Library.Remove(session.Left);
        Changed();

        Assert.Null(Coordinator.Encounters.Session);
        Run(EncounterSession.SettleLimit);
        Assert.Null(other.Snapshot.Encounter);
        Assert.True(FloorIsFree());
    }

    /// <summary>The pet chosen to welcome, removed while the welcome waits for the floor: no other pet says it.
    /// </summary>
    [Fact]
    public void APetRemovedWhileItWaitsToWelcomeLeavesNoWelcomeBehind()
    {
        Start(2);
        Run(2);
        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);
        // Someone else holds the floor, so the welcome waits.
        Assert.True(Coordinator.Floor.Arbiter.Claim("probe", Coordinator.PetTime, Coordinator.PetTime + 3));
        _platform.Idle.Seconds = 0;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        var welcomer = System.Text.RegularExpressions.Regex.Match(Log, "the user is back; welcome by (\\S+)").Groups[1].Value;
        Assert.Contains(welcomer, _ids);

        Library.Remove(welcomer);
        Changed();
        Coordinator.Floor.Arbiter.Release("probe");

        for (var tick = 0; tick < (EncounterSession.FloorWait + 1) * 30; tick++)
        {
            Tick();
            Assert.DoesNotContain(Coordinator.Speeches, speech => speech.Session?.Event == SpeechEvent.WelcomedBack);
        }
        Assert.DoesNotContain(welcomer, ShownIds);
    }

    [Fact]
    public void RemovingEveryPetLeavesTheAppRunningWithNone()
    {
        Start(3);
        Run(1);

        foreach (var id in _ids)
        {
            Library.Remove(id);
        }
        Changed();

        Assert.Empty(Coordinator.Controllers);
        Assert.All(_windows.Created, window => Assert.True(window.Closed));
        Assert.False(_ticks.IsRunning);
        Run(2);
        var added = AddPet("Cem");
        Changed();
        Assert.Equal([added], ShownIds);
        Assert.True(WindowOf(added).Visible);
    }

    /// <summary>Swift :111-112: every existing pet keeps its cooldowns, shown or not; a removed pet's are forgotten.
    /// </summary>
    [Fact]
    public void ARemovedPetsEncounterCooldownsAreForgottenAndTheOthersKept()
    {
        Start(3, hiddenOnTheirOwn: [3]);
        Run(1);
        var rules = Coordinator.Encounters!.Rules;
        var now = Coordinator.PetTime;
        rules.Record(_ids[0], _ids[1], now);
        rules.Record(_ids[2], "stranger", now);
        EncounterCandidate Candidate(string id, double x) => new(id, x, x + 10, true);

        Library.Remove(_ids[1]);
        Changed();

        Assert.NotNull(rules.Pair([Candidate(_ids[1], 0), Candidate("new", 20)], now + 1, false));
        Assert.Null(rules.Pair([Candidate(_ids[0], 0), Candidate("new", 20)], now + 1, false));
        // Hidden on its own still exists: kept.
        Assert.Null(rules.Pair([Candidate(_ids[2], 0), Candidate("new", 20)], now + 1, false));
    }

    // A pet folder deleted, restored, or renamed by hand (Explorer; the index stays as it was, each pet checks its own
    // folder, Swift :118-121)

    [Fact]
    public void AFolderDeletedAndRestoredInExplorerComesBackWhereItWas()
    {
        Start(2);
        Run(2);
        var id = _ids[0];
        var window = WindowOf(id);
        var x = Pet(id).Snapshot.X;
        var other = Pet(_ids[1]);

        var aside = MoveFolderAside(id);
        Changed();

        Assert.True(window.Closed);
        Assert.Equal([_ids[1]], ShownIds);
        Assert.Same(other, Pet(_ids[1]));
        Run(3);

        Directory.Move(aside, _library.FolderOf(id));
        Changed();

        Assert.Equal(_ids, ShownIds);
        Assert.Equal(x, Pet(id).Snapshot.X);
        Assert.True(WindowOf(id).Visible);
        Assert.Same(other, Pet(_ids[1]));
    }

    [Fact]
    public void AFolderRenamedByHandIsTheSamePetUnderAnotherId()
    {
        Start(2);
        Run(2);
        var id = _ids[0];
        var window = WindowOf(id);
        var other = Pet(_ids[1]);

        Directory.Move(_library.FolderOf(id), Path.Combine(Library.Root, "pets", "renamed-by-hand"));
        Changed();

        Assert.True(window.Closed);
        Assert.Equal(2, Coordinator.Controllers.Count);
        Assert.Contains("renamed-by-hand", ShownIds);
        Assert.Same(other, Pet(_ids[1]));
        Assert.True(WindowOf("renamed-by-hand").Visible);
    }

    [Fact]
    public void ARenamedPetSpeaksWithItsNewNameAndIsNotTouched()
    {
        Start(2);
        Run(1);
        var controller = Pet(_ids[0]);

        Library.Rename(_ids[0], "Zeynep");
        Changed();

        Assert.Equal("Zeynep", Coordinator.Names[_ids[0]]);
        Assert.Same(controller, Pet(_ids[0]));
        Assert.False(WindowOf(_ids[0]).Closed);
    }

    // A pet hidden or shown on its own (pets.json `hidden`, Swift isShown, :114-117)

    [Fact]
    public void APetHiddenOnItsOwnClosesAndComesBackWhereItWas()
    {
        Start(3);
        Run(2);
        var id = _ids[1];
        var window = WindowOf(id);
        var x = Pet(id).Snapshot.X;
        var kept = new[] { _ids[0], _ids[2] };
        var states = StatesOf(kept);

        Library.SetHidden(true, id);
        Changed();

        Assert.True(window.Closed);
        Assert.Equal(kept, ShownIds);
        Assert.Equal(states, StatesOf(kept));
        Assert.Contains($"library: pet {id} hidden on its own", Log);

        Library.SetHidden(false, id);
        Changed();

        Assert.Equal(_ids, ShownIds);
        Assert.Equal(x, Pet(id).Snapshot.X);
        Assert.True(WindowOf(id).Visible);
    }

    [Fact]
    public void APetShownOnItsOwnWhileTheUserHidesThePetsStaysHiddenUntilShowPets()
    {
        Start(2, hiddenOnTheirOwn: [2]);
        Run(1);
        Settings.IsHidden = true;

        Library.SetHidden(false, _ids[1]);
        Changed();

        Assert.Equal(_ids, ShownIds);
        Assert.All(_windows.Created, window => Assert.False(window.Visible));
        Settings.IsHidden = false;
        Assert.All(_windows.Created, window => Assert.True(window.Visible));
    }

    [Fact]
    public void APetHiddenOnItsOwnWhileCoveredStaysClosedWhenTheCoverEnds()
    {
        Start(2);
        Run(1);
        _platform.Watch.Value = FullScreenCover.NotificationState;
        Run(1.5);

        Library.SetHidden(true, _ids[0]);
        Changed();
        _platform.Watch.Value = FullScreenCover.None;
        Run(3);

        Assert.Equal([_ids[1]], ShownIds);
        Assert.True(WindowOf(_ids[1]).Visible);
        Assert.True(_windows.Created.Single(window => window.Controller.Pet.Id == _ids[0]).Closed);
    }

    // Order follows the library

    [Fact]
    public void TheOrderFollowsTheLibrary()
    {
        Start(3);
        Run(1);
        var controllers = Coordinator.Controllers.ToArray();

        EditIndex(index =>
        {
            var pets = PetsArray(index);
            var reversed = pets.Reverse().Select(node => node!.DeepClone()).ToArray();
            pets.Clear();
            foreach (var node in reversed)
            {
                pets.Add(node);
            }
        });
        Changed();

        Assert.Equal(_ids.AsEnumerable().Reverse(), ShownIds);
        Assert.Equal(controllers.Reverse(), Coordinator.Controllers);
    }

    // An unreadable index keeps the pets shown and logs once (Windows rule; the Mac stops every pet, :100-104)

    [Fact]
    public void AnUnreadableIndexKeepsThePetsShownAndLogsOnce()
    {
        Start(2);
        Run(1);
        var controllers = Coordinator.Controllers.ToArray();
        var text = File.ReadAllText(IndexPath);

        EditIndex(index => index["version"] = 99);
        Changed();
        Changed();

        Assert.True(Coordinator.LibraryUnreadable);
        Assert.Equal(controllers, Coordinator.Controllers);
        Assert.All(_windows.Created, window => Assert.True(window.Visible));
        Assert.Equal(1, LogCount("library: could not be read"));

        File.WriteAllText(IndexPath, text);
        Changed();

        Assert.False(Coordinator.LibraryUnreadable);
        Assert.Equal(controllers, Coordinator.Controllers);
        Assert.Equal(1, LogCount("library: readable again"));
    }

    // Reloads coalesce; the read happens off the UI thread

    [Fact]
    public void ABurstOfRequestsIsOneReload()
    {
        Start(2);
        Run(1);

        for (var index = 0; index < 50; index++)
        {
            Coordinator.RequestReload();
        }

        Assert.Equal(1, _ui.Pending);
        _ui.RunPending();
        Assert.Equal(1, _background.Pending);
        Settle();
        Assert.Equal(1, _background.Ran);
    }

    [Fact]
    public void ARequestDuringAReadRunsOnceMoreAfterIt()
    {
        Start(2);
        Run(1);
        Coordinator.RequestReload();
        _ui.RunPending();
        Assert.Equal(1, _background.Pending);

        // Changes while the read is in progress: three requests, one more read.
        var added = AddPet("Cem");
        Coordinator.RequestReload();
        _ui.RunPending();
        Coordinator.RequestReload();
        _ui.RunPending();
        Assert.Equal(1, _background.Pending);

        Settle();

        Assert.Equal(2, _background.Ran);
        Assert.Contains(added, ShownIds);
    }

    [Fact]
    public void RequestsFromAnotherThreadArePostedToTheUiThread()
    {
        Start(1);
        Run(1);
        var added = AddPet("Cem");

        var thread = new Thread(() => Coordinator.RequestReload());
        thread.Start();
        thread.Join();

        Assert.Single(Coordinator.Controllers);
        Settle();
        Assert.Contains(added, ShownIds);
    }

    /// <summary>The pets are read and decoded in the background; the UI thread only starts them (as at launch).
    /// </summary>
    [Fact]
    public void PetsAreLoadedOffTheUiThread()
    {
        Start(1);
        Run(1);
        var added = AddPet("Cem");
        Coordinator.RequestReload();
        _ui.RunPending();
        var onUi = Environment.CurrentManagedThreadId;
        int? loadedOn = null;
        _background.Running = () => loadedOn = Environment.CurrentManagedThreadId;

        Assert.Single(Coordinator.Controllers);
        _background.RunPendingOnAnotherThread();

        Assert.NotEqual(onUi, loadedOn);
        Assert.Single(Coordinator.Controllers);
        _ui.RunPending();
        Assert.Contains(added, ShownIds);
    }

    [Fact]
    public void AReadFinishingAfterStopDoesNothing()
    {
        Start(1);
        Run(1);
        AddPet("Cem");
        Coordinator.RequestReload();
        _ui.RunPending();

        Coordinator.Stop();
        Settle();

        Assert.Single(_windows.Created);
        Coordinator.RequestReload();
        Settle();
        Assert.Single(_windows.Created);
    }

    // LibraryChanged: the tray's one signal (one watcher for the pets and the menu)

    [Fact]
    public void LibraryChangedIsRaisedOnTheUiThreadAfterTheReloadIsApplied()
    {
        Start(1);
        Run(1);
        var added = AddPet("Cem");
        var seen = new List<(int Thread, bool HasAdded)>();
        Coordinator.LibraryChanged += () =>
            seen.Add((Environment.CurrentManagedThreadId, Coordinator.Controllers.Any(c => c.Pet.Id == added)));

        Coordinator.RequestReload();
        _ui.RunPending();
        _background.RunPendingOnAnotherThread();
        Assert.Empty(seen);
        _ui.RunPending();

        Assert.Equal([(Environment.CurrentManagedThreadId, true)], seen);
    }

    [Fact]
    public void LibraryChangedIsRaisedOncePerReadAlsoWhenNothingChangedOrTheIndexIsUnreadable()
    {
        Start(1);
        Run(1);
        var count = 0;
        Coordinator.LibraryChanged += () => count++;

        for (var index = 0; index < 10; index++)
        {
            Coordinator.RequestReload();
        }
        Settle();
        Assert.Equal(1, count);

        EditIndex(index => index["version"] = 99);
        Changed();
        Assert.Equal(2, count);
        Assert.True(Coordinator.LibraryUnreadable);
    }

    [Fact]
    public void AListenerThatThrowsIsLoggedAndTheOthersStillHearIt()
    {
        Start(1);
        Run(1);
        var heard = 0;
        Coordinator.LibraryChanged += () => throw new InvalidOperationException("menu broke");
        Coordinator.LibraryChanged += () => heard++;

        Changed();

        Assert.Equal(1, heard);
        Assert.Equal(1, LogCount("library: a listener failed (InvalidOperationException: menu broke)"));
    }

    [Fact]
    public void LibraryChangedIsNotRaisedAfterStop()
    {
        Start(1);
        Run(1);
        var count = 0;
        Coordinator.LibraryChanged += () => count++;
        Coordinator.RequestReload();
        _ui.RunPending();

        Coordinator.Stop();
        Settle();

        Assert.Equal(0, count);
    }

    /// <summary>The background queue the coordinator reads the library with; the test runs it.</summary>
    private sealed class FakeBackground
    {
        private readonly Queue<Action> _work = new();

        public int Pending => _work.Count;

        public int Ran { get; private set; }

        /// <summary>Called as each job starts, on its thread.</summary>
        public Action? Running { get; set; }

        public void Enqueue(Action work) => _work.Enqueue(work);

        public void RunPending()
        {
            while (_work.TryDequeue(out var work))
            {
                Ran++;
                Running?.Invoke();
                work();
            }
        }

        public void RunPendingOnAnotherThread()
        {
            var thread = new Thread(RunPending);
            thread.Start();
            thread.Join();
        }
    }
}

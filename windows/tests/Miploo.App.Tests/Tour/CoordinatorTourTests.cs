using System.Text.Json.Nodes;
using Miploo.App.Bubbles;
using Miploo.App.Shell;
using Miploo.App.Shell.Tour;
using Miploo.Core;
using Miploo.Core.Tests;
using PixelRect = Avalonia.PixelRect;

namespace Miploo.App.Tests.Tour;

/// <summary>The coordinator's side of the tour (Swift PetCoordinator.swift:17-22, 57-60, 94, 145-164, 187 and
/// PetCoordinator+Encounters.swift:51-84): it steps the tour after every tick and every reload, keeps ticking for it,
/// keeps its guide out of the welcome and the encounters, and carries the guide's tour bubble.</summary>
public sealed class CoordinatorTourTests : IDisposable
{
    private readonly TestLibrary _library = new("miploo-coordinator-tour");
    private readonly TempDirectory _settingsRoot = new("miploo-coordinator-tour-settings");
    private readonly TempDirectory _logRoot = new("miploo-coordinator-tour-log");
    private readonly FakePlatform _platform = new();
    private readonly ManualTickSource _ticks = new();
    private readonly FakePetWindows _windows = new();
    private readonly FakeBubbleWindows _bubbleWindows = new();
    private readonly FakeScreens _screens = new() { Primary = new ScreenSpace(new PixelRect(0, 0, 1920, 1040), 1.25) };
    private readonly FakeUiThread _ui = new();
    private readonly Queue<Action> _background = new();
    private readonly BubbleResources _bubbles = SpeechBubbles.Bundled();
    private readonly AppLog _log = new();
    private readonly FakeWallClock _wall = new(new DateTime(2026, 12, 8, 15, 0, 0));
    private readonly FakeHost _host = new();
    private readonly List<string> _ids = [];
    private PetCoordinator? _coordinator;
    private SettingsStore? _settings;

    public CoordinatorTourTests()
    {
        _log.Start(_logRoot.Path);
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

    private ITourStage Stage => Coordinator;

    private SettingsStore Settings => _settings!;

    private string Log => CoordinatorProbe.Log(_logRoot.Path);

    private PetCoordinator Start(int count, bool meet = false, string? demoSpeech = null, double? demoFullScreen = null)
    {
        string[] names = ["Pamuk", "Zeytin", "Fındık"];
        for (var index = 0; index < count; index++)
        {
            var record = _library.Library.AddPet(names[index]);
            _library.Library.Writing(record.Id, store =>
            {
                TestFrames.Save(store, PetAction.Walk, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
                TestFrames.Save(store, PetAction.Idle, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
            });
            _ids.Add(record.Id);
        }
        _settings = new SettingsStore(Path.Combine(_settingsRoot.Path, "settings.json"), new LaunchOptions(),
            line => _log.Write(line));
        var seeds = 3UL;
        var speech = new SpeechWiring(_bubbleWindows, _bubbles, () => Settings.SpeechBubbles, () => "en", demoSpeech);
        _coordinator = new PetCoordinator(_library.Library, _platform, PetSize.Small, _ticks, _windows, _screens, _log,
            () => new SplitMix64(seeds++), speech, new EncounterWiring(new SplitMix64(303), meet),
            new PresenceWiring(_wall), demoFullScreen);
        _coordinator.Tour = _host;
        _coordinator.Follow(_settings, _ui);
        _coordinator.Start(_coordinator.LoadShown());
        _coordinator.FollowLibrary(_ui, _background.Enqueue);
        return _coordinator;
    }

    private static RgbaImage Frame(int x, int y, int width, int height) =>
        TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(x, y, width, height));

    private void Tick(double seconds = 1.0 / 30)
    {
        var ticks = Math.Max(1, (int)Math.Round(seconds * 30));
        for (var index = 0; index < ticks; index++)
        {
            _platform.Clock.Seconds += 1.0 / 30;
            _ticks.Fire();
        }
    }

    private void TickUntil(Func<bool> done, double limit = 10)
    {
        for (var tick = 0; !done(); tick++)
        {
            Assert.True(tick < limit * 30, "The condition never held.");
            Tick();
        }
    }

    /// <summary>The watcher's callback and everything it set going.</summary>
    private void Changed()
    {
        Coordinator.RequestReload();
        for (var round = 0; _ui.Pending > 0 || _background.Count > 0; round++)
        {
            Assert.True(round < 20, "The reload never settled.");
            _ui.RunPending();
            while (_background.TryDequeue(out var work))
            {
                work();
            }
        }
    }

    private PetSpeech SpeechOf(string id) => Coordinator.Speeches.Single(speech => speech.Label == id);

    private FakeBubbleWindow? BubbleOf(string id) => _bubbleWindows.Created.LastOrDefault(window => window.Label == id);

    // Stepping the tour

    [Fact]
    public void TheTourIsSteppedAfterEveryTickAndEveryReload()
    {
        Start(1);
        var before = _host.Pumps;

        Tick(1);
        Assert.Equal(before + 30, _host.Pumps);

        Changed();
        Assert.Equal(before + 31, _host.Pumps);
    }

    [Fact]
    public void TheTickerKeepsRunningForTheTourWithNoPetShown()
    {
        Start(0);
        Assert.False(_ticks.IsRunning);

        Stage.KeepTicking(_host, keep: true);
        Assert.True(_ticks.IsRunning);
        Tick(1);
        Assert.True(_host.Pumps >= 29);

        Stage.KeepTicking(_host, keep: false);
        Assert.False(_ticks.IsRunning);
    }

    [Fact]
    public void AfterStopTheTourNeitherRestartsTheTickerNorIsStepped()
    {
        Start(1);
        Coordinator.Stop();
        var pumps = _host.Pumps;

        Stage.KeepTicking(_host, keep: true);
        Changed();

        Assert.False(_ticks.IsRunning);
        Assert.Equal(pumps, _host.Pumps);
    }

    [Fact]
    public void ATourThatThrowsIsLoggedAndThePetsGoOn()
    {
        Start(1);
        _host.Throws = true;

        Tick(1);

        Assert.Contains("tour:", Log, StringComparison.Ordinal);
        Assert.Single(Coordinator.Controllers);
        Assert.True(_ticks.IsRunning);
    }

    // The guide's speech

    [Fact]
    public void TheGuideShowsOnlyItsTourLine()
    {
        Start(1, demoSpeech: "Hello!");
        var id = _ids[0];
        _host.GuideId = id;
        Stage.BeginGuide(id);
        Stage.ShowGuideLine(id, "Hi! I'm Pamuk.");

        Tick(3);

        Assert.Equal("Hi! I'm Pamuk.", SpeechOf(id).Session?.Text);
        Assert.True(BubbleOf(id)?.Visible);
        Assert.DoesNotContain(_bubbleWindows.Created, window => window.Applied.Any(frame => frame?.Image.Text == "Hello!"));
    }

    [Fact]
    public void EndingTheGuideClosesItsBubbleAtOnce()
    {
        Start(1);
        var id = _ids[0];
        _host.GuideId = id;
        Stage.BeginGuide(id);
        Stage.ShowGuideLine(id, "Hi there!");
        Tick(1);
        Assert.True(BubbleOf(id)?.Visible);

        _host.GuideId = null;
        Stage.EndGuide(id);

        Assert.False(BubbleOf(id)?.Visible ?? false);
        Assert.False(SpeechOf(id).IsGuiding);
    }

    [Fact]
    public void TheGuidesTouchesReachTheTour()
    {
        Start(1);
        var id = _ids[0];
        Stage.BeginGuide(id);
        var controller = Coordinator.Controllers[0];
        Tick();
        controller.Engine.Place(controller.Snapshot.X);
        controller.ResetClock();
        Tick();
        var frame = _windows.Created[0].LastApplied!.Value;
        var area = _screens.Primary!.ToWindowPixels(controller.HitRect, controller.Window);
        _platform.Pointer.Position = new Avalonia.PixelPoint(frame.WindowPosition.X + area.X + area.Width / 2,
            frame.WindowPosition.Y + area.Y + area.Height / 2);
        TickUntil(() => controller.Snapshot.Mode == BehaviorMode.Petted, limit: 3);
        Tick();

        Assert.Contains(SpeechEvent.Petted, Stage.TakeGuideEvents(id));
        Assert.Empty(Stage.TakeGuideEvents(id));
    }

    [Fact]
    public void AnotherPetsLineIsNotTheGuides()
    {
        Start(2);
        Stage.BeginGuide(_ids[0]);
        Stage.ShowGuideLine(_ids[0], "Hi there!");
        Stage.ShowGuideLine(_ids[1], "Not mine!");
        Tick(1);

        Assert.False(SpeechOf(_ids[1]).IsGuiding);
        Assert.Null(SpeechOf(_ids[1]).Session);

        // The guide made again by a reload carries its own line on.
        _library.Library.Writing(_ids[0], store => TestFrames.Save(store, PetAction.Sleep, [Frame(4, 6, 12, 8), Frame(4, 6, 12, 8)]));
        Changed();
        Tick(1);
        Assert.Equal("Hi there!", SpeechOf(_ids[0]).Session?.Text);
    }

    [Fact]
    public void AnEndedGuideMadeAgainIsNoLongerGuiding()
    {
        Start(1);
        var id = _ids[0];
        Stage.BeginGuide(id);
        Stage.ShowGuideLine(id, "Hi there!");
        Stage.EndGuide(id);

        _library.Library.Writing(id, store => TestFrames.Save(store, PetAction.Sleep, [Frame(4, 6, 12, 8), Frame(4, 6, 12, 8)]));
        Changed();
        Tick(1);

        Assert.False(SpeechOf(id).IsGuiding);
        Assert.NotEqual("Hi there!", SpeechOf(id).Session?.Text);
    }

    [Fact]
    public void AGuideWhoseWindowFailedIsNotLoaded()
    {
        Start(1);
        var id = _ids[0];
        Stage.BeginGuide(id);

        for (var failure = 0; failure < PetCoordinator.FailureLimit; failure++)
        {
            _windows.Created[0].OnFailure(new InvalidOperationException("boom"));
        }

        Assert.False(Stage.IsLoaded(id));
        Assert.False(Stage.IsOnScreen(id));
    }

    [Fact]
    public void AGuideMadeAgainKeepsItsTourLine()
    {
        Start(1);
        var id = _ids[0];
        _host.GuideId = id;
        Stage.BeginGuide(id);
        Stage.ShowGuideLine(id, "Hi there!");
        Tick(1);
        var before = SpeechOf(id);

        _library.Library.Writing(id, store => TestFrames.Save(store, PetAction.Sleep, [Frame(4, 6, 12, 8), Frame(4, 6, 12, 8)]));
        Changed();
        Tick(1);

        var after = SpeechOf(id);
        Assert.NotSame(before, after);
        Assert.True(after.IsGuiding);
        Assert.Equal("Hi there!", after.Session?.Text);
    }

    [Fact]
    public void ANewGuideStartedLaterIsNotGuidingUntilTheTourBegins()
    {
        Start(1);
        var id = _ids[0];
        _host.GuideId = id;
        _library.Library.Writing(id, store => TestFrames.Save(store, PetAction.Sleep, [Frame(4, 6, 12, 8), Frame(4, 6, 12, 8)]));
        Changed();

        Assert.False(SpeechOf(id).IsGuiding);
    }

    // The guide stays out of the welcome and the encounters

    [Fact]
    public void TheGuideNeverWelcomesTheUserBack()
    {
        Start(1);
        _host.GuideId = _ids[0];
        Stage.BeginGuide(_ids[0]);
        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);

        _platform.Idle.Seconds = 0;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        Tick(EncounterSession.FloorWait + 1);

        Assert.DoesNotContain(_bubbleWindows.Created, window => window.Label == _ids[0]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheOtherPetWelcomesTheUserBack(int guide)
    {
        Start(2);
        _host.GuideId = _ids[guide];
        Stage.BeginGuide(_ids[guide]);
        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);

        _platform.Idle.Seconds = 0;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        var welcomers = new HashSet<string>();
        for (var tick = 0; tick < (EncounterSession.FloorWait + 3) * 30; tick++)
        {
            Tick();
            welcomers.UnionWith(Coordinator.Speeches.Where(speech => speech.Session?.Event == SpeechEvent.WelcomedBack)
                .Select(speech => speech.Label));
        }

        Assert.Equal([_ids[1 - guide]], welcomers);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheGuideNeverMeetsAnotherPet(bool guided)
    {
        Start(2, meet: true);
        if (guided)
        {
            _host.GuideId = _ids[0];
        }

        var met = false;
        for (var tick = 0; tick < 30 * 30 && !met; tick++)
        {
            Tick();
            met = Coordinator.Encounters!.Session is not null;
        }

        Assert.Equal(!guided, met);
    }

    // What the tour asks

    [Fact]
    public void AfterTheTourWritesTheLibraryItIsReadWithoutTheWatcher()
    {
        // Review p5 M-3: no watcher runs here; the sample pet the tour installed still starts.
        Start(1);
        var sample = _library.Library.AddPet("Boncuk");
        _library.Library.Writing(sample.Id, store =>
        {
            TestFrames.Save(store, PetAction.Walk, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
            TestFrames.Save(store, PetAction.Idle, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
        });
        Assert.False(Stage.IsLoaded(sample.Id));

        Stage.LibraryWritten();
        for (var round = 0; _ui.Pending > 0 || _background.Count > 0; round++)
        {
            Assert.True(round < 20, "The reload never settled.");
            _ui.RunPending();
            while (_background.TryDequeue(out var work))
            {
                work();
            }
        }

        Assert.True(Stage.IsLoaded(sample.Id));
    }

    // What the tour reads

    [Fact]
    public void ThePetsAreLoadedAndOnScreenUntilHideAllPets()
    {
        Start(1);
        var id = _ids[0];
        Assert.True(Stage.IsLoaded(id));
        Assert.True(Stage.IsOnScreen(id));
        Assert.False(Stage.IsLoaded("pet-unknown"));
        Assert.Equal("Pamuk", Stage.NameOf(id));
        Assert.Equal("", Stage.NameOf("pet-unknown"));

        Settings.IsHidden = true;
        _ui.RunPending();

        Assert.True(Stage.IsLoaded(id));
        Assert.False(Stage.IsOnScreen(id));
        Assert.False(Stage.IsCovered);
    }

    [Fact]
    public void AFullScreenCoverHidesThePetsAndStopsTheTourClock()
    {
        Start(1, demoFullScreen: 1);
        var id = _ids[0];
        TickUntil(() => Coordinator.PetsHidden);
        var now = Stage.Now;

        Tick(2);

        Assert.True(Stage.IsCovered);
        Assert.True(Stage.IsLoaded(id));
        Assert.False(Stage.IsOnScreen(id));
        Assert.Equal(now, Stage.Now);
        TickUntil(() => !Coordinator.PetsHidden);
        Tick();
        Assert.True(Stage.Now > now);
        Assert.False(Stage.IsCovered);
    }

    [Fact]
    public void AwayAndAnUnreadableLibraryAreRead()
    {
        Start(1);
        Assert.False(Stage.IsUserAway);
        Assert.False(Stage.LibraryUnreadable);

        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);
        Assert.True(Stage.IsUserAway);

        var index = Path.Combine(_library.Library.Root, "pets.json");
        var json = JsonNode.Parse(File.ReadAllText(index))!.AsObject();
        json["version"] = 99;
        File.WriteAllText(index, json.ToJsonString());
        Changed();
        Assert.True(Stage.LibraryUnreadable);
    }

    [Fact]
    public void CanDrawIsTheBubbleFonts()
    {
        Start(1);
        Assert.True(Stage.CanDraw("Pamuk"));
        Assert.False(Stage.CanDraw("一"));
    }

    [Fact]
    public void GuideCallsForAPetThatIsGoneDoNothing()
    {
        Start(1);
        Stage.BeginGuide("pet-unknown");
        Stage.ShowGuideLine("pet-unknown", "Hi there!");
        Stage.EndGuide("pet-unknown");

        Assert.Empty(Stage.TakeGuideEvents("pet-unknown"));
        Assert.All(Coordinator.Speeches, speech => Assert.False(speech.IsGuiding));
    }

    private sealed class FakeHost : ITourHost
    {
        public string? GuideId { get; set; }

        public int Pumps { get; private set; }

        public bool Throws { get; set; }

        public void Pump()
        {
            Pumps++;
            if (Throws)
            {
                throw new InvalidOperationException("tour broke");
            }
        }
    }
}

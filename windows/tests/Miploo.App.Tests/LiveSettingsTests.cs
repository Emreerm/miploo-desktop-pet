using System.Collections.Concurrent;
using Avalonia.Controls;
using Miploo.App.Bubbles;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;
using Miploo.Core.Tests;
using PixelRect = Avalonia.PixelRect;
using PointerType = Avalonia.Input.PointerType;
using ScreenPixelPoint = Avalonia.PixelPoint;

namespace Miploo.App.Tests;

/// <summary>Part 4 Task 2: the coordinator follows <see cref="SettingsStore.Changed"/> (Swift PetCoordinator.swift:293-300,
/// PetController.swift:278-296, Settings.swift:76-84), through the real coordinator, controllers, engines, speech,
/// encounters and presence, with a real settings store in a temp folder, fake windows, a fake UI thread, a seeded
/// <see cref="SplitMix64"/> and scripted time. "At once" means inside the <see cref="SettingsStore.Changed"/> handler,
/// before any further tick.</summary>
public sealed class LiveSettingsTests : IDisposable
{
    private readonly TestLibrary _library = new("miploo-live-settings");
    private readonly TempDirectory _settingsRoot = new("miploo-live-settings-file");
    private readonly FakePlatform _platform = new();
    private readonly ManualTickSource _ticks = new();
    private readonly FakePetWindows _windows = new();
    private readonly FakeBubbleWindows _bubbleWindows = new();
    private readonly FakeScreens _screens = new();
    private readonly FakeUiThread _ui = new();
    private readonly BubbleResources _bubbles = SpeechBubbles.Bundled();
    private readonly TempDirectory _logRoot = new("miploo-live-settings-log");
    private readonly AppLog _log = new();
    private readonly FakeWallClock _wall = new(new DateTime(2026, 12, 8, 15, 0, 0));
    /// <summary>Every language the store handed to <c>L10n</c> (the app's setter), in order.</summary>
    private readonly List<AppLanguage> _languages = [];
    /// <summary>Every line shown: pet id, session, the time it was first seen.</summary>
    private readonly List<(string Pet, SpeechSession Session, double At)> _said = [];
    private readonly List<string> _ids = [];
    private PetCoordinator? _coordinator;
    private SettingsStore? _settings;

    public LiveSettingsTests()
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

    private string SettingsPath => Path.Combine(_settingsRoot.Path, "settings.json");

    private FakeFullScreenWatch Watch => _platform.Watch;

    private double Now => _platform.Clock.Seconds;

    /// <summary>The language code the pets' lines use: what <c>L10n</c> would answer after the store's last
    /// setter call (English until one).</summary>
    private string LanguageCode
    {
        get
        {
            Interlocked.Increment(ref _languageReads);
            if (_languageSourceThrows)
            {
                throw new InvalidOperationException("languages broke");
            }
            return _languages.Count > 0 && _languages[^1] == AppLanguage.Turkish ? "tr"
                : _languages.Count > 0 && _languages[^1] == AppLanguage.English ? "en"
                : _systemLanguage;
        }
    }

    /// <summary>What the system language resolves to while the choice is System (the Windows display language).</summary>
    private string _systemLanguage = "en";

    /// <summary>How many times the coordinator read the language source (Win32 in the app, p3 final review I1).</summary>
    private int _languageReads;

    /// <summary>The language source throws.</summary>
    private bool _languageSourceThrows;

    private void SetLanguage(AppLanguage language) => _languages.Add(language);

    private string Log => CoordinatorProbe.Log(_logRoot.Path);

    private int LogCount(string text) => CoordinatorProbe.Count(Log, text);

    private PetController Pet(string id) => Coordinator.Controllers.Single(controller => controller.Pet.Id == id);

    /// <param name="file">The settings file's content before launch; none for no file.</param>
    /// <param name="options">This run's launch options.</param>
    /// <param name="hiddenOnTheirOwn">Pet numbers (1-based) marked hidden in <c>pets.json</c>.</param>
    private PetCoordinator Start(int count, string? demoSpeech = null, bool meet = false, string? file = null,
                                 LaunchOptions? options = null, int[]? hiddenOnTheirOwn = null, bool follow = true)
    {
        var ids = _ids;
        for (var index = 0; index < count; index++)
        {
            var record = _library.Library.AddPet($"Pet {index + 1}");
            ids.Add(record.Id);
            _library.Library.Writing(record.Id, store =>
            {
                TestFrames.Save(store, PetAction.Walk, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
                TestFrames.Save(store, PetAction.Idle, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
                TestFrames.Save(store, PetAction.Sleep, [Frame(4, 6, 12, 8), Frame(4, 6, 12, 8)]);
            });
        }
        foreach (var number in hiddenOnTheirOwn ?? [])
        {
            _library.Library.SetHidden(true, ids[number - 1]);
        }
        if (file is not null)
        {
            File.WriteAllText(SettingsPath, file);
        }
        _settings = new SettingsStore(SettingsPath, options ?? new LaunchOptions(), line => _log.Write(line), SetLanguage);
        var seeds = 11UL;
        var speech = new SpeechWiring(_bubbleWindows, _bubbles, () => Settings.SpeechBubbles, () => LanguageCode,
            demoSpeech);
        // The size given here is the launch option's (PetRuntime); the stored one comes with Follow.
        _coordinator = new PetCoordinator(_library.Library, _platform, options?.Size ?? PetSize.Medium, _ticks, _windows,
            _screens, _log, () => new SplitMix64(seeds++), speech, new EncounterWiring(new SplitMix64(303), meet),
            new PresenceWiring(_wall));
        if (follow)
        {
            _coordinator.Follow(_settings, _ui);
        }
        _coordinator.Start(_coordinator.LoadShown());
        return _coordinator;
    }

    private static RgbaImage Frame(int x, int y, int width, int height) =>
        TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(x, y, width, height));

    /// <summary>One 30 Hz tick, recording every line shown.</summary>
    private void Tick(double step = 1.0 / 30)
    {
        _platform.Clock.Seconds += step;
        var wasHidden = _coordinator?.PetsHidden ?? false;
        _ticks.Fire();
        if (wasHidden && !Coordinator.PetsHidden)
        {
            _shownAt = Now;
        }
        Record();
    }

    /// <summary>When a tick last brought the hidden pets back (monotonic seconds).</summary>
    private double? _shownAt;

    private void Record()
    {
        foreach (var speech in Coordinator.Speeches)
        {
            if (speech.Session is { } session && !_said.Any(line => line.Pet == speech.Label && line.Session == session))
            {
                _said.Add((speech.Label, session, Now));
            }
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

    private void Cover()
    {
        Watch.Value = FullScreenCover.NotificationState;
        Run(1.5);
    }

    private void Uncover()
    {
        Watch.Value = FullScreenCover.None;
        Run(3);
    }

    private void Speak()
    {
        TickUntil(() => Coordinator.Speeches.Any(speech => speech.Session is not null), what: "No line was said.");
        Assert.Contains(_bubbleWindows.Created, window => window.Visible);
    }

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

    private void GoAway()
    {
        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);
    }

    private void ComeBack()
    {
        _platform.Idle.Seconds = 0;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
    }

    private IEnumerable<(string Pet, SpeechSession Session, double At)> Welcomes =>
        _said.Where(line => line.Session.Event == SpeechEvent.WelcomedBack);

    private bool FloorIsFree() => CoordinatorProbe.FloorIsFree(Coordinator);

    private (BehaviorSnapshot Snapshot, PetFrame Frame)[] States() =>
        Coordinator.Controllers.Select(controller => (controller.Snapshot, controller.Frame)).ToArray();

    /// <summary>The feet line of a standing pet's window, in physical pixels: the bottom of the window less its
    /// transparent margin under the feet.</summary>
    private static int FeetLine(PetController controller) =>
        controller.Window.Position.Y + controller.Window.PixelSize.Height - controller.Window.FeetInsetPixels;

    // Pet size (Swift PetController.swift:254-256, :293-296: size is read on every update; a change re-lays out at once)

    [Fact]
    public void ASizeChangeReLaysEveryPetAtOnceFeetOnTheFloorAndXKept()
    {
        Start(3);
        Run(3);
        var before = Coordinator.Controllers.Select(controller => (controller.Snapshot.X, controller.Window.Frame.MidX,
            Height: controller.Window.PixelSize.Height)).ToArray();
        var applies = _windows.Created.Select(window => window.Applies).ToArray();

        Settings.PetSize = PetSize.Large;

        Assert.Equal(PetSize.Large, Coordinator.Size);
        var floor = _screens.Primary!.WorkArea.Bottom;
        Assert.All(Coordinator.Controllers.Zip(before), pair =>
        {
            var (controller, old) = pair;
            Assert.Equal(PetSize.Large, controller.Size);
            // 96 / 128 of medium's height: larger, at once.
            Assert.InRange(controller.Window.PixelSize.Height, old.Height * 4 / 3 - 2, old.Height * 4 / 3 + 2);
            Assert.Equal(old.X, controller.Snapshot.X);
            Assert.InRange(controller.Window.Frame.MidX, old.MidX - 1, old.MidX + 1);
            if (controller.Snapshot.Height == 0)
            {
                Assert.InRange(FeetLine(controller), floor - 1, floor + 1);
            }
        });
        // Each window got the new frame in the handler, not at the next tick.
        Assert.All(_windows.Created.Zip(applies), pair => Assert.True(pair.First.Applies > pair.Second));
        Assert.All(_windows.Created, window => Assert.Equal(window.Controller.Frame, window.LastApplied));
        Assert.Contains("settings: pet size large", Log);
    }

    [Fact]
    public void ABubbleFollowsTheSizeChangeAtOnce()
    {
        Start(1, demoSpeech: "Hello!");
        Speak();
        var bubble = Assert.Single(_bubbleWindows.Created);
        var before = bubble.Last!.Value;

        Settings.PetSize = PetSize.Large;

        var after = bubble.Last!.Value;
        Assert.True(bubble.Visible);
        // A taller pet: the bubble sits higher (smaller y in pixels) over its head.
        Assert.True(after.WindowPosition.Y < before.WindowPosition.Y,
            $"The bubble stayed at y={after.WindowPosition.Y} (was {before.WindowPosition.Y}).");
        Assert.Equal(Coordinator.Speeches[0].Frame, after);
    }

    /// <summary>Issue #61: a Pet Size change in the menu redraws the showing bubble at once at the new size: the same
    /// line and session (its remaining time), whole pixels, the tail over the pet's head.</summary>
    [Theory]
    [InlineData(PetSize.Small, 1)]
    [InlineData(PetSize.Large, 3)]
    public void ABubbleIsRedrawnAtTheNewPetSizeAtOnce(PetSize size, int perPixel)
    {
        _screens.Primary = new ScreenSpace(new PixelRect(0, 0, 1920, 1040), 1);
        Start(1, demoSpeech: "Hello there!");
        Speak();
        var bubble = Assert.Single(_bubbleWindows.Created);
        var speech = Coordinator.Speeches[0];
        var session = speech.Session;
        Assert.Equal(2, bubble.Last!.Value.Image.PixelsPerBubblePixel);

        Settings.PetSize = size;

        var after = bubble.Last!.Value;
        Assert.True(bubble.Visible);
        Assert.Equal(perPixel, after.Image.PixelsPerBubblePixel);
        Assert.Equal("Hello there!", after.Image.Text);
        Assert.Equal(session, speech.Session);
        using var raster = BubbleRaster.LoadBundled();
        Assert.Equal(raster.SizeFor("Hello there!", perPixel).Width, after.Image.Width);
        Assert.Equal(new Avalonia.PixelSize(after.Image.Width * perPixel, raster.Art.Height * perPixel),
            after.WindowPixelSize);
        var controller = Coordinator.Controllers[0];
        var space = _screens.Primary!;
        var head = BubbleLayout.HeadArea(space.ToPixelSpace(controller.PoseRect), controller.Snapshot.Facing);
        var tip = after.WindowPosition.X + (after.Image.TailX + raster.Art.TailTip) * perPixel;
        Assert.InRange(tip, head.MidX - 1.5 * perPixel, head.MidX + 1.5 * perPixel);
        Assert.Equal(speech.Frame, after);
    }

    [Fact]
    public void ALargerPetAtTheEdgeOfTheWorkAreaIsClampedInsideIt()
    {
        Start(1);
        Run(1);
        var controller = Coordinator.Controllers[0];
        var space = _screens.Primary!;
        // A work area whose right edge is the pet's own right edge (a narrower screen, or the taskbar docked right).
        var right = (int)Math.Ceiling(controller.Window.Frame.MaxX * space.Scale);
        _screens.Change(new ScreenSpace(new PixelRect(0, 0, right, 1040), space.Scale));
        Tick();

        Settings.PetSize = PetSize.Large;

        var window = controller.Window;
        Assert.InRange(window.Position.X, 0, int.MaxValue);
        Assert.InRange(window.Position.X + window.PixelSize.Width, 0, right);
        Run(2);
        Assert.InRange(controller.Window.Position.X + controller.Window.PixelSize.Width, 0, right);
    }

    [Fact]
    public void ASizeChangeWhileHiddenIsSeenWhenThePetsShow()
    {
        Start(2);
        Run(2);
        Settings.IsHidden = true;
        var shows = _windows.Created.Select(window => window.Shows).ToArray();

        Settings.PetSize = PetSize.Small;

        Assert.All(_windows.Created, window => Assert.False(window.Visible));
        Assert.Equal(shows, _windows.Created.Select(window => window.Shows));
        Run(5);
        Settings.IsHidden = false;
        Assert.All(_windows.Created, window =>
        {
            Assert.True(window.Visible);
            Assert.Equal(PetSize.Small, window.Controller.Size);
            Assert.Equal(window.Controller.Frame, window.ShownFrame);
        });
    }

    [Fact]
    public void ASizeChangeWhileCoveredIsSeenWhenTheCoverEnds()
    {
        Start(2);
        Run(2);
        Cover();
        Assert.True(Coordinator.PetsHidden);

        Settings.PetSize = PetSize.Large;

        Assert.All(_windows.Created, window => Assert.False(window.Visible));
        Uncover();
        Assert.All(_windows.Created, window =>
        {
            Assert.True(window.Visible);
            Assert.Equal(PetSize.Large, window.Controller.Size);
        });
    }

    // Hide (Swift PetCoordinator.swift:293-300 → reload :114-118; here the full-screen cover's path)

    [Fact]
    public void HidingHidesEveryPetThroughTheCoverPathAndShowingBringsThemBackUnchanged()
    {
        Start(3, demoSpeech: "Hello!");
        Speak();
        var bubbleCount = _bubbleWindows.Created.Count;

        Settings.IsHidden = true;

        Assert.True(Coordinator.PetsHidden);
        Assert.All(_windows.Created, window =>
        {
            Assert.False(window.Visible);
            Assert.False(window.Closed);
        });
        Assert.All(_bubbleWindows.Created, window =>
        {
            Assert.False(window.Visible);
            Assert.False(window.Closed);
        });
        Assert.All(Coordinator.Speeches, speech => Assert.Null(speech.Session));
        Assert.True(FloorIsFree());
        Assert.Equal(1, LogCount("settings: pets hidden (Hide Pets)"));

        // Paused: no pet time passes, nothing ticks, nothing is said.
        var states = States();
        var petTime = Coordinator.PetTime;
        var applies = _windows.Created.Sum(window => window.Applies);
        var lines = _said.Count;
        Run(300);
        Assert.Equal(states, States());
        Assert.Equal(petTime, Coordinator.PetTime);
        Assert.Equal(applies, _windows.Created.Sum(window => window.Applies));
        Assert.Equal(lines, _said.Count);
        Assert.Equal(bubbleCount, _bubbleWindows.Created.Count);

        Settings.IsHidden = false;

        Assert.False(Coordinator.PetsHidden);
        Assert.All(_windows.Created, window => Assert.True(window.Visible));
        Assert.Equal(states.Select(state => state.Frame), _windows.Created.Select(window => window.ShownFrame!.Value));
        Assert.Equal(1, LogCount("settings: pets shown again"));
        // The first tick after only lays out: five minutes are not caught up; the line does not come back.
        Tick();
        Assert.Equal(states.Select(state => state.Snapshot), States().Select(state => state.Snapshot));
        Assert.All(Coordinator.Speeches, speech => Assert.Null(speech.Session));
    }

    [Fact]
    public void HidingEndsAGreetingAtOnce()
    {
        Start(2, meet: true);
        TickUntil(() => Coordinator.Speeches.Any(speech => speech.Session?.Event == SpeechEvent.Greeting), limit: 30,
            what: "No greeting.");
        var session = Coordinator.Encounters!.Session!;

        Settings.IsHidden = true;

        Assert.Null(Coordinator.Encounters.Session);
        Assert.All(Coordinator.Speeches, speech => Assert.Null(speech.Session));
        Assert.True(FloorIsFree());
        Assert.Contains($"encounter: {session.Left} and {session.Right} part", Log);
        Run(30);
        Assert.Null(Coordinator.Encounters.Session);

        Settings.IsHidden = false;
        Run(EncounterSession.SettleLimit + 1);
        Assert.All(new[] { Pet(session.Left), Pet(session.Right) }, pet =>
            Assert.True(pet.Snapshot.Encounter is null || !ReferenceEquals(Coordinator.Encounters.Session, session)));
    }

    [Fact]
    public void HidingDropsADraggedPetAsALostReleaseWould()
    {
        Start(2);
        Run(3);
        var held = Coordinator.Controllers[0];
        Grab(held);

        Settings.IsHidden = true;

        Assert.False(held.IsDragging);
        Assert.False(held.IsPressed);
        Assert.Equal(BehaviorMode.Falling, held.Snapshot.Mode);
        var height = held.Snapshot.Height;
        Run(10);
        Assert.Equal(height, held.Snapshot.Height);

        _platform.Pointer.AnyButtonDown = false;
        Settings.IsHidden = false;
        Run(5);
        Assert.Equal(0, held.Snapshot.Height);
        Assert.NotEqual(BehaviorMode.Falling, held.Snapshot.Mode);
    }

    /// <summary>Task 2 review M4: a window that cannot hide fails its pet (closed); the others hide and come back.
    /// </summary>
    [Fact]
    public void AWindowThatCannotHideFailsItsPet()
    {
        Start(3);
        Run(1);
        _windows.Created[1].ThrowOnHide = true;

        Settings.IsHidden = true;

        Assert.True(_windows.Created[1].Closed);
        Assert.Equal(2, Coordinator.Controllers.Count);
        Assert.DoesNotContain(Coordinator.Controllers, controller => controller == _windows.Created[1].Controller);
        Assert.Contains("hidden after an error (InvalidOperationException: window cannot hide)", Log);
        Settings.IsHidden = false;
        Assert.True(_windows.Created[0].Visible);
        Assert.True(_windows.Created[2].Visible);
        Assert.False(_windows.Created[1].Visible);
    }

    /// <summary>Task 2 review M6: a window that fails during a size change does not stop the others' re-lay.</summary>
    [Fact]
    public void ASizeChangeReLaysTheOtherPetsWhenOneWindowFails()
    {
        Start(3);
        Run(1);
        _windows.Created[0].ThrowOnApply = true;

        Settings.PetSize = PetSize.Large;

        Assert.All(_windows.Created.Skip(1), window =>
            Assert.Equal(window.Controller.Window.PixelSize, window.LastApplied!.Value.WindowPixelSize));
        Assert.All(Coordinator.Controllers, controller => Assert.Equal(PetSize.Large, controller.Size));
        Assert.Equal(1, LogCount("error (InvalidOperationException: window gone)"));
    }

    [Fact]
    public void APetHiddenOnItsOwnStaysHiddenWhenThePetsShowAgain()
    {
        Start(3, hiddenOnTheirOwn: [2]);
        Run(1);
        Assert.Equal(2, _windows.Created.Count);

        Settings.IsHidden = true;
        Settings.IsHidden = false;
        Run(1);

        Assert.Equal(2, _windows.Created.Count);
        Assert.Equal(2, Coordinator.Controllers.Count);
        Assert.DoesNotContain(Coordinator.Controllers, controller => controller.Pet.Id == _ids[1]);
        Assert.All(_windows.Created, window => Assert.True(window.Visible));
    }

    public enum Step { Hide, Show, Cover, Uncover }

    /// <summary>The user's hide and a full-screen cover are two reasons: the pets show only when neither applies,
    /// hide once and show once, and pet time stands still for the whole time.</summary>
    [Theory]
    [InlineData(new[] { Step.Hide, Step.Cover, Step.Uncover, Step.Show })]
    [InlineData(new[] { Step.Hide, Step.Cover, Step.Show, Step.Uncover })]
    [InlineData(new[] { Step.Cover, Step.Hide, Step.Uncover, Step.Show })]
    [InlineData(new[] { Step.Cover, Step.Hide, Step.Show, Step.Uncover })]
    public void HiddenAndCoveredCombineInEveryOrder(Step[] steps)
    {
        Start(2);
        Run(2);
        (BehaviorSnapshot Snapshot, PetFrame Frame)[]? states = null;
        double? petTime = null;
        var hidden = false;
        var covered = false;
        foreach (var step in steps)
        {
            switch (step)
            {
                case Step.Hide:
                    Settings.IsHidden = true;
                    hidden = true;
                    break;
                case Step.Show:
                    Settings.IsHidden = false;
                    hidden = false;
                    _shownAt = Now;
                    break;
                case Step.Cover:
                    Cover();
                    covered = true;
                    break;
                case Step.Uncover:
                    Uncover();
                    covered = false;
                    break;
            }
            var shown = !hidden && !covered;
            Assert.Equal(!shown, Coordinator.PetsHidden);
            Assert.All(_windows.Created, window => Assert.Equal(shown, window.Visible));
            if (!shown)
            {
                // Frozen from the moment they hid.
                states ??= States();
                petTime ??= Coordinator.PetTime;
                Assert.Equal(states, States());
                Assert.Equal(petTime, Coordinator.PetTime);
            }
        }
        Assert.All(_windows.Created, window => Assert.Equal(2, window.Shows));
        Assert.All(_windows.Created, window => Assert.Equal(1, window.Hides));
        // Task 2 review M6: pet time resumes from where it stood, the whole span of both reasons left out: since the
        // final show it ran with the clock.
        Tick();
        Assert.InRange(Coordinator.PetTime - petTime!.Value - (Now - _shownAt!.Value), -1e-6, 1e-6);
    }

    // The welcome while hidden by the user (Mac: the hidden pets' controllers are stopped and the ticker with them,
    // PetCoordinator.swift:114-118, :253-262, PetTicker.swift:31-36; reload samples presence before it makes the new
    // controllers, :124-125, so welcomer() :184-192 finds no pet)

    [Fact]
    public void AReturnWhileHiddenByTheUserOwesNoWelcome()
    {
        Start(2);
        Run(2);
        GoAway();
        Settings.IsHidden = true;
        Run(5);
        ComeBack();
        Assert.Contains("presence: the user is back; no welcome, the pets are hidden (Hide Pets)", Log);
        Run(5);

        Settings.IsHidden = false;
        Run(EncounterSession.FloorWait + 5);

        Assert.Empty(Welcomes);
    }

    [Fact]
    public void HidingDropsAWelcomeOwedForACover()
    {
        Start(2);
        Run(2);
        GoAway();
        Cover();
        ComeBack();
        Assert.Contains("presence: the user is back; welcome when the pets show", Log);

        Settings.IsHidden = true;
        Uncover();
        Settings.IsHidden = false;
        Run(EncounterSession.FloorWait + 5);

        Assert.Empty(Welcomes);
    }

    [Fact]
    public void HidingDropsAWelcomeWaitingForTheFloor()
    {
        Start(2);
        Run(2);
        GoAway();
        // Someone holds the floor when the user comes back, so the chosen pet's welcome waits for it.
        Assert.True(Coordinator.Floor.Arbiter.Claim("blocker", Coordinator.PetTime, Coordinator.PetTime + 60));
        ComeBack();
        Assert.Contains("presence: the user is back; welcome by", Log);

        Settings.IsHidden = true;
        Settings.IsHidden = false;
        Coordinator.Floor.Arbiter.Release("blocker");
        Run(EncounterSession.FloorWait + 5);

        Assert.Empty(Welcomes);
    }

    // Speech bubbles (Swift PetController+Speech.swift:45-70: the setting is read on every update; a change runs
    // update(dt: 0) and with it updateSpeech, PetController.swift:293-296)

    [Fact]
    public void BubblesOffClearsAShowingBubbleAndFreesTheFloorAtOnce()
    {
        Start(2, demoSpeech: "Hello!");
        Speak();

        Settings.SpeechBubbles = false;

        Assert.All(Coordinator.Speeches, speech => Assert.Null(speech.Session));
        Assert.All(_bubbleWindows.Created, window => Assert.False(window.Visible));
        Assert.True(FloorIsFree());
        var lines = _said.Count;
        Run(SpeechRules.AmbientRange.Upper + 10);
        Assert.Equal(lines, _said.Count);
        // The pets go on: bubbles off is not hidden.
        Assert.All(_windows.Created, window => Assert.True(window.Visible));
    }

    [Fact]
    public void BubblesOnAgainSpeakOnlyAtTheNextNaturalLine()
    {
        Start(1, demoSpeech: "Hello!");
        Speak();
        var first = Coordinator.Speeches[0].Session!.Value;
        Settings.SpeechBubbles = false;
        Run(5);

        Settings.SpeechBubbles = true;

        // Nothing at once: the line that was cut does not come back, and no stale event fires.
        Assert.All(Coordinator.Speeches, speech => Assert.Null(speech.Session));
        Assert.All(_bubbleWindows.Created, window => Assert.False(window.Visible));
        Tick();
        Assert.All(Coordinator.Speeches, speech => Assert.Null(speech.Session));
        // The next natural line comes.
        TickUntil(() => Coordinator.Speeches[0].Session is not null, limit: SpeechRules.AmbientRange.Upper + 30,
            what: "No line after bubbles came back.");
        Assert.NotEqual(first, Coordinator.Speeches[0].Session!.Value);
    }

    // Language (Swift Settings.swift:76-84 sets L10n; bubbles take L10n.currentLanguage when a line is chosen,
    // inventory 4.12)

    [Fact]
    public void ALanguageChangeReachesL10nAndTheNextLineButALineShowingStays()
    {
        Start(1, demoSpeech: "Hello!");
        Speak();
        var showing = Coordinator.Speeches[0].Session!.Value;
        var calls = _languages.Count;

        Settings.Language = AppLanguage.Turkish;

        Assert.Equal(calls + 1, _languages.Count);
        Assert.Equal(AppLanguage.Turkish, _languages[^1]);
        Assert.Equal(showing, Coordinator.Speeches[0].Session);
        Assert.Contains(_bubbleWindows.Created, window => window.Visible);

        TickUntil(() => Coordinator.Speeches[0].Session is null && FloorIsFree(), limit: 20, what: "The line never ended.");
        var pet = Coordinator.Controllers[0];
        var said = Coordinator.Say(pet.Pet.Id, SpeechEvent.WelcomedBack);
        Assert.NotNull(said);
        var turkish = SpeechLines.Lines(SpeechEvent.WelcomedBack, "tr", pet.Hour, true)
            .Concat(SpeechLines.Lines(SpeechEvent.WelcomedBack, "tr", pet.Hour, false));
        Assert.Contains(said!.Value.Text, turkish);
    }

    // The language source is read at most once a second, and at once on a settings change (p3 final review I1)

    [Fact]
    public void IdlePetsReadTheLanguageAboutOnceASecond()
    {
        Start(4);
        Settings.SpeechBubbles = false;
        Run(2);
        var reads = _languageReads;

        Run(10);

        Assert.InRange(_languageReads - reads, 9, 11);
    }

    /// <summary>Task 2 review M1: a source that keeps failing after a good read is still read about once a second (the
    /// last language kept in between), not on every use.</summary>
    [Fact]
    public void AFailingLanguageSourceIsStillReadAboutOnceASecond()
    {
        Start(4);
        Settings.SpeechBubbles = false;
        Run(2);
        _languageSourceThrows = true;
        var reads = _languageReads;

        Run(10);

        Assert.InRange(_languageReads - reads, 9, 11);
        Assert.Equal(1, LogCount("language: could not be read"));
    }

    [Fact]
    public void ASystemLanguageChangeIsPickedUpWithinASecond()
    {
        Start(1);
        Run(2);
        _systemLanguage = "tr";

        Run(1.05);

        var pet = Coordinator.Controllers[0];
        var said = Coordinator.Say(pet.Pet.Id, SpeechEvent.WelcomedBack);
        Assert.NotNull(said);
        Assert.Contains(said!.Value.Text, SpeechLines.Lines(SpeechEvent.WelcomedBack, "tr", pet.Hour, true)
            .Concat(SpeechLines.Lines(SpeechEvent.WelcomedBack, "tr", pet.Hour, false)));
    }

    [Fact]
    public void AMenuLanguageChangeIsUsedAtOnce()
    {
        Start(1);
        Run(2);

        Settings.Language = AppLanguage.Turkish;

        var pet = Coordinator.Controllers[0];
        var said = Coordinator.Say(pet.Pet.Id, SpeechEvent.WelcomedBack);
        Assert.NotNull(said);
        Assert.Contains(said!.Value.Text, SpeechLines.Lines(SpeechEvent.WelcomedBack, "tr", pet.Hour, true)
            .Concat(SpeechLines.Lines(SpeechEvent.WelcomedBack, "tr", pet.Hour, false)));
    }

    /// <summary>Two sets made off the UI thread reach one posted handler together: the language is in force before a
    /// line is chosen in it (Swift Settings.swift:82 sets L10n before it posts).</summary>
    [Fact]
    public void ALineChosenInTheSameHandlerAsALanguageChangeIsInTheNewLanguage()
    {
        Start(1);
        Run(1);
        Settings.SpeechBubbles = false;
        // The ambient line falls due while bubbles are off; it waits.
        Run(SpeechRules.AmbientRange.Upper + 5);
        Assert.All(Coordinator.Speeches, speech => Assert.Null(speech.Session));
        // Idle or sitting in its routine: the ambient line can start (SpeechRules.AmbientDue).
        var pet = Coordinator.Controllers[0];
        TickUntil(() => pet.Snapshot.Mode == BehaviorMode.Routine
            && pet.Snapshot.Action is PetAction.Idle or PetAction.Sit, limit: 120, what: "The pet never stood idle.");

        OnAnotherThread(() =>
        {
            Settings.Language = AppLanguage.Turkish;
            Settings.SpeechBubbles = true;
        });
        _ui.RunPending();

        var said = Assert.Single(Coordinator.Speeches).Session;
        Assert.NotNull(said);
        var hour = Coordinator.Controllers[0].Hour;
        Assert.Contains(said!.Value.Text, SpeechLines.Lines(said.Value.Event, "tr", hour, false)
            .Concat(SpeechLines.Lines(said.Value.Event, "tr", hour, true)));
    }

    // Launch (the stored values apply before the pets start; launch options win, Settings.swift:76, :107-110)

    [Fact]
    public void StoredSizeLanguageAndHiddenApplyAtLaunch()
    {
        Start(2, file: """{"petSize":"large","language":"tr","isHidden":true}""");

        Assert.Equal(PetSize.Large, Coordinator.Size);
        Assert.All(Coordinator.Controllers, controller => Assert.Equal(PetSize.Large, controller.Size));
        Assert.Equal(new[] { AppLanguage.Turkish }, _languages);
        Assert.True(Coordinator.PetsHidden);
        Run(2);
        // Never shown, not even for a tick.
        Assert.All(_windows.Created, window => Assert.Equal(0, window.Shows));

        Settings.IsHidden = false;
        Assert.All(_windows.Created, window => Assert.True(window.Visible));
    }

    [Fact]
    public void LaunchOptionsWinOverTheStoredValues()
    {
        Start(1, file: """{"petSize":"large","language":"tr"}""",
            options: new LaunchOptions(Language: AppLanguage.English, Size: PetSize.Small));

        Assert.Equal(PetSize.Small, Coordinator.Size);
        Assert.Equal(PetSize.Small, Coordinator.Controllers[0].Size);
        Assert.Equal(new[] { AppLanguage.English }, _languages);
    }

    /// <summary>Task 2 review M6: the first frame a pet shows is already at the stored size (no Medium flash, no
    /// re-lay after the start).</summary>
    [Fact]
    public void TheFirstFrameShownIsAtTheStoredSize()
    {
        Start(2, file: """{"petSize":"large"}""");

        Assert.All(_windows.Created, window =>
        {
            Assert.Equal(1, window.Shows);
            Assert.Equal(0, window.Applies);
            Assert.Equal(PetSize.Large, window.Controller.Size);
            Assert.Equal(window.Controller.Window.PixelSize, window.Applied[0].WindowPixelSize);
        });
    }

    /// <summary>Task 2 review M6: a language source that throws when the settings apply at launch is logged, and the
    /// other settings still apply.</summary>
    [Fact]
    public void ALanguageSourceThatThrowsAtLaunchIsLoggedAndTheOtherSettingsStillApply()
    {
        _languageSourceThrows = true;
        Start(1, file: """{"petSize":"large","isHidden":true}""");

        Assert.Equal(1, LogCount("language: could not be read (InvalidOperationException"));
        Assert.Equal(PetSize.Large, Coordinator.Size);
        Assert.True(Coordinator.PetsHidden);
    }

    [Fact]
    public void WithoutAFileTheMacDefaultsApply()
    {
        Start(1, options: new LaunchOptions());

        Assert.Equal(PetSize.Medium, Coordinator.Size);
        Assert.Equal(new[] { AppLanguage.System }, _languages);
        Assert.False(Coordinator.PetsHidden);
        Assert.Equal(1, _windows.Created[0].Shows);
    }

    // Twice in one tick

    [Fact]
    public void HiddenAndShownAgainBetweenTwoTicks()
    {
        Start(2, demoSpeech: "Hello!");
        Speak();
        var states = States();
        var petTime = Coordinator.PetTime;

        Settings.IsHidden = true;
        Settings.IsHidden = false;

        Assert.False(Coordinator.PetsHidden);
        Assert.All(_windows.Created, window => Assert.True(window.Visible));
        Assert.Equal(petTime, Coordinator.PetTime);
        Assert.Equal(states.Select(state => state.Frame), States().Select(state => state.Frame));
        // The hide still ended the line.
        Assert.All(Coordinator.Speeches, speech => Assert.Null(speech.Session));
        Assert.True(FloorIsFree());
        Tick();
        Assert.Equal(1, LogCount("settings: pets hidden"));
        Assert.Equal(1, LogCount("settings: pets shown again"));
    }

    [Fact]
    public void ASizeChangedAndChangedBackBetweenTwoTicksLeavesThePetsAsTheyWere()
    {
        Start(2);
        Run(2);
        var states = States();

        Settings.PetSize = PetSize.Large;
        Settings.PetSize = PetSize.Medium;

        Assert.Equal(states.Select(state => state.Frame), States().Select(state => state.Frame));
        Assert.All(_windows.Created, window => Assert.Equal(window.Controller.Frame, window.LastApplied));
    }

    [Fact]
    public void BubblesOffAndOnBetweenTwoTicksStillEndTheLine()
    {
        Start(1, demoSpeech: "Hello!");
        Speak();

        Settings.SpeechBubbles = false;
        Settings.SpeechBubbles = true;

        Assert.Null(Coordinator.Speeches[0].Session);
        Assert.True(FloorIsFree());
        Tick();
        Assert.Null(Coordinator.Speeches[0].Session);
    }

    // Threading

    [Fact]
    public void AChangeFromAnotherThreadIsPostedToTheUiThreadAndAppliedThere()
    {
        Start(2);
        Run(1);

        OnAnotherThread(() => Settings.IsHidden = true);

        Assert.All(_windows.Created, window => Assert.True(window.Visible));
        Assert.False(Coordinator.PetsHidden);
        Assert.Equal(1, _ui.Pending);

        _ui.RunPending();

        Assert.True(Coordinator.PetsHidden);
        Assert.All(_windows.Created, window => Assert.False(window.Visible));
    }

    [Fact]
    public void AChangeOnTheUiThreadIsAppliedInTheHandler()
    {
        Start(1);
        Run(1);

        Settings.PetSize = PetSize.Small;

        Assert.Equal(0, _ui.Pending);
        Assert.Equal(PetSize.Small, Coordinator.Size);
    }

    [Fact]
    public void AfterStopAChangeDoesNothing()
    {
        Start(1);
        Run(1);
        Coordinator.Stop();
        var shows = _windows.Created[0].Shows;

        Settings.PetSize = PetSize.Large;
        Settings.IsHidden = true;
        OnAnotherThread(() => Settings.SpeechBubbles = false);
        _ui.RunPending();

        Assert.Equal(PetSize.Medium, Coordinator.Size);
        Assert.Equal(shows, _windows.Created[0].Shows);
    }

    /// <summary>Task 2 review M5: a change posted from another thread before the stop, run after it, does nothing.
    /// </summary>
    [Fact]
    public void AChangePostedBeforeStopAndRunAfterItDoesNothing()
    {
        Start(1);
        Run(1);
        OnAnotherThread(() => Settings.PetSize = PetSize.Large);
        Assert.Equal(1, _ui.Pending);
        var applied = _windows.Created[0].Applied.Count;

        Coordinator.Stop();
        _ui.RunPending();

        Assert.Equal(PetSize.Medium, Coordinator.Size);
        Assert.Equal(applied, _windows.Created[0].Applied.Count);
    }

    // Hygiene (p3-6 approval minor): a dropped welcome forgets its hold on a pending cover

    /// <summary>Two covering windows alternate (the cover stays pending, never decides). A welcome owed then holds for
    /// at most two samples; going away drops it. Back again, the new welcome holds for its own two samples instead of
    /// inheriting the old hold's count.</summary>
    [Fact]
    public void AWelcomeDroppedByGoingAwayForgetsItsHoldOnAPendingCover()
    {
        Start(2);
        Run(2);
        GoAway();
        Watch.Value = FullScreenCover.ForegroundCoversMonitor;
        Watch.Window = 1;
        _platform.Alternating = true;
        Run(3);
        Assert.False(Coordinator.PetsHidden);

        _platform.Idle.Seconds = 0;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        Assert.Contains("presence: the user is back; welcome when the pets show", Log);
        // Away again before the hold ran out.
        _platform.Idle.Seconds = 1000;
        TickUntil(() => Coordinator.Presence!.Current.IsAway);
        Assert.Equal(0, LogCount("now that the pets show"));
        Run(5);
        Assert.False(Coordinator.PetsHidden);

        _platform.Idle.Seconds = 0;
        TickUntil(() => !Coordinator.Presence!.Current.IsAway);
        var samples = Watch.Reads;
        TickUntil(() => LogCount("now that the pets show") > 0, limit: 6, what: "The welcome was never decided.");

        Assert.True(Watch.Reads - samples >= Visibility.HideAfterSameWindow,
            $"The welcome went ahead after {Watch.Reads - samples} sample(s) of a pending cover.");
    }

    // p3 final review M2 and p3-5 m3: who welcomes

    /// <summary>A pet whose speech was turned off after an error cannot say the welcome, so it is not chosen; the
    /// next nearest pet says it.</summary>
    [Fact]
    public void AMutedPetIsNotChosenToWelcome()
    {
        Start(2, demoSpeech: "Hello!");
        Speak();
        var speaker = Coordinator.Speeches.Single(speech => speech.Session is not null).Label;
        _bubbleWindows.ThrowOnApply = true;
        Tick();
        _bubbleWindows.ThrowOnApply = false;
        Assert.DoesNotContain(Coordinator.Speeches, speech => speech.Label == speaker);
        var frame = Pet(speaker).Window.Frame;
        _platform.Pointer.Position = _screens.Primary!.ToPixels(new PointD(frame.MidX, frame.MidY));

        GoAway();
        ComeBack();
        Run(EncounterSession.FloorWait + 3);

        var welcome = Assert.Single(Welcomes);
        Assert.NotEqual(speaker, welcome.Pet);
    }

    /// <summary>A pointer that cannot be read when the user comes back does not lose the welcome: the first pet in
    /// library order says it, as with an unknown pointer.</summary>
    [Fact]
    public void APointerThatThrowsAtTheReturnStillGivesAWelcome()
    {
        Start(2);
        Run(2);
        GoAway();
        // Presence samples once a second: the pointer breaks only in the tick that sees the return.
        var sampled = Now;
        _platform.Idle.Seconds = 0;
        while (Now + 1.0 / 30 - sampled < 1)
        {
            Tick();
        }
        Assert.True(Coordinator.Presence!.Current.IsAway);
        _platform.Pointer.Throws = true;
        Tick();
        _platform.Pointer.Throws = false;
        Assert.False(Coordinator.Presence!.Current.IsAway);
        Run(EncounterSession.FloorWait + 3);

        var welcome = Assert.Single(Welcomes);
        Assert.Equal(_ids[0], welcome.Pet);
        Assert.DoesNotContain("ticker:", Log);
    }

    private static void OnAnotherThread(Action action)
    {
        var thread = new Thread(() => action());
        thread.Start();
        thread.Join();
    }
}

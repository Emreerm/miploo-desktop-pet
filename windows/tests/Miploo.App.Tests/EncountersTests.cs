using Avalonia;
using Avalonia.Controls;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;
using Miploo.Core.Tests;
using PixelRect = Avalonia.PixelRect;
using PointerType = Avalonia.Input.PointerType;
using ScreenPixelPoint = Avalonia.PixelPoint;

namespace Miploo.App.Tests;

/// <summary>Encounters between pets through the real coordinator, controllers, engines, speech and deck, with fake
/// windows, a seeded <see cref="SplitMix64"/> and scripted time.</summary>
public sealed class EncountersTests : IDisposable
{
    private readonly TestLibrary _library = new("miploo-encounters");
    private readonly FakePlatform _platform = new();
    private readonly ManualTickSource _ticks = new();
    private readonly FakePetWindows _windows = new();
    private readonly FakeBubbleWindows _bubbleWindows = new();
    private readonly FakeScreens _screens = new();
    private readonly BubbleResources _bubbles = SpeechBubbles.Bundled();
    private readonly TempDirectory _logRoot = new("miploo-encounters-log");
    private readonly AppLog _log = new();
    /// <summary>Every session seen, with the time it was first seen.</summary>
    private readonly List<(EncounterSession Session, double Start)> _sessions = [];
    /// <summary>The time of the tick on which each session was over (its Finished ran in that tick).</summary>
    private readonly Dictionary<EncounterSession, double> _ends = new(ReferenceEqualityComparer.Instance);
    /// <summary>Every line a pet showed while a session ran: pet id, text, session.</summary>
    private readonly List<(string Pet, string Text, EncounterSession Session)> _lines = [];
    private readonly List<(EncounterSession Session, GreetingExchange Exchange)> _exchanges = [];
    private PetCoordinator? _coordinator;

    public EncountersTests()
    {
        _log.Start(_logRoot.Path);
        _screens.Primary = new ScreenSpace(new PixelRect(0, 0, 1920, 1040), 1.25);
    }

    public bool BubblesOn { get; set; } = true;

    /// <summary>The user is away: the fake idle time is far past the away threshold (or 0 when present).</summary>
    public bool Away
    {
        get => _platform.Idle.Seconds >= PresenceRules.AwayAfter;
        set => _platform.Idle.Seconds = value ? 1000 : 0;
    }

    /// <summary>The language input throws: inside the encounter step (the view reads it), so the step fails.</summary>
    public bool LanguageThrows { get; set; }

    private string Language() => LanguageThrows ? throw new InvalidOperationException("languages broke") : "en";

    private static PresenceWiring AtThreePm => new(new FakeWallClock(new DateTime(2026, 12, 8, 15, 0, 0)));

    /// <summary>Ticks until the presence monitor has read the fake idle time (at most a second).</summary>
    private void TickUntilPresenceIs(bool away)
    {
        for (var tick = 0; Coordinator.Presence!.Current.IsAway != away; tick++)
        {
            Assert.True(tick < 60, "The presence monitor did not sample within two seconds.");
            Tick();
        }
    }

    private PetCoordinator Coordinator => _coordinator ?? throw new InvalidOperationException("Not started.");

    private Encounters Encounters => Coordinator.Encounters!;

    private double Now => _platform.Clock.Seconds;

    public void Dispose()
    {
        _coordinator?.Stop();
        _bubbles.Dispose();
        _library.Dispose();
        _logRoot.Dispose();
    }

    private string Log => File.Exists(Path.Combine(_logRoot.Path, AppLog.FileName))
        ? File.ReadAllText(Path.Combine(_logRoot.Path, AppLog.FileName))
        : "";

    /// <summary>Pets named <paramref name="names"/>, in library order; with <paramref name="meet"/> the first two start
    /// 300 points apart facing each other (<c>--demo-meet</c>).</summary>
    private PetCoordinator Start(string[] names, bool meet = true, bool speech = true, ulong seed = 3,
                                 PresenceWiring? presence = null)
    {
        foreach (var name in names)
        {
            var record = _library.Library.AddPet(name);
            _library.Library.Writing(record.Id, store =>
            {
                TestFrames.Save(store, PetAction.Walk, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
                TestFrames.Save(store, PetAction.Idle, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]);
            });
        }
        var seeds = seed;
        var wiring = speech ? new SpeechWiring(_bubbleWindows, _bubbles, () => BubblesOn, Language) : null;
        _coordinator = new PetCoordinator(_library.Library, _platform, PetSize.Small, _ticks, _windows, _screens,
            _log, () => new SplitMix64(seeds++), wiring,
            new EncounterWiring(new SplitMix64(seed * 101), meet), presence ?? AtThreePm);
        _coordinator.Start(_coordinator.LoadShown());
        return _coordinator;
    }

    private static RgbaImage Frame(int x, int y, int width, int height) =>
        TestFrames.Canvas(20, 16, new Miploo.Core.PixelRect(x, y, width, height));

    private string IdOf(int index) => Coordinator.Controllers[index].Pet.Id;

    private PetController Pet(string id) => Coordinator.Controllers.Single(controller => controller.Pet.Id == id);

    /// <summary>One 30 Hz tick, recording sessions, exchanges and the lines said in them.</summary>
    private void Tick()
    {
        _platform.Clock.Seconds += 1.0 / 30;
        _ticks.Fire();
        if (_sessions.Count > 0 && !_ends.ContainsKey(_sessions[^1].Session)
            && !ReferenceEquals(Coordinator.Encounters?.Session, _sessions[^1].Session))
        {
            _ends[_sessions[^1].Session] = Now;
        }
        if (Coordinator.Encounters?.Session is not { } session)
        {
            return;
        }
        if (_sessions.Count == 0 || !ReferenceEquals(_sessions[^1].Session, session))
        {
            _sessions.Add((session, Now));
        }
        if (Encounters.Exchange is { } exchange && !_exchanges.Any(seen => ReferenceEquals(seen.Session, session)))
        {
            _exchanges.Add((session, exchange));
        }
        foreach (var speech in Coordinator.Speeches)
        {
            if (speech.Session is { } said && !_lines.Any(line => line.Pet == speech.Label && line.Text == said.Text
                    && ReferenceEquals(line.Session, session)))
            {
                _lines.Add((speech.Label, said.Text, session));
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

    /// <summary>Ticks until a session runs; fails after <paramref name="limit"/> seconds.</summary>
    private EncounterSession RunUntilMeeting(double limit = 30)
    {
        for (var tick = 0; tick < limit * 30; tick++)
        {
            Tick();
            if (Encounters.Session is { } session)
            {
                return session;
            }
        }
        throw new InvalidOperationException($"No encounter within {limit} s.");
    }

    /// <summary>Ticks until the session in progress ends; returns the ticks taken.</summary>
    private int RunUntilOver(double limit = EncounterSession.MaxHold + 1)
    {
        for (var tick = 1; tick <= limit * 30; tick++)
        {
            Tick();
            if (Encounters.Session is null)
            {
                return tick;
            }
        }
        throw new InvalidOperationException($"The encounter did not end within {limit} s.");
    }

    /// <summary>Ticks until both pets stand facing each other in the session.</summary>
    private void RunUntilFacing(EncounterSession session)
    {
        for (var tick = 0; tick < 60; tick++)
        {
            if (Pet(session.Left).Snapshot.Encounter == EncounterPhase.Facing
                && Pet(session.Right).Snapshot.Encounter == EncounterPhase.Facing)
            {
                return;
            }
            Tick();
        }
        throw new InvalidOperationException("The pets never stood facing each other.");
    }

    private bool FloorIsFree() => Coordinator.Floor.Arbiter.Claim("probe", Now, Now) && Release();

    private bool Release()
    {
        Coordinator.Floor.Arbiter.Release("probe");
        return true;
    }

    [Fact]
    public void TwoPetsThatComeCloseStopFaceEachOtherExchangeOneGreetingAndWalkOn()
    {
        Start(["Boncuk", "Pamuk"]);

        var session = RunUntilMeeting();
        Assert.Equal(IdOf(0), session.Left);
        Assert.Equal(IdOf(1), session.Right);
        RunUntilFacing(session);
        Assert.Equal(Facing.Right, Pet(session.Left).Snapshot.Facing);
        Assert.Equal(Facing.Left, Pet(session.Right).Snapshot.Facing);
        var standing = (Pet(session.Left).Snapshot.X, Pet(session.Right).Snapshot.X);
        RunUntilOver();

        // One exchange, drawn once: the left pet's opener to the right pet by name, then the right pet's reply.
        var exchange = Assert.Single(_exchanges).Exchange;
        Assert.Equal(
            [(session.Left, exchange.Opener.Text("Pamuk", _bubbles.CanDraw)),
             (session.Right, exchange.Reply.Text("Boncuk", _bubbles.CanDraw))],
            _lines.Select(line => (line.Pet, line.Text)));
        Assert.Equal(standing, (Pet(session.Left).Snapshot.X, Pet(session.Right).Snapshot.X));
        Assert.True(FloorIsFree() || Coordinator.Speeches.Any(speech => speech.Session is not null));

        // Released: no encounter phase, and both walk on, each away from the other.
        Run(EncounterSession.SettleLimit);
        Assert.Null(Pet(session.Left).Snapshot.Encounter);
        Assert.Null(Pet(session.Right).Snapshot.Encounter);
        double? leftMove = null, rightMove = null;
        for (var tick = 0; tick < 30 * 30 && (leftMove is null || rightMove is null); tick++)
        {
            Tick();
            var left = Pet(session.Left).Snapshot.X - standing.Item1;
            var right = Pet(session.Right).Snapshot.X - standing.Item2;
            leftMove ??= left != 0 ? left : null;
            rightMove ??= right != 0 ? right : null;
        }
        Assert.True(leftMove < 0, $"The left pet's first move was {leftMove}.");
        Assert.True(rightMove > 0, $"The right pet's first move was {rightMove}.");
        Assert.Single(_sessions);
    }

    /// <summary><c>--demo-pets 2</c> with <c>--demo-meet</c>: the two sample copies load as two pets placed as the
    /// meet demo places them; without the meet they are spread apart by the spawn layout.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DemoPetsLoadAsSeparatePetsAndMeet(bool meet)
    {
        SamplePet.InstallDemoIfLibraryEmpty(_library.Library, SamplePet.OpenSheet, 2);
        Start([], meet);

        var controllers = Coordinator.Controllers;
        var names = _library.Library.Pets().ToDictionary(record => record.Id, record => record.Name);
        Assert.Equal(["Boncuk", "Pamuk"], controllers.Select(controller => names[controller.Pet.Id]));
        Assert.Equal(2, _windows.Created.Count);
        var midX = _screens.Primary!.VisibleFrame.MidX;
        var xs = controllers.Select(controller => controller.HitRect.MidX).ToArray();
        if (meet)
        {
            Assert.Equal(midX - 150, xs[0], 0.5);
            Assert.Equal(midX + 150, xs[1], 0.5);
            Assert.Equal(Facing.Right, controllers[0].Snapshot.Facing);
            Assert.Equal(Facing.Left, controllers[1].Snapshot.Facing);
            RunUntilMeeting(limit: 240);
        }
        else
        {
            Assert.True(Math.Abs(xs[0] - xs[1]) > controllers[0].HitRect.Width, $"Spawned at {xs[0]} and {xs[1]}.");
        }
    }

    [Fact]
    public void AThirdPetIsNotPulledIn()
    {
        Start(["Boncuk", "Pamuk", "Tarçın"]);

        var session = RunUntilMeeting();
        var third = Coordinator.Controllers.Select(controller => controller.Pet.Id)
            .Single(id => id != session.Left && id != session.Right);
        for (var tick = 0; Encounters.Session is not null; tick++)
        {
            Assert.True(tick < 30 * 10, "The encounter did not end.");
            Assert.Null(Pet(third).Snapshot.Encounter);
            Assert.DoesNotContain(_lines, line => line.Pet == third);
            Tick();
        }
    }

    [Fact]
    public void PairAndPetCooldownsHoldAndTheOneDeckDoesNotRepeat()
    {
        // A narrow work area keeps three pets close together, so they meet as often as the cooldowns allow.
        _screens.Primary = new ScreenSpace(new PixelRect(0, 0, 330, 1040), 1.0);
        Start(["Boncuk", "Pamuk", "Tarçın"], meet: false);

        Run(900);

        Assert.True(_sessions.Count >= 4, $"Only {_sessions.Count} encounters in 15 minutes.");
        for (var index = 0; index < _sessions.Count; index++)
        {
            for (var later = index + 1; later < _sessions.Count; later++)
            {
                var a = _sessions[index].Session;
                var (b, bStart) = _sessions[later];
                // Only a session that greeted records a cooldown, and it does so when it is over (Swift :112-113).
                if (!_lines.Any(line => ReferenceEquals(line.Session, a)) || !_ends.TryGetValue(a, out var aEnd))
                {
                    continue;
                }
                var pairA = new[] { a.Left, a.Right }.Order(StringComparer.Ordinal).ToArray();
                var pairB = new[] { b.Left, b.Right }.Order(StringComparer.Ordinal).ToArray();
                if (pairA.SequenceEqual(pairB))
                {
                    Assert.True(bStart - aEnd >= EncounterRules.PairCooldown,
                        $"The pair met again {bStart - aEnd:F1} s after its greeting ended.");
                }
                if (pairA.Intersect(pairB).Any())
                {
                    Assert.True(bStart - aEnd >= EncounterRules.PetCooldown,
                        $"A pet met again {bStart - aEnd:F1} s after its greeting ended.");
                }
            }
        }
        var ids = _exchanges.Select(seen => seen.Exchange.Id).ToList();
        Assert.True(ids.Count >= 4, $"Only {ids.Count} exchanges were drawn.");
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void ANameWithEmojiFallsBackToTheUnnamedLine()
    {
        Start(["Boncuk", "Bo🐶"]);
        Assert.False(_bubbles.CanDraw("Bo🐶"));

        var session = RunUntilMeeting();
        RunUntilOver();

        var exchange = Assert.Single(_exchanges).Exchange;
        var opener = Assert.Single(_lines, line => line.Pet == session.Left);
        Assert.Equal(exchange.Opener.Unnamed, opener.Text);
        var reply = Assert.Single(_lines, line => line.Pet == session.Right);
        Assert.Equal(exchange.Reply.Text("Boncuk", _bubbles.CanDraw), reply.Text);
    }

    [Fact]
    public void TheGreetingWaitsForAnotherPetsBubbleAndIsSaidOnceTheFloorIsFree()
    {
        Start(["Boncuk", "Pamuk", "Tarçın"]);
        var session = RunUntilMeeting();
        var third = Coordinator.Controllers.Select(controller => controller.Pet.Id)
            .Single(id => id != session.Left && id != session.Right);
        var busy = Coordinator.Say(third, SpeechEvent.Greeting, ["Hi"]);
        Assert.NotNull(busy);

        double? openerAt = null;
        for (var tick = 0; Encounters.Session is not null; tick++)
        {
            Assert.True(tick < 30 * 10, "The encounter did not end.");
            Tick();
            openerAt ??= _lines.Any(line => line.Pet == session.Left) ? Now : null;
        }

        // Nothing is said over the other pet's bubble; the opener comes once it closed, within FloorWait of asking.
        Assert.NotNull(openerAt);
        Assert.True(openerAt >= busy.Value.End, $"The opener came at {openerAt}, before the bubble ended at {busy.Value.End}.");
        Assert.Single(_lines, line => line.Pet == session.Left);
        Assert.Single(_lines, line => line.Pet == session.Right);
    }

    [Fact]
    public void WithBubblesOffThePetsStillStopFaceAndLeaveAndNothingIsSaid()
    {
        BubblesOn = false;
        Start(["Boncuk", "Pamuk"]);

        var session = RunUntilMeeting();
        var start = Now;
        RunUntilFacing(session);
        RunUntilOver();

        // Both bubbles are skipped at once; the pets stand facing for QuietHold (1.2 s) from settling.
        Assert.InRange(Now - start, 1.2, EncounterSession.SettleLimit + 1.2 + 0.1);
        Assert.Empty(_bubbleWindows.Created);
        Assert.Empty(_exchanges);
        Assert.Empty(_lines);
        // A skipped greeting still counts: the pair cools down.
        Assert.Null(Encounters.Rules.Pair(
            [new EncounterCandidate(session.Left, 0, 10, true), new EncounterCandidate(session.Right, 12, 20, true)],
            Now, isUserAway: false));
        Run(EncounterSession.SettleLimit);
        Assert.Null(Pet(session.Left).Snapshot.Encounter);
        Assert.Null(Pet(session.Right).Snapshot.Encounter);
    }

    [Fact]
    public void WithoutSpeechTheEncounterIsQuietAndDoesNotHang()
    {
        Start(["Boncuk", "Pamuk"], speech: false);

        var session = RunUntilMeeting();
        RunUntilOver(EncounterSession.SettleLimit + 1.5);

        Assert.Empty(_exchanges);
        Run(EncounterSession.SettleLimit);
        Assert.Null(Pet(session.Left).Snapshot.Encounter);
        Assert.Null(Pet(session.Right).Snapshot.Encounter);
    }

    [Fact]
    public void BadBubbleResourcesDoNotHangTheEncounter()
    {
        using var broken = new BubbleResources(() => throw new InvalidDataException("no sprite"));
        foreach (var name in new[] { "Boncuk", "Pamuk" })
        {
            var record = _library.Library.AddPet(name);
            _library.Library.Writing(record.Id, store =>
                TestFrames.Save(store, PetAction.Walk, [Frame(4, 4, 12, 10), Frame(4, 3, 12, 11)]));
        }
        _coordinator = new PetCoordinator(_library.Library, _platform, PetSize.Small, _ticks, _windows, _screens,
            _log, () => new SplitMix64(3), new SpeechWiring(_bubbleWindows, broken, () => true, () => "en"),
            new EncounterWiring(new SplitMix64(7), DemoMeet: true), AtThreePm);
        _coordinator.Start(_coordinator.LoadShown());

        var session = RunUntilMeeting();
        // Both lines are asked for and refused; the session moves on and ends after the quiet hold.
        RunUntilOver(EncounterSession.SettleLimit + 1.5);

        Assert.Empty(_bubbleWindows.Created);
        Assert.Empty(_lines);
        Run(EncounterSession.SettleLimit);
        Assert.Null(Pet(session.Left).Snapshot.Encounter);
        Assert.Null(Pet(session.Right).Snapshot.Encounter);
    }

    [Fact]
    public void APetFailingMidEncounterReleasesTheOtherAndFreesTheFloorInTheSameTick()
    {
        Start(["Boncuk", "Pamuk"]);
        var session = RunUntilMeeting();
        RunUntilFacing(session);
        // Until the left pet says its greeting, so it holds the floor when it fails.
        for (var tick = 0; !_lines.Any() && tick < 90; tick++)
        {
            Tick();
        }
        Assert.True(Coordinator.Floor.Arbiter.Holds(session.Left, Now));
        var other = Pet(session.Right);

        _windows.Created.Single(window => window.Controller.Pet.Id == session.Left).ThrowOnApply = true;
        while (Coordinator.Controllers.Any(controller => controller.Pet.Id == session.Left))
        {
            Assert.NotNull(Encounters.Session);
            Tick();
        }

        // The tick that hid the failing pet ended the session, released the other pet and freed the floor.
        Assert.Null(Encounters.Session);
        Assert.False(Coordinator.Floor.Arbiter.Holds(session.Left, Now));
        Assert.True(FloorIsFree());
        Run(EncounterSession.SettleLimit);
        Assert.Null(other.Snapshot.Encounter);
        Assert.Contains("hidden after an error", Log);
    }

    /// <summary>p3-5 review I2: the deck draws at the presence hour (here <c>--demo-hour 8</c> while the wall clock
    /// says 15:00), the one hour source. Seed 14 deals a morning-only exchange first.</summary>
    [Fact]
    public void TheDeckDrawsAtThePresenceHour()
    {
        Start(["Boncuk", "Pamuk"], seed: 14, presence: new PresenceWiring(
            new FakeWallClock(new DateTime(2026, 12, 8, 15, 0, 0)), new PresenceDemo(null, null, 8)));
        RunUntilMeeting();
        RunUntilOver();

        var exchange = Assert.Single(_exchanges).Exchange;
        Assert.True(exchange.IsEligible(8));
        Assert.False(exchange.IsEligible(15), $"{exchange.Id} is not limited to the morning");
        // And it was said.
        Assert.Contains(_lines, line => line.Text == exchange.Reply.Unnamed);
    }

    /// <summary>p3-5 review I1 (Task 5 must #5): Swift <c>afterTick</c> says the pending welcome before it steps the
    /// encounters, so on the tick the floor frees, with a welcome pending and a greeting waiting to open, the welcome
    /// is said and the greeting waits for it. The pair (<c>--demo-meet</c>) would meet at 1.6 s; the user is away from
    /// about 1 s to 2 s, so they meet on the return, while a third pet's claim holds the floor until 1.9 s after it.
    /// </summary>
    [Fact]
    public void OnTheTickTheFloorFreesTheWelcomeGoesBeforeTheGreeting()
    {
        Start(["Boncuk", "Pamuk", "Zeytin"]);
        var third = IdOf(2);
        var near = Pet(IdOf(0)).Window.Frame;
        _platform.Pointer.Position = _screens.Primary!.ToPixels(new PointD(near.MidX, near.MaxY + 150));
        Away = true;
        TickUntilPresenceIs(away: true);
        Assert.Null(Encounters.Session);
        Assert.True(Coordinator.Floor.Arbiter.Claim(third, Now, Now + 100));
        Away = false;
        TickUntilPresenceIs(away: false);
        var back = Now;
        Coordinator.Floor.Arbiter.Release(third);
        Assert.True(Coordinator.Floor.Arbiter.Claim(third, Now, back + 1.9));

        var said = new List<(string Pet, SpeechSession Session, double At)>();
        for (var tick = 0; tick < 6 * 30; tick++)
        {
            Tick();
            foreach (var speech in Coordinator.Speeches)
            {
                if (speech.Session is { } session && !said.Any(line => line.Pet == speech.Label && line.Session == session))
                {
                    said.Add((speech.Label, session, Now));
                }
            }
        }

        // The pair met on the return and was waiting to open when the floor freed.
        Assert.Contains(_sessions, seen => seen.Start >= back && seen.Start <= back + 0.6);
        var welcome = Assert.Single(said, line => line.Session.Event == SpeechEvent.WelcomedBack);
        Assert.Equal(IdOf(0), welcome.Pet);
        Assert.InRange(welcome.At, back + 1.9, back + EncounterSession.FloorWait);
        Assert.All(said.Where(line => line.Session.Event is SpeechEvent.Greeting or SpeechEvent.GreetingReply),
            line => Assert.True(line.At > welcome.At, $"{line.Session.Event} at {line.At - back:F2} s"));
    }

    [Fact]
    public void DraggingEitherPetEndsTheEncounterInTheSameTick()
    {
        Start(["Boncuk", "Pamuk"]);
        var session = RunUntilMeeting();
        RunUntilFacing(session);
        var held = Pet(session.Right);
        var other = Pet(session.Left);

        var space = _screens.Primary!;
        var grab = space.ToPixels(new PointD(held.HitRect.MidX, held.HitRect.MidY));
        _platform.Pointer.Position = grab;
        _platform.Pointer.AnyButtonDown = true;
        held.PointerPressed(grab);
        held.PointerMoved(new ScreenPixelPoint(grab.X + 40, grab.Y - 60));
        Assert.True(held.IsDragging);
        Tick();

        Assert.Null(Encounters.Session);
        Run(EncounterSession.SettleLimit);
        Assert.Null(other.Snapshot.Encounter);
        Assert.Null(held.Snapshot.Encounter);
        // A held pet is no candidate: no new encounter while it is dragged.
        Run(3);
        Assert.Single(_sessions);
    }

    [Fact]
    public void APressAloneDoesNotEndTheEncounterAsOnTheMacAndItStillEndsWithinMaxHold()
    {
        Start(["Boncuk", "Pamuk"]);
        var session = RunUntilMeeting();
        var start = Now;
        RunUntilFacing(session);
        var held = Pet(session.Left);
        var grab = _screens.Primary!.ToPixels(new PointD(held.HitRect.MidX, held.HitRect.MidY));
        _platform.Pointer.Position = grab;
        _platform.Pointer.AnyButtonDown = true;
        held.PointerPressed(grab);
        Tick();
        Assert.Same(session, Encounters.Session);

        RunUntilOver();
        Assert.True(Now - start <= EncounterSession.MaxHold + 0.05);
    }

    [Fact]
    public void NoEncounterStartsWhileTheUserIsAwayAndAwayEndsOneInProgress()
    {
        Away = true;
        Start(["Boncuk", "Pamuk"]);
        Run(30);
        Assert.Empty(_sessions);

        Away = false;
        var session = RunUntilMeeting(limit: 600);
        RunUntilFacing(session);
        Away = true;
        TickUntilPresenceIs(away: true);

        // The tick that read the user away ended the session.
        Assert.Null(Encounters.Session);
        Run(60);
        Assert.Single(_sessions);
        Run(EncounterSession.SettleLimit);
        Assert.Null(Pet(session.Left).Snapshot.Encounter);
        Assert.Null(Pet(session.Right).Snapshot.Encounter);
    }

    [Fact]
    public void AnErrorInTheEncounterStepReleasesBothPetsLogsOnceAndThePetsWalkOn()
    {
        Start(["Boncuk", "Pamuk"]);
        var session = RunUntilMeeting();
        RunUntilFacing(session);

        LanguageThrows = true;
        // The language source is read at most once a second (p3 final review I1); the read that throws also turns the
        // pets' speech off before the encounter step reads it again and is abandoned.
        _platform.Clock.Seconds += PetCoordinator.LanguageInterval;
        Tick();
        LanguageThrows = false;
        Assert.Null(Encounters.Session);
        Run(20);

        Assert.Null(Pet(session.Left).Snapshot.Encounter);
        Assert.Null(Pet(session.Right).Snapshot.Encounter);
        Assert.Equal(2, Coordinator.Controllers.Count);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(Log, "greeting abandoned after an error"));
    }

    /// <summary>An abandoned session records the pair's cooldown, so an error cannot make the same two pets meet
    /// again and again (a Windows-only path: the Mac session cannot fail).</summary>
    [Fact]
    public void AnAbandonedPairDoesNotMeetAgainBeforeItsCooldown()
    {
        Start(["Boncuk", "Pamuk"]);
        var session = RunUntilMeeting();
        RunUntilFacing(session);
        LanguageThrows = true;
        // The language source is read at most once a second (p3 final review I1); the read that throws also turns the
        // pets' speech off before the encounter step reads it again and is abandoned.
        _platform.Clock.Seconds += PetCoordinator.LanguageInterval;
        Tick();
        LanguageThrows = false;
        var abandoned = Now;

        Run(EncounterRules.PetCooldown - 1);

        Assert.Single(_sessions);
        Assert.True(Now - abandoned < EncounterRules.PetCooldown);
    }

    /// <summary>Phases after the first line (m-1): the right pet failing while it holds the reply, and either pet
    /// failing in the quiet hold (bubbles off) or while the pair settles. The session ends, the other pet is released
    /// within <see cref="EncounterSession.SettleLimit"/>, the floor is free and no bubble of the failed pet stays.</summary>
    [Theory]
    [InlineData("settling")]
    [InlineData("reply")]
    [InlineData("quiet hold")]
    public void APetFailingInALaterPhaseReleasesTheOther(string phase)
    {
        BubblesOn = phase != "quiet hold";
        Start(["Boncuk", "Pamuk"]);
        var session = RunUntilMeeting();
        var failing = phase == "settling" ? session.Left : session.Right;
        if (phase == "reply")
        {
            for (var tick = 0; !_lines.Any(line => line.Pet == session.Right) && tick < 300; tick++)
            {
                Tick();
            }
            Assert.True(Coordinator.Floor.Arbiter.Holds(session.Right, Now), "The right pet is not saying its reply.");
        }
        else if (phase == "quiet hold")
        {
            RunUntilFacing(session);
            Assert.Same(session, Encounters.Session);
        }
        var other = Pet(failing == session.Left ? session.Right : session.Left);

        _windows.Created.Single(window => window.Controller.Pet.Id == failing).ThrowOnApply = true;
        for (var tick = 0; Coordinator.Controllers.Any(controller => controller.Pet.Id == failing); tick++)
        {
            Assert.True(tick < 300, "The failing pet was never removed.");
            Tick();
        }

        Assert.Null(Encounters.Session);
        Assert.True(FloorIsFree());
        Assert.DoesNotContain(Coordinator.Speeches, speech => speech.Label == failing);
        Run(EncounterSession.SettleLimit);
        Assert.Null(other.Snapshot.Encounter);
        Assert.Contains("hidden after an error", Log);
    }

    /// <summary>Swift :58: a pet the user is pressing or dragging is no candidate for a new pair, and is one again once
    /// let go. A fresh <see cref="Encounters"/> each step, so no cooldown is involved.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APressedOrDraggedPetJoinsNoNewPairUntilLetGo(bool drag)
    {
        Start(["Boncuk", "Pamuk"]);
        RunUntilMeeting();
        RunUntilOver();
        var pets = Coordinator.Controllers
            .Select(controller => new EncounterPet(controller.Pet.Id, controller, null, IsShown: true)).ToArray();
        EncounterView View() => new(pets, _screens.Primary!, false, false, "en", 15, _ => true,
            new Dictionary<string, string>(), new SpeechFloor(), (_, _, _) => null);
        bool Pairs()
        {
            var probe = new Encounters(new SplitMix64(1));
            probe.Step(Now, View());
            var paired = probe.Session is not null;
            // The session's first step began both engines' holds: end them, so the next probe sees free pets.
            probe.Abandon(pets, Now);
            return paired;
        }
        Assert.True(Pairs(), "The two pets should pair when nobody holds them.");

        var held = Coordinator.Controllers[0];
        var grab = _screens.Primary!.ToPixels(new PointD(held.HitRect.MidX, held.HitRect.MidY));
        _platform.Pointer.Position = grab;
        _platform.Pointer.AnyButtonDown = true;
        held.PointerPressed(grab);
        if (drag)
        {
            held.PointerMoved(new ScreenPixelPoint(grab.X + 40, grab.Y));
            held.PointerMoved(grab);
            Assert.True(held.IsDragging);
        }
        else
        {
            Assert.True(held.IsPressed);
        }
        Assert.True(held.Engine.CanEncounter || drag, "A press alone leaves the engine free to greet.");
        Assert.False(Pairs(), drag ? "A dragged pet joined a new pair." : "A pressed pet joined a new pair.");

        _platform.Pointer.AnyButtonDown = false;
        held.PointerReleased(grab);
        // A dropped pet lands where it was let go (on the floor here) and is placed at once.
        for (var tick = 0; !held.Engine.CanEncounter && tick < 90; tick++)
        {
            Tick();
        }
        Assert.False(held.IsPressed || held.IsDragging);
        Assert.True(Pairs(), "The pet should pair again once let go.");
    }

    [Fact]
    public void StoppingTheCoordinatorForgetsTheEncounter()
    {
        Start(["Boncuk", "Pamuk"]);
        RunUntilMeeting();

        Coordinator.Stop();

        Assert.Null(Encounters.Session);
        Assert.True(FloorIsFree());
    }

    [Fact]
    public void CandidatesExcludePetsThatAreNotShownOrNotOnTheFloor()
    {
        Start(["Boncuk", "Pamuk"]);
        RunUntilMeeting();
        RunUntilOver();
        var pets = Coordinator.Controllers
            .Select(controller => new EncounterPet(controller.Pet.Id, controller, null, IsShown: true)).ToArray();
        var probe = new Encounters(new SplitMix64(1));
        EncounterView View(IReadOnlyList<EncounterPet> shown, ScreenSpace floor) => new(shown, floor, false, false,
            "en", 15, _ => true, new Dictionary<string, string>(), new SpeechFloor(), (_, _, _) => null);

        // Off the floor: a work area far to the right of both pets.
        probe.Step(Now, View(pets, new ScreenSpace(new PixelRect(10_000, 0, 1920, 1040), 1.25)));
        Assert.Null(probe.Session);
        // Not shown.
        probe.Step(Now, View([pets[0], pets[1] with { IsShown = false }], _screens.Primary!));
        Assert.Null(probe.Session);
        // Shown and on the floor: they pair (the coordinator's own cooldowns are not this instance's).
        probe.Step(Now, View(pets, _screens.Primary!));
        Assert.NotNull(probe.Session);
    }

    private sealed class FakePlatform : IPlatform
    {
        public IWindowStyler Windows { get; } = new FakeStyler();
        public MovablePointer Pointer { get; } = new();
        IPointer IPlatform.Pointer => Pointer;
        public ManualClock Clock { get; } = new() { Seconds = 100 };
        IMonotonicClock IPlatform.Clock => Clock;
        public FakeIdleTime Idle { get; } = new();
        IIdleTime IPlatform.IdleTime => Idle;
        public ISingleInstance SingleInstance => throw new NotSupportedException();
        public IReadOnlyList<string> PreferredUiLanguages() => [];
        public string DescribeGraphics() => "";
    }

    private sealed class FakeStyler : IWindowStyler
    {
        public void MakeOverlay(Window window, OverlayKind kind)
        {
        }

        public void SetClickThrough(Window window, bool passThrough)
        {
        }

        public void SetHitArea(Window window, PixelRect? area)
        {
        }
    }

    private sealed class MovablePointer : IPointer
    {
        public PixelPoint? Position { get; set; } = new PixelPoint(-10_000, -10_000);
        public bool AnyButtonDown { get; set; }
    }

    private sealed class FakeScreens : IScreenSource
    {
        public ScreenSpace? Primary { get; set; }

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class FakePetWindows : IPetWindowFactory
    {
        public List<FakePetWindow> Created { get; } = [];

        public IPetWindow Create(PetController controller, Action<Exception> onFailure)
        {
            var window = new FakePetWindow(controller);
            Created.Add(window);
            return window;
        }
    }

    private sealed class FakePetWindow(PetController controller) : IPetWindow
    {
        public PetController Controller { get; } = controller;
        public bool ThrowOnApply { get; set; }
        public PointerType? HeldPointer => null;

        public void DropStalePress()
        {
        }

        public void ShowPet() => Apply(Controller.Frame);

        public void HidePet()
        {
        }

        public void Apply(PetFrame frame)
        {
            if (ThrowOnApply)
            {
                throw new InvalidOperationException("window gone");
            }
        }

        public void ClosePet()
        {
        }
    }

    private sealed class FakeBubbleWindows : IBubbleWindowFactory
    {
        public List<FakeBubbleWindow> Created { get; } = [];

        public IBubbleWindow Create(PetSpeech speech, Action<Exception> onFailure)
        {
            var window = new FakeBubbleWindow();
            Created.Add(window);
            return window;
        }
    }

    private sealed class FakeBubbleWindow : IBubbleWindow
    {
        public void Apply(BubbleFrame? frame)
        {
        }

        public void CloseBubble()
        {
        }
    }
}

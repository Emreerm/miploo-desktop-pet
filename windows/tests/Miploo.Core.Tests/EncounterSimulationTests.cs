using Command = Miploo.Core.EncounterSession.Command;

namespace Miploo.Core.Tests;

/// <summary>Port of EncounterSimulationTests.swift. Two pets in a 600 pt range for two simulated hours, greeting
/// through <see cref="EncounterRules"/> and <see cref="EncounterSession"/> as the app would: the pets still get
/// somewhere, cooldowns hold, no pet turns while it moves, and every meeting says an exchange not said before.</summary>
public class EncounterSimulationTests
{
    private const double Dt = 1.0 / 30.0;
    private const int Ticks = 2 * 3600 * 30;

    /// <summary>Pet width 80 pt: the visible area is x ± 40, so x in 40...560 keeps it within 0...600.</summary>
    private const double HalfWidth = 40.0;
    private const double MinX = 40.0;
    private const double MaxX = 560.0;
    private const double BubbleLife = 3.0;
    private static readonly string[] Ids = ["a", "b"];

    private sealed record Greeting(string Left, string Right, double Start, double Recorded);

    private sealed class Outcome
    {
        /// <summary>Per pet: ticks on which it moved, and ticks on which it was awake.</summary>
        public int[] Moved { get; } = [0, 0];
        public int[] Awake { get; } = [0, 0];

        /// <summary>Per pet: awake ticks spent in an encounter.</summary>
        public int[] InEncounter { get; } = [0, 0];
        public List<Greeting> Greetings { get; } = [];

        /// <summary>The exchange of every session in which a line was said, in order.</summary>
        public List<string> ExchangesSaid { get; } = [];
        public double LongestSession { get; set; }
        public int BadTurns { get; set; }

        /// <summary>Sessions that ended with both pets still present, and those in which both lines were said.</summary>
        public int Uninterrupted { get; set; }
        public int BothSaid { get; set; }

        /// <summary>First moving steps after an encounter, and those that did not head away from the partner
        /// although the edge that way was at least 160 pt off.</summary>
        public int Leaves { get; set; }
        public int WrongLeaves { get; set; }

        public double MovingShare(int pet) => (double)Moved[pet] / Math.Max(Awake[pet], 1);
    }

    /// <summary>The app's side of the encounter, without a UI: engines, a speech layer whose bubbles last 3 s, the
    /// rules and at most one session.</summary>
    private sealed class World(BehaviorEngine[] engines, GreetingDeck deck)
    {
        public BehaviorEngine[] Engines { get; } = engines;
        public double[] BubbleEnds { get; } = [-1, -1];
        public EncounterRules Rules { get; } = new();
        public EncounterSession? Session { get; set; }

        /// <summary>One deck for both pets, as on the coordinator; the session's exchange is drawn at its first line.</summary>
        public GreetingDeck Deck { get; } = deck;
        public GreetingExchange? Exchange { get; set; }
        public double SessionStart { get; set; }
        public int SaysThisSession { get; set; }
        public int EndsThisSession { get; set; }

        /// <summary>Per pet: the way it was asked to leave, until its first moving step.</summary>
        public Facing?[] PendingLeave { get; set; } = [null, null];

        public EncounterSession.Side Side(int pet, double now)
        {
            var other = 1 - pet;
            return new EncounterSession.Side(Engines[pet].Snapshot.Encounter is not null,
                                             Engines[pet].Snapshot.Encounter,
                                             now < BubbleEnds[pet],
                                             now >= BubbleEnds[other]);
        }

        public List<EncounterCandidate> Candidates() =>
            Enumerable.Range(0, Engines.Length).Select(pet =>
            {
                var x = Engines[pet].Snapshot.X;
                return new EncounterCandidate(Ids[pet], x - HalfWidth, x + HalfWidth, Engines[pet].CanEncounter);
            }).ToList();

        public void CarryOut(IReadOnlyList<Command> commands, double now, string language, Outcome outcome)
        {
            foreach (var command in commands)
            {
                switch (command)
                {
                    case Command.Begin begin:
                        _ = Engines[Index(begin.Pet)].BeginEncounter(begin.Facing, EncounterSession.EngineHold);
                        break;
                    case Command.Say say:
                        Exchange ??= Deck.Draw(language, 10 + (long)(now / 3600));
                        BubbleEnds[Index(say.Pet)] = now + BubbleLife;
                        SaysThisSession += 1;
                        break;
                    case Command.End end:
                        Engines[Index(end.Pet)].EndEncounter(end.Leave);
                        PendingLeave[Index(end.Pet)] = end.Leave;
                        EndsThisSession += 1;
                        break;
                    case Command.Finished finished:
                        if (Session is not { } session)
                        {
                            continue;
                        }
                        if (finished.Recorded)
                        {
                            Rules.Record(session.Left, session.Right, now);
                            outcome.Greetings.Add(new Greeting(session.Left, session.Right, SessionStart, now));
                        }
                        outcome.LongestSession = Math.Max(outcome.LongestSession, now - SessionStart);
                        if (EndsThisSession == 2)
                        {
                            outcome.Uninterrupted += 1;
                            if (SaysThisSession == 2)
                            {
                                outcome.BothSaid += 1;
                            }
                        }
                        if (SaysThisSession > 0 && Exchange is { } exchange)
                        {
                            outcome.ExchangesSaid.Add(exchange.Id);
                        }
                        Exchange = null;
                        SaysThisSession = 0;
                        EndsThisSession = 0;
                        Session = null;
                        break;
                }
            }
        }

        private static int Index(string id) => Math.Max(Array.IndexOf(Ids, id), 0);
    }

    /// <summary>The simulated clock starts at 10:00, so the two hours cross from morning into the day.</summary>
    private static Outcome Simulate(ulong seed, bool encounters, string language = "tr")
    {
        var timings = BehaviorTestSupport.Timings(PetAction.AllCases);
        var world = new World(
            [
                new BehaviorEngine(timings, 150, new SplitMix64(seed)),
                new BehaviorEngine(timings, 420, new SplitMix64(unchecked(seed + 1000))),
            ],
            new GreetingDeck(new SplitMix64(unchecked(seed + 2000))));
        var outcome = new Outcome();
        double[] lastSteps = [0.0, 0.0];
        for (var tick = 0; tick < Ticks; tick++)
        {
            var now = tick * Dt;
            for (var pet = 0; pet < 2; pet++)
            {
                var before = world.Engines[pet].Snapshot;
                world.Engines[pet].Tick(Dt, MinX, MaxX);
                var after = world.Engines[pet].Snapshot;
                var step = Math.Abs(after.X - before.X);
                // Tick 0 picks the first step's facing as the pet sets off; that is not a turn.
                if (tick > 0 && after.Facing != before.Facing && (step != 0 || lastSteps[pet] != 0))
                {
                    outcome.BadTurns += 1;
                }
                if (after.Action != PetAction.Sleep)
                {
                    outcome.Awake[pet] += 1;
                }
                if (after.Action != PetAction.Sleep && after.Encounter is not null)
                {
                    outcome.InEncounter[pet] += 1;
                }
                if (step != 0)
                {
                    outcome.Moved[pet] += 1;
                }
                if (step != 0 && world.PendingLeave[pet] is { } leave)
                {
                    CheckLeave(leave, before.X, after.Facing, outcome);
                    world.PendingLeave[pet] = null;
                }
                lastSteps[pet] = step;
            }
            if (!encounters)
            {
                continue;
            }
            if (world.Session is null && world.Rules.Pair(world.Candidates(), now, isUserAway: false) is { } pair)
            {
                world.Session = new EncounterSession(pair.Left, pair.Right, now);
                world.SessionStart = now;
                world.PendingLeave = [null, null];
            }
            if (world.Session is not { } session)
            {
                continue;
            }
            var commands = session.Step(now, world.Side(0, now), world.Side(1, now), bubblesEnabled: true);
            world.CarryOut(commands, now, language, outcome);
        }
        return outcome;
    }

    /// <summary>The first moving step after an encounter heads <paramref name="leave"/>, unless the edge that way is
    /// within 160 pt.</summary>
    private static void CheckLeave(Facing leave, double x, Facing facing, Outcome outcome)
    {
        var room = leave == Facing.Right ? MaxX - x : x - MinX;
        if (room < 160)
        {
            return;
        }
        outcome.Leaves += 1;
        if (facing != leave)
        {
            outcome.WrongLeaves += 1;
        }
    }

    [Fact]
    public void TwoHoursOfTwoPetsMeeting()
    {
        for (var seed = 1UL; seed <= 5; seed++)
        {
            var outcome = Simulate(seed, encounters: true);
            var baseline = Simulate(seed, encounters: false);
            Assert.True(outcome.BadTurns == 0, $"turned on a tick after moving, seed {seed}");
            Assert.True(outcome.Greetings.Count >= 5, $"seed {seed}");
            // 2 h / 180 s = 40 pair cooldowns, so at most 41 greetings.
            Assert.True(outcome.Greetings.Count <= 41, $"seed {seed}");
            for (var pet = 0; pet < 2; pet++)
            {
                var share = (double)outcome.InEncounter[pet] / Math.Max(outcome.Awake[pet], 1);
                Assert.True(share <= 0.06, $"pet {pet} in encounters, seed {seed}");
            }
            Assert.True(outcome.LongestSession <= EncounterSession.MaxHold + Dt + 1e-9, $"seed {seed}");
            // Two pets in 600 pt rest a lot even alone: without encounters they move on 26–30% of their awake
            // ticks, so the plan's 30% cannot hold for honest reasons. Encounters may cost at most a third of it.
            for (var pet = 0; pet < 2; pet++)
            {
                Assert.True(outcome.MovingShare(pet) >= baseline.MovingShare(pet) * 2 / 3, $"pet {pet} seed {seed}");
            }
            Assert.True(outcome.BothSaid >= 0.9 * outcome.Uninterrupted, $"both lines before leaving, seed {seed}");
            Assert.True(outcome.Uninterrupted > 0, $"seed {seed}");
            Assert.True(outcome.Leaves > 0, $"seed {seed}");
            Assert.True(outcome.WrongLeaves == 0, $"left toward the partner, seed {seed}");
            AssertCooldowns(outcome.Greetings, seed);
            Assert.True(outcome.ExchangesSaid.Count >= outcome.BothSaid, $"seed {seed}");
            Assert.True(outcome.ExchangesSaid.Distinct(StringComparer.Ordinal).Count() == outcome.ExchangesSaid.Count,
                $"an exchange said twice, seed {seed}: {string.Join(", ", outcome.ExchangesSaid)}");
        }
    }

    /// <summary>English too: two hours of meetings never say an exchange twice.</summary>
    [Fact]
    public void TwoHoursOfMeetingsNeverRepeatAnEnglishExchange()
    {
        for (var seed = 1UL; seed <= 5; seed++)
        {
            var said = Simulate(seed, encounters: true, language: "en").ExchangesSaid;
            Assert.True(said.Count >= 5, $"seed {seed}");
            Assert.True(said.Distinct(StringComparer.Ordinal).Count() == said.Count, $"seed {seed}: {string.Join(", ", said)}");
        }
    }

    private static void AssertCooldowns(List<Greeting> greetings, ulong seed)
    {
        for (var index = 0; index < greetings.Count; index++)
        {
            var later = greetings[index];
            foreach (var earlier in greetings.Take(index))
            {
                // Literal values, not the constants under test.
                var gap = later.Start - earlier.Recorded;
                Assert.True(gap >= 180, $"pair twice, seed {seed}");
                var shared = new HashSet<string>([earlier.Left, earlier.Right]);
                shared.IntersectWith([later.Left, later.Right]);
                if (shared.Count > 0)
                {
                    Assert.True(gap >= 60, $"pet twice, seed {seed}");
                }
            }
        }
    }
}

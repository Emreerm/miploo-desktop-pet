using System.Globalization;
using System.Text;
using EncounterCommand = Miploo.Core.EncounterSession.Command;
using TourCommand = Miploo.Core.TourScript.Command;

namespace Miploo.Core.Tests;

/// <summary>Draw-for-draw parity with the unmodified Swift encounter and tour unit.
///
/// How the digest was produced (2026-12-08): the Swift files EncounterRules, EncounterSession, TourScript and
/// TourLines from Sources/ScreenPetCore, plus what they and the simulation need (SpeechEvent, SpeechLines,
/// SpeechLines+DayPart, SpeechLines+Greeting, GreetingExchange, GreetingExchanges+English, GreetingExchanges+Turkish,
/// GreetingDeck, DayPart, PetAction, BehaviorSnapshot, Routine, L10n, L10n+Tour, AppLanguage, BehaviorEngine,
/// BehaviorEngine+Presence, BehaviorEngine+Encounter, SpeedRamp, ActionTiming), were compiled unchanged with
/// <c>swiftc -O</c> together with a main.swift running exactly the script in <see cref="Script"/> (same SplitMix64 as
/// BehaviorEngineTests.swift, same line format, FNV-1a 64 over the UTF-8 lines each followed by '\n'). It printed
/// <c>SwiftDigest</c> over <c>SwiftLines</c> lines:
/// <list type="bullet">
/// <item>6,000 <c>EncounterRules.pair</c> decisions (5 seeds x 1,200) over 0-6 random candidates (repeated ids,
/// overlaps, NaN and infinite edges, ineligible pets), with records, extra records and <c>keep(only:)</c> mixed in;</item>
/// <item>400 <c>EncounterSession</c> runs with random sides (absent, hidden but holding, braking, facing, speaking,
/// floor taken), bubbles on and off, uneven ticks and starts past the limit: every command of every tick, until one
/// step after <c>finished</c>;</item>
/// <item>600 <c>TourScript</c> runs (300 seeds at 30 and 4 Hz) with random users (events, card closing, away, skip,
/// guide gone, bubbles off, started with bubbles off), every tick's commands, step and finished state, and a copied
/// script stepped ahead every 97 ticks;</item>
/// <item>the hello line for 25 awkward names (trimming, control and format characters, length, grapheme clusters) in
/// six language codes, every other step line except <c>.lookUp</c> (reworded for Windows) and every cheer list;</item>
/// <item>three 20-minute two-pet simulations (two engines, the rules, one session at a time and one greeting deck),
/// with both pets' x every second, every meeting, begin result, said exchange, end and finish.</item>
/// </list>
/// Doubles are hashed as their bit patterns. The generators draw only raw 64-bit values and the Swift recipes in
/// <see cref="RandomSource"/>, so a mismatch is in the port (draw order or rules), not in the script.</summary>
public class EncounterTourParityTests
{
    private const ulong SwiftDigest = 0x27465645eed6c85b;
    private const int SwiftLines = 28_416;

    [Fact]
    public void ScriptedRunMatchesTheSwiftEncounterAndTourUnitBitForBit()
    {
        var (digest, lines) = Script();
        Assert.Equal(SwiftLines, lines);
        Assert.Equal(SwiftDigest.ToString("x", CultureInfo.InvariantCulture), digest.ToString("x", CultureInfo.InvariantCulture));
    }

    private static string Hex(double value) =>
        BitConverter.DoubleToUInt64Bits(value).ToString("x", CultureInfo.InvariantCulture);

    private static string Swift(bool value) => value ? "true" : "false";

    private static string Face(Facing facing) => facing == Facing.Left ? "left" : "right";

    private static string PhaseName(EncounterPhase? phase) => phase switch
    {
        null => "nil",
        EncounterPhase.Braking => "braking",
        _ => "facing",
    };

    private static string StepName(TourStep? step) =>
        step is { } s ? new[] { "hello", "petMe", "liftMe", "dropMe", "lookUp", "makeYourOwn" }[(int)s] : "nil";

    private static string Describe(EncounterCommand command) => command switch
    {
        EncounterCommand.Begin begin => $"begin {begin.Pet} {Face(begin.Facing)}",
        EncounterCommand.Say say => $"say {say.Pet} {say.Event.RawValue} {say.OtherPet}",
        EncounterCommand.End end => $"end {end.Pet} {Face(end.Leave)}",
        EncounterCommand.Finished finished => $"finished {Swift(finished.Recorded)}",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    private static string Describe(TourCommand command) => command switch
    {
        TourCommand.Show show => $"show {StepName(show.Step)}",
        TourCommand.Cheer cheer => $"cheer {StepName(cheer.Step)}",
        TourCommand.OpenCard => "openCard",
        TourCommand.CloseCard => "closeCard",
        TourCommand.Finished => "finished",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    private static (ulong Digest, int Lines) Script()
    {
        var fnv = 0xcbf2_9ce4_8422_2325UL;
        var count = 0;
        void Feed(string line)
        {
            unchecked
            {
                foreach (var b in Encoding.UTF8.GetBytes(line))
                {
                    fnv ^= b;
                    fnv *= 0x0000_0100_0000_01B3UL;
                }
                fnv ^= 10;
                fnv *= 0x0000_0100_0000_01B3UL;
            }
            count++;
        }
        Rules(Feed);
        Sessions(Feed);
        Tours(Feed);
        Lines(Feed);
        Simulations(Feed);
        return (fnv, count);
    }

    private static readonly string[] Ids = ["pet-a", "pet-b", "pet-c", "pet-d", "pet-e", "pet-f", "pet-g", "pet-h"];

    private static void Rules(Action<string> feed)
    {
        foreach (var seed in new ulong[] { 1, 7, 42, 2024, 99_999 })
        {
            var rules = new EncounterRules();
            var driver = new SplitMix64(seed);
            var now = 0.0;
            for (var step = 0; step < 1200; step++)
            {
                var r = driver.NextUInt64();
                now += (double)(r % 500) / 100;
                var count = (int)((r >> 9) % 7);
                var pets = new List<EncounterCandidate>();
                for (var i = 0; i < count; i++)
                {
                    var c = driver.NextUInt64();
                    var minX = (double)((c >> 3) % 600) / 2;
                    var maxX = minX + (double)((c >> 13) % 200) / 2;
                    switch ((c >> 23) % 60)
                    {
                        case 0: minX = double.NaN; break;
                        case 1: maxX = double.PositiveInfinity; break;
                        case 2: minX = double.NegativeInfinity; break;
                    }
                    pets.Add(new EncounterCandidate(Ids[(int)(c % 8)], minX, maxX, (c >> 30) % 6 != 0));
                }
                var away = (r >> 14) % 25 == 0;
                if (rules.Pair(pets, now, away) is { } pair)
                {
                    feed($"rules {seed} {step} {pair.Left} {pair.Right}");
                    if ((r >> 19) % 3 != 0)
                    {
                        rules.Record(pair.Left, pair.Right, now);
                    }
                }
                else
                {
                    feed($"rules {seed} {step} nil");
                }
                if ((r >> 22) % 30 == 0)
                {
                    rules.Record(Ids[(int)((r >> 27) % 8)], Ids[(int)((r >> 31) % 8)], now);
                }
                if ((r >> 35) % 45 == 0)
                {
                    var mask = (r >> 41) & 0xFF;
                    rules.Keep(Enumerable.Range(0, Ids.Length).Where(i => (mask & (1UL << i)) != 0)
                        .Select(i => Ids[i]).ToHashSet(StringComparer.Ordinal));
                }
            }
        }
    }

    private static readonly EncounterPhase?[] Phases = [null, EncounterPhase.Braking, EncounterPhase.Facing, EncounterPhase.Facing];

    private static void Sessions(Action<string> feed)
    {
        for (var seed = 0UL; seed < 400; seed++)
        {
            var driver = new SplitMix64(unchecked(seed + 5000));
            var start = (double)(driver.NextUInt64() % 1000) / 10;
            var session = new EncounterSession("L", "R", start);
            var first = driver.NextUInt64();
            var now = start + (first % 9 == 0 ? 8 + (double)(first % 3) : 0);
            var finished = false;
            for (var tick = 0; tick < 400; tick++)
            {
                var r = driver.NextUInt64();
                var presence = (r >> 50) % 8;
                var left = new EncounterSession.Side(presence != 0 || (r >> 9) % 30 != 0, Phases[(int)((r >> 11) % 4)],
                                                     (r >> 13) % 3 == 0, (r >> 15) % 4 != 0);
                var right = new EncounterSession.Side(presence != 1 || (r >> 17) % 30 != 0, Phases[(int)((r >> 19) % 4)],
                                                      (r >> 21) % 3 == 0, (r >> 23) % 4 != 0);
                var bubbles = (r >> 25) % 10 != 0;
                var commands = session.Step(now, left, right, bubbles);
                feed($"session {seed} {tick} {Hex(now)} " + string.Join(",", commands.Select(Describe)));
                if (finished)
                {
                    break;
                }
                if (commands.Any(command => command is EncounterCommand.Finished))
                {
                    finished = true;
                }
                now += (double)(r % 300) / 1000;
            }
        }
    }

    private static readonly double[][] Rates = [[0, 0, 0.02, 0.2, 1], [0, 0.01, 0.1], [0, 0, 0.05], [0, 0, 0.002]];

    private static void Tours(Action<string> feed)
    {
        foreach (var hertz in new[] { 30.0, 4.0 })
        {
            var dt = 1 / hertz;
            var hertzText = hertz == 30 ? "30.0" : "4.0";
            for (var seed = 0UL; seed < 300; seed++)
            {
                var rng = new SplitMix64(unchecked(seed + 9000));
                double Pick(double[] values) => values[rng.NextIndex(values.Length)];
                var eventRate = Pick(Rates[0]);
                var closeRate = Pick(Rates[1]);
                var awayRate = Pick(Rates[2]);
                var endRate = Pick(Rates[3]);
                var bubblesAtStart = Pick([0, 1, 1, 1]) == 1;
                var script = new TourScript(seed, bubblesAtStart);
                var (away, card, opening) = (false, false, false);
                TourStep? probeStep = null;
                bool Chance(double perSecond) => rng.NextDoubleBelow(1) < perSecond * dt;
                for (var tick = 0; tick < (int)(200 * 4 / dt); tick++)
                {
                    if (tick > 0 && Chance(awayRate))
                    {
                        away = !away;
                    }
                    if (opening)
                    {
                        (card, opening) = (true, false);
                    }
                    else if (card && Chance(closeRate))
                    {
                        card = false;
                    }
                    var events = new HashSet<SpeechEvent>();
                    foreach (var ev in new[] { SpeechEvent.Petted, SpeechEvent.PickedUp, SpeechEvent.Landed, SpeechEvent.Ambient, SpeechEvent.Woke })
                    {
                        if (Chance(eventRate))
                        {
                            events.Add(ev);
                        }
                    }
                    var input = new TourScript.Input(events, !Chance(endRate), !Chance(endRate), away, card, Chance(endRate));
                    if (tick % 97 == 0)
                    {
                        var probe = script.Clone();
                        _ = probe.Step(seed + tick * dt + 0.5, input);
                        probeStep = probe.CurrentStep;
                    }
                    var commands = script.Step(seed + tick * dt, input);
                    if (commands.Contains(new TourCommand.OpenCard()))
                    {
                        opening = true;
                    }
                    if (commands.Contains(new TourCommand.CloseCard()))
                    {
                        card = false;
                    }
                    if (commands.Count > 0 || tick % 97 == 0)
                    {
                        feed($"tour {hertzText} {seed} {tick} {StepName(script.CurrentStep)} {StepName(probeStep)} {Swift(script.IsFinished)} "
                             + string.Join(",", commands.Select(Describe)));
                    }
                    if (script.IsFinished)
                    {
                        break;
                    }
                }
            }
        }
    }

    private static void Lines(Action<string> feed)
    {
        var lineSeparator = char.ConvertFromUtf32(0x2028);
        var paragraphSeparator = char.ConvertFromUtf32(0x2029);
        string[] names =
        [
            "Boncuk", "  Tarçın ", "", " \n", "Bon\ncuk", "Bon\tcuk", "Bon\u0007cuk", "Bon" + lineSeparator + "cuk", "Bo\u0085",
            "\u200BBo", "Bo\uFEFF", "Bo\u00A0", "\u3000Bo\u3000", "Bo\u200Dn", "Bo\u180E", "a#b",
            "Pamuk Şeker Tarçın", "Pamuk Şeker Tarçınlı", "e\u0301e\u0301", "🐶🐶", "Ayşe" + paragraphSeparator, "Bo\u0001",
            new string('a', 17), new string('a', 18), string.Concat(Enumerable.Repeat("\u00E9", 13)),
        ];
        foreach (var language in new[] { "en", "en-US", "tr", "tr-TR", "TR", "de-DE" })
        {
            foreach (var name in names)
            {
                feed($"hello {language} [{name}] " + TourLines.Line(TourStep.Hello, name, language,
                    text => !text.Contains('#', StringComparison.Ordinal)));
            }
            foreach (var step in Enum.GetValues<TourStep>().Where(step => step != TourStep.LookUp))
            {
                feed($"line {language} {StepName(step)} " + TourLines.Line(step, "X", language, _ => true));
                feed($"cheers {language} {StepName(step)} " + string.Join("|", TourLines.Cheers(step, language)));
            }
        }
    }

    private static void Simulations(Action<string> feed)
    {
        string[] pid = ["a", "b"];
        foreach (var seed in new ulong[] { 3, 11, 29 })
        {
            const double dt = 1.0 / 30.0;
            var timings = BehaviorTestSupport.Timings(PetAction.AllCases);
            BehaviorEngine[] engines =
            [
                new(timings, 150, new SplitMix64(seed)),
                new(timings, 420, new SplitMix64(unchecked(seed + 1000))),
            ];
            var deck = new GreetingDeck(new SplitMix64(unchecked(seed + 2000)));
            var rules = new EncounterRules();
            EncounterSession? session = null;
            double[] bubbleEnds = [-1.0, -1.0];
            for (var tick = 0; tick < 20 * 60 * 30; tick++)
            {
                var now = tick * dt;
                for (var pet = 0; pet < 2; pet++)
                {
                    engines[pet].Tick(dt, 40, 560);
                }
                if (tick % 30 == 0)
                {
                    feed($"sim {seed} {tick} {Hex(engines[0].Snapshot.X)} {Hex(engines[1].Snapshot.X)} "
                         + $"{PhaseName(engines[0].Snapshot.Encounter)} {PhaseName(engines[1].Snapshot.Encounter)}");
                }
                if (session is null)
                {
                    var candidates = Enumerable.Range(0, 2).Select(pet => new EncounterCandidate(
                        pid[pet], engines[pet].Snapshot.X - 40, engines[pet].Snapshot.X + 40, engines[pet].CanEncounter)).ToList();
                    if (rules.Pair(candidates, now, isUserAway: false) is { } pair)
                    {
                        session = new EncounterSession(pair.Left, pair.Right, now);
                        feed($"sim {seed} {tick} meet {pair.Left} {pair.Right}");
                    }
                }
                if (session is not { } current)
                {
                    continue;
                }
                EncounterSession.Side Side(int pet) => new(engines[pet].Snapshot.Encounter is not null,
                    engines[pet].Snapshot.Encounter, now < bubbleEnds[pet], now >= bubbleEnds[1 - pet]);
                var commands = current.Step(now, Side(0), Side(1), bubblesEnabled: true);
                foreach (var command in commands)
                {
                    switch (command)
                    {
                        case EncounterCommand.Begin begin:
                            var ok = engines[Array.IndexOf(pid, begin.Pet)].BeginEncounter(begin.Facing, EncounterSession.EngineHold);
                            feed($"sim {seed} {tick} begin {begin.Pet} {Swift(ok)}");
                            break;
                        case EncounterCommand.Say say:
                            var exchange = deck.Draw(seed % 2 == 0 ? "en" : "tr", 10 + (long)(now / 3600));
                            bubbleEnds[Array.IndexOf(pid, say.Pet)] = now + 3;
                            feed($"sim {seed} {tick} say {say.Pet} {say.Event.RawValue} {exchange.Id}");
                            break;
                        case EncounterCommand.End end:
                            engines[Array.IndexOf(pid, end.Pet)].EndEncounter(end.Leave);
                            feed($"sim {seed} {tick} end {end.Pet} {Face(end.Leave)}");
                            break;
                        case EncounterCommand.Finished finished:
                            if (finished.Recorded)
                            {
                                rules.Record(current.Left, current.Right, now);
                            }
                            feed($"sim {seed} {tick} finished {Swift(finished.Recorded)}");
                            session = null;
                            break;
                    }
                }
            }
        }
    }
}

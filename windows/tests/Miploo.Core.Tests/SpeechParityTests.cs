using System.Globalization;
using System.Text;
using static System.FormattableString;

namespace Miploo.Core.Tests;

/// <summary>Draw-for-draw parity with the unmodified Swift speech unit.
///
/// How the digest was produced (2026-12-08): the Swift files SpeechEvent, SpeechLines, SpeechLines+DayPart,
/// SpeechLines+Greeting, GreetingExchange, GreetingExchanges+English, GreetingExchanges+Turkish, SpeechRules,
/// SpeechSession, GreetingDeck and BubbleLayout from Sources/ScreenPetCore (plus DayPart, PetAction, BehaviorSnapshot,
/// Routine, L10n, L10n+Tour and AppLanguage, which they need) were compiled unchanged with <c>swiftc -O</c> together
/// with a main.swift running exactly the script in <see cref="Script"/> (same SplitMix64 as BehaviorEngineTests.swift,
/// same line format, FNV-1a 64 over the UTF-8 lines each followed by '\n'). It printed <c>283673454e3433ff</c> over
/// 29,330 lines:
/// <list type="bullet">
/// <item>20,000 <c>SpeechRules.line</c> calls (5 seeds x 4 languages x 1,000 steps) over every event, both entries,
/// given pools of 0-3 lines, hours -3...26, first return both ways, with each chosen line, the <c>ambientDue</c> answer
/// for a random observation and the exact ambient time after every call (found by a bitwise binary search on
/// <c>ambientDue</c>, so the timer draw is checked bit for bit even when no ambient line follows);</item>
/// <item>16,800 <c>GreetingDeck.draw</c> calls on a fresh deck per language and hour (-2...25), and 6,000 on decks
/// with languages and hours mixed;</item>
/// <item>3,000 <c>BubbleLayout.place</c>/<c>headArea</c> calls on half points (rounding) and screen edges;</item>
/// <item>the phase of every general line's <c>SpeechSession</c> every 10 ms.</item>
/// </list>
/// Doubles are hashed as their bit patterns. The generator draws only raw 64-bit values, so a mismatch is in the port
/// (draw order or recipe), not in the script.</summary>
public class SpeechParityTests
{
    private const ulong SwiftDigest = 0x283673454e3433ff;
    private const int SwiftLines = 29_330;

    [Fact]
    public void ScriptedRunMatchesTheSwiftSpeechUnitBitForBit()
    {
        var (digest, lines) = Script();
        Assert.Equal(SwiftLines, lines);
        Assert.Equal(SwiftDigest.ToString("x", CultureInfo.InvariantCulture), digest.ToString("x", CultureInfo.InvariantCulture));
    }

    private static string Hex(double value) =>
        BitConverter.DoubleToUInt64Bits(value).ToString("x", CultureInfo.InvariantCulture);

    private static string Swift(bool value) => value ? "true" : "false";

    private static readonly SpeechObservation Idle = new(BehaviorMode.Routine, PetAction.Idle, false);

    /// <summary>The smallest positive double at which <see cref="SpeechRules.AmbientDue"/> turns true.</summary>
    private static double AmbientAt(SpeechRules rules)
    {
        var lo = 0UL;
        var hi = BitConverter.DoubleToUInt64Bits(1e15);
        while (lo < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (rules.AmbientDue(BitConverter.UInt64BitsToDouble(mid), Idle))
            {
                hi = mid;
            }
            else
            {
                lo = mid + 1;
            }
        }
        return BitConverter.UInt64BitsToDouble(lo);
    }

    private static double Half(ulong r, ulong range, double offset) => (r % range) / 2.0 + offset;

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
        BehaviorMode[] modes = [BehaviorMode.Routine, BehaviorMode.Falling, BehaviorMode.Petted];

        foreach (var seed in new ulong[] { 1, 7, 42, 2024, 99_999 })
        {
            foreach (var language in new[] { "en", "tr", "tr-TR", "de-DE" })
            {
                var start = (double)(seed % 50);
                var rules = new SpeechRules(start, new SplitMix64(seed));
                var driver = new SplitMix64(unchecked(seed + 1000));
                Feed(Invariant($"start {seed} {language} {Hex(AmbientAt(rules))}"));
                var now = start;
                for (var step = 0; step < 1000; step++)
                {
                    var r = driver.NextUInt64();
                    var ev = SpeechEvent.AllCases[(int)(r % 9)];
                    now += ((r >> 8) % 4000) / 100.0;
                    var hour = (int)((r >> 20) % 30) - 3;
                    var first = ((r >> 40) & 1) == 1;
                    var entry = (int)((r >> 41) % 3);
                    string? line;
                    switch (entry)
                    {
                        case 0:
                            line = rules.Line(ev, now, language);
                            break;
                        case 1:
                            line = rules.Line(ev, now, language, hour, first, pool: null);
                            break;
                        default:
                            var size = (int)((r >> 44) % 4);
                            var pool = GreetingExchange.All(language).Take(size)
                                .Select(e => e.Opener.Text("Bo", _ => true)).ToList();
                            line = rules.Line(ev, now, language, hour, first, pool);
                            break;
                    }
                    var observation = new SpeechObservation(modes[(int)((r >> 48) % 3)],
                        PetAction.AllCases[(int)((r >> 50) % 8)], ((r >> 53) & 1) == 1);
                    var due = rules.AmbientDue(now, observation);
                    Feed(Invariant($"{step} {ev.RawValue} {hour} {Swift(first)} {entry} {Hex(now)} {line ?? "nil"} {Swift(due)} {Hex(AmbientAt(rules))}"));
                }
            }
        }

        foreach (var language in new[] { "en", "tr" })
        {
            for (var hour = -2; hour < 26; hour++)
            {
                var deck = new GreetingDeck(new SplitMix64((ulong)(hour + 100)));
                var ids = Enumerable.Range(0, 300).Select(_ => deck.Draw(language, hour).Id);
                Feed(Invariant($"deck {language} {hour} {string.Join(',', ids)}"));
            }
        }
        foreach (var seed in new ulong[] { 3, 5, 8 })
        {
            var deck = new GreetingDeck(new SplitMix64(seed));
            var driver = new SplitMix64(seed + 5000);
            for (var step = 0; step < 2000; step++)
            {
                var r = driver.NextUInt64();
                var language = new[] { "en", "tr", "tr-TR", "de" }[(int)(r % 4)];
                var hour = (int)((r >> 8) % 24);
                Feed(Invariant($"mixed {seed} {step} {language} {hour} {deck.Draw(language, hour).Id}"));
            }
        }

        var geo = new SplitMix64(77);
        for (var step = 0; step < 3000; step++)
        {
            var a = geo.NextUInt64();
            var b = geo.NextUInt64();
            var c = geo.NextUInt64();
            var pet = new RectD(Half(a, 3200, -100), Half(a >> 16, 2000, -100), Half(a >> 32, 400, 0), Half(a >> 48, 300, 0));
            var size = new SizeD(Half(b, 400, 20), Half(b >> 16, 100, 10));
            var screen = new RectD(Half(b >> 32, 400, -200), Half(b >> 48, 400, -200), Half(c, 2000, 300),
                Half(c >> 16, 1500, 300));
            var tail = Half(c >> 32, 30, 2);
            var inset = Half(c >> 40, 20, 0);
            var gap = Half(c >> 48, 10, 0);
            var facing = ((c >> 60) & 1) == 0 ? Facing.Left : Facing.Right;
            var head = BubbleLayout.HeadArea(pet, facing);
            var p = BubbleLayout.Place(head, size, tail, inset, gap, screen);
            Feed(Invariant($"bubble {step} {Hex(head.MinX)} {Hex(head.Width)} {Hex(p.Origin.X)} {Hex(p.Origin.Y)} {Hex(p.TailX)}"));
        }

        foreach (var language in new[] { "en", "tr" })
        {
            foreach (var ev in SpeechEvent.AllCases)
            {
                foreach (var text in SpeechLines.Lines(ev, language))
                {
                    var session = new SpeechSession(text, ev, 10);
                    var phases = new List<string>();
                    for (var t = 9.95; t < 16; t += 0.01)
                    {
                        var phase = session.Phase(t);
                        phases.Add(phase.Kind switch
                        {
                            SpeechPhaseKind.PopIn => "p",
                            SpeechPhaseKind.Typing => "t" + phase.Visible.ToString(CultureInfo.InvariantCulture),
                            SpeechPhaseKind.Holding => "h",
                            _ => "c",
                        });
                    }
                    Feed(Invariant($"session {ev.RawValue} {text} {Hex(session.End)} {string.Join(',', phases)}"));
                }
            }
        }
        return (fnv, count);
    }
}

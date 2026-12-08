using System.Globalization;
using System.Text;

namespace Miploo.Core.Tests;

/// <summary>Tick-by-tick parity with the unmodified Swift engine.
///
/// How the digest was produced (2026-12-08): the Swift files Routine, SpeedRamp, BehaviorSnapshot, BehaviorEngine,
/// BehaviorEngine+Presence, BehaviorEngine+Encounter, HoverRules, PetAction, ActionTiming and DayPart from
/// Sources/ScreenPetCore were compiled unchanged with <c>swiftc -O</c> together with a main.swift running exactly
/// the script in <see cref="Script"/> (same SplitMix64 as BehaviorEngineTests.swift, same line format, same FNV-1a
/// 64 over the UTF-8 lines each followed by '\n'). It printed <c>84b0a9fb26779677</c> over 72,000 ticks covering
/// every action, every routine, falls, petting, braking and facing encounters, refused encounters, the away sleep
/// and night naps. A match means the engine AND the Swift draw recipes in <see cref="RandomSource"/> agree bit for
/// bit (doubles are hashed as their bit patterns).</summary>
public class BehaviorParityTests
{
    private const ulong SwiftDigest = 0x84b0a9fb26779677;

    [Fact]
    public void ScriptedRunMatchesTheSwiftEngineBitForBit()
    {
        Assert.Equal(SwiftDigest.ToString("x", CultureInfo.InvariantCulture), Script().ToString("x", CultureInfo.InvariantCulture));
    }

    private static string Hex(double value) => BitConverter.DoubleToUInt64Bits(value).ToString("x", CultureInfo.InvariantCulture);

    private static string Lower(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    private static string Swift(bool value) => value ? "true" : "false";

    private static ulong Script()
    {
        PetAction[][] variants =
        [
            [.. PetAction.AllCases],
            [PetAction.Walk],
            [PetAction.Walk, PetAction.Idle, PetAction.Sit, PetAction.Stretch],
        ];
        double[] dts = [1.0 / 30.0, 1.0 / 120.0, 1.0 / 60.0, 0.25, 1.0 / 30.0];
        var fnv = 0xcbf2_9ce4_8422_2325UL;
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
        }

        foreach (var seed in new ulong[] { 1, 42, 77, 2024 })
        {
            for (var v = 0; v < variants.Length; v++)
            {
                var e = BehaviorTestSupport.Engine(variants[v], 400, seed);
                for (var i = 0; i < 6000; i++)
                {
                    var dt = dts[i % 5];
                    e.SetHovered(i / 97 % 5 == 0);
                    if (i % 1700 == 900)
                    {
                        e.Drop(i % 800, 300 + i % 50);
                    }
                    if (i % 2300 == 1500)
                    {
                        e.Place(i % 600 + 50);
                    }
                    if (i == 2000)
                    {
                        e.SetUserAway(true);
                    }
                    if (i == 2900)
                    {
                        e.SetUserAway(false);
                    }
                    if (i == 3200)
                    {
                        e.SetDayPart(DayPart.Night);
                    }
                    var began = "-";
                    if (i % 400 == 50)
                    {
                        began = e.BeginEncounter(i % 800 == 50 ? Facing.Left : Facing.Right, maxHold: 4) ? "T" : "F";
                    }
                    if (i % 400 == 170)
                    {
                        e.EndEncounter(i % 800 == 170 ? Facing.Right : Facing.Left);
                    }
                    e.Tick(dt, 0, i < 4500 ? 1000 : 700);
                    var s = e.Snapshot;
                    var encounter = s.Encounter is { } phase ? Lower(phase.ToString()) : "nil";
                    Feed(string.Join(' ',
                        seed.ToString(CultureInfo.InvariantCulture), v.ToString(CultureInfo.InvariantCulture),
                        i.ToString(CultureInfo.InvariantCulture), s.Action.RawValue, Lower(s.Facing.ToString()),
                        Hex(s.X), Hex(s.ElapsedInAction), Swift(s.HoldsFirstFrame), Lower(s.Routine.ToString()),
                        Lower(s.Mode.ToString()), Hex(s.Height), Swift(s.IsAwaySleeping), encounter,
                        e.StepIndex.ToString(CultureInfo.InvariantCulture), Hex(e.Duration), began));
                }
            }
        }
        return fnv;
    }
}

using static Miploo.Core.Tests.BehaviorTestSupport;

namespace Miploo.Core.Tests;

/// <summary>Two pets meeting: brake to a stop, turn only once standing, hold, then leave.</summary>
public class BehaviorEncounterTests
{
    private const double Dt = 1.0 / 30.0;
    private static readonly double WalkDeceleration = 40 / SpeedRamp.RampTime;
    private static readonly double RunDeceleration = 110 / SpeedRamp.RampTime;

    private static BehaviorEngine Make(IEnumerable<PetAction>? actions = null, double startX = 500, ulong seed = 42) =>
        Engine(actions ?? AllActions, startX, seed);

    /// <summary>Ticks at 30 Hz for <paramref name="seconds"/> or until <paramref name="until"/> holds. Fails when
    /// the pet turns on a tick that moved or right after one, or loses speed faster than <paramref name="maxDrop"/>
    /// points per tick while in routine mode. Returns the ticked time.</summary>
    private static double Run(
        BehaviorEngine e, double seconds, bool? hovered = null, double? maxDrop = null,
        Func<BehaviorEngine, bool>? until = null,
        Action<BehaviorSnapshot, BehaviorSnapshot>? check = null)
    {
        var drop = maxDrop ?? 1.5 * RunDeceleration * Dt * Dt;
        var previous = e.Snapshot;
        var lastStep = 0.0;
        var t = 0.0;
        var ticks = (int)Math.Round(seconds / Dt, MidpointRounding.AwayFromZero);
        for (var i = 0; i < ticks; i++)
        {
            if (hovered is { } h)
            {
                e.SetHovered(h);
            }
            e.Tick(Dt, 0, 1000);
            t += Dt;
            var s = e.Snapshot;
            var step = Math.Abs(s.X - previous.X);
            if (s.Mode == BehaviorMode.Routine && previous.Mode == BehaviorMode.Routine)
            {
                Assert.True(lastStep - step <= drop, "sudden stop");
            }
            if (s.Facing != previous.Facing)
            {
                Assert.True(lastStep == 0, "turned right after moving");
                Assert.True(step == 0, "turned while moving");
            }
            check?.Invoke(previous, s);
            previous = s;
            lastStep = step;
            if (until?.Invoke(e) == true)
            {
                break;
            }
        }
        return t;
    }

    /// <summary>A pet walking at full speed, far from both edges, facing <paramref name="facing"/>.</summary>
    private static BehaviorEngine Walking(Facing facing)
    {
        for (ulong seed = 0; seed < 200; seed++)
        {
            var e = Make(seed: seed);
            Run(e, 1);
            if (e.Snapshot.Action == PetAction.Walk && e.Snapshot.Facing == facing && e.SpeedFactor == 1
                && e.Duration - e.Snapshot.ElapsedInAction > 1)
            {
                return e;
            }
        }
        Assert.Fail($"no walking pet facing {facing}");
        return Make();
    }

    /// <summary>A pet standing in the pause after being placed at <paramref name="x"/>.</summary>
    private static BehaviorEngine Standing(double x = 500, IEnumerable<PetAction>? actions = null)
    {
        var e = Make(actions);
        Run(e, 0.5);
        e.Place(x);
        Run(e, 0.5);
        return e;
    }

    private static Facing Opposite(Facing facing) => facing == Facing.Right ? Facing.Left : Facing.Right;

    // MARK: - Who can greet

    [Fact]
    public void CanEncounterTable()
    {
        Assert.True(Walking(Facing.Right).CanEncounter, "walking");
        Assert.True(Standing().CanEncounter, "standing idle");
        Assert.True(Standing(500, [PetAction.Walk]).CanEncounter, "standing on the held walk frame");

        var running = Make();
        Run(running, 0.1);
        running.Begin(Routine.Sprint);
        Run(running, 0.5);
        Assert.Equal(PetAction.Run, running.Snapshot.Action);
        Assert.True(running.CanEncounter, "running");

        foreach (var (name, e) in RefusingPets())
        {
            Assert.False(e.CanEncounter, name);
        }
    }

    /// <summary>Pets that must not greet, by state.</summary>
    private static List<(string Name, BehaviorEngine Engine)> RefusingPets()
    {
        var stretching = Make();
        stretching.Begin(Routine.Nap);
        var sleeping = Make();
        sleeping.Begin(Routine.Nap);
        sleeping.Tick(1.5, 0, 1000);
        var sitting = Make();
        sitting.Begin(Routine.Rest);
        sitting.Tick(2.5, 0, 1000);
        var falling = Make();
        falling.Drop(300, 500);
        var petted = Make();
        Run(petted, 0.5, hovered: true);
        var awayWalking = Walking(Facing.Right);
        awayWalking.SetUserAway(true);
        var awaySleeping = Make();
        awaySleeping.SetUserAway(true);
        Run(awaySleeping, 30, until: p => p.Snapshot.IsAwaySleeping);
        var greeting = Standing();
        Assert.True(greeting.BeginEncounter(Facing.Left, maxHold: 4));
        Assert.Equal(PetAction.Stretch, stretching.Snapshot.Action);
        Assert.Equal(PetAction.Sleep, sleeping.Snapshot.Action);
        Assert.Equal(PetAction.Sit, sitting.Snapshot.Action);
        Assert.Equal(BehaviorMode.Petted, petted.Snapshot.Mode);
        Assert.True(awaySleeping.Snapshot.IsAwaySleeping);
        return
        [
            ("stretching", stretching), ("sleeping", sleeping), ("sitting", sitting), ("falling", falling),
            ("petted", petted), ("away, still walking", awayWalking), ("away, asleep", awaySleeping),
            ("already greeting", greeting),
        ];
    }

    [Fact]
    public void RefusedEncounterChangesNothing()
    {
        foreach (var (name, refusing) in RefusingPets())
        {
            var asked = refusing;
            var twin = Twin(refusing);
            Assert.False(asked.BeginEncounter(Facing.Left, maxHold: 4), name);
            for (var i = 0; i < 300; i++)
            {
                asked.Tick(Dt, 0, 1000);
                twin.Tick(Dt, 0, 1000);
                Assert.True(asked.Snapshot == twin.Snapshot, name);
            }
        }
    }

    [Fact]
    public void InvalidMaxHoldIsRefused()
    {
        foreach (var hold in new[] { -1.0, double.NaN, double.PositiveInfinity })
        {
            var e = Standing();
            var before = e.Snapshot;
            Assert.False(e.BeginEncounter(Facing.Left, maxHold: hold), $"{hold}");
            Assert.Equal(before, e.Snapshot);
        }
    }

    // MARK: - Braking and turning

    /// <summary>Brakes from its facing with <paramref name="deceleration"/>, then stands and turns; returns the
    /// braking distance.</summary>
    private static double BrakeAndTurn(BehaviorEngine e, double deceleration)
    {
        var facing = e.Snapshot.Facing;
        var start = e.Snapshot.X;
        Assert.True(e.BeginEncounter(Opposite(facing), maxHold: 4));
        Assert.Equal(EncounterPhase.Braking, e.Snapshot.Encounter);
        Assert.True(e.Snapshot.Facing == facing, "no turn while moving");
        var braking = Run(e, 2, maxDrop: deceleration * Dt * Dt + 1e-9,
            until: p => p.Snapshot.Encounter == EncounterPhase.Facing, check: (before, after) =>
            {
                if (after.Encounter == EncounterPhase.Braking)
                {
                    Assert.Equal(facing, after.Facing);
                }
                if (after.X != before.X)
                {
                    Assert.Equal(EncounterPhase.Braking, after.Encounter);
                }
            });
        Assert.Equal(EncounterPhase.Facing, e.Snapshot.Encounter);
        Assert.Equal(Opposite(facing), e.Snapshot.Facing);
        Assert.True(e.Snapshot.Action == PetAction.Idle, "stands");
        Assert.True(braking <= SpeedRamp.RampTime + 3 * Dt);
        return Math.Abs(e.Snapshot.X - start);
    }

    [Fact]
    public void WalkingPetBrakesWithTheRampDecelerationThenTurns()
    {
        foreach (var facing in new[] { Facing.Left, Facing.Right })
        {
            var e = Walking(facing);
            var distance = BrakeAndTurn(e, WalkDeceleration);
            // From 40 pt/s at 40/0.3 pt/s²: 6 pt, give or take one tick of travel.
            Assert.Equal(6, distance, 40 * Dt);
            var x = e.Snapshot.X;
            Run(e, 3, check: (_, after) =>
            {
                Assert.Equal(x, after.X);
                Assert.Equal(EncounterPhase.Facing, after.Encounter);
                Assert.Equal(Opposite(facing), after.Facing);
            });
        }
    }

    [Fact]
    public void RunningPetBrakesWithTheRampDeceleration()
    {
        var e = Make();
        Run(e, 0.1);
        e.Begin(Routine.Sprint);
        Run(e, 0.6);
        Assert.Equal(PetAction.Run, e.Snapshot.Action);
        Assert.Equal(1, e.SpeedFactor);
        var distance = BrakeAndTurn(e, RunDeceleration);
        Assert.Equal(110 * SpeedRamp.RampTime / 2, distance, 110 * Dt);
    }

    [Fact]
    public void StandingPetTurnsAtOnce()
    {
        foreach (var walkOnly in new[] { false, true })
        {
            var e = Standing(500, walkOnly ? [PetAction.Walk] : AllActions);
            var facing = e.Snapshot.Facing;
            var x = e.Snapshot.X;
            Assert.True(e.BeginEncounter(Opposite(facing), maxHold: 4));
            Assert.Equal(EncounterPhase.Facing, e.Snapshot.Encounter);
            Assert.Equal(Opposite(facing), e.Snapshot.Facing);
            Run(e, 2, check: (_, after) => Assert.Equal(x, after.X));
        }
    }

    /// <summary>The edge 3 pt ahead of a pet that needs 6 pt to stop: it brakes into the edge and stops there.</summary>
    [Fact]
    public void BrakingStopsAtTheEdge()
    {
        foreach (var facing in new[] { Facing.Left, Facing.Right })
        {
            var e = Walking(facing);
            var edge = e.Snapshot.X + (facing == Facing.Right ? 3 : -3);
            var (minX, maxX) = facing == Facing.Right ? (0.0, edge) : (edge, 1000.0);
            Assert.True(e.BeginEncounter(Opposite(facing), maxHold: 4));
            for (var i = 0; i < 30; i++)
            {
                var before = e.Snapshot;
                e.Tick(Dt, minX, maxX);
                Assert.True(e.Snapshot.X >= minX);
                Assert.True(e.Snapshot.X <= maxX);
                if (e.Snapshot.X != before.X)
                {
                    Assert.Equal(facing, e.Snapshot.Facing);
                }
            }
            Assert.Equal(edge, e.Snapshot.X);
            Assert.Equal(EncounterPhase.Facing, e.Snapshot.Encounter);
            Assert.Equal(Opposite(facing), e.Snapshot.Facing);
        }
    }

    // MARK: - Ending

    [Fact]
    public void MaxHoldEndsTheEncounterAndLeavesTheWayItFacedBefore()
    {
        var e = Walking(Facing.Right);
        Assert.True(e.BeginEncounter(Facing.Left, maxHold: 4));
        var held = Run(e, 10, until: p => p.Snapshot.Encounter is null);
        Assert.Equal(4, held, Dt + 1e-9);
        Assert.True(e.IsPausing);
        Assert.Equal(PetAction.Idle, e.Snapshot.Action);
        Run(e, 120, until: p => p.SpeedFactor > 0);
        Assert.True(e.Snapshot.Facing == Facing.Right, "leaves the way it faced before the encounter");
    }

    /// <summary>Facing of the first moving step after <c>EndEncounter(leave)</c> for a pet standing at
    /// <paramref name="x"/>.</summary>
    private static Facing FirstMoveFacing(double x, Facing leave, ulong seed)
    {
        var e = Make(seed: seed);
        Run(e, 0.5);
        e.Place(x);
        Run(e, 0.1);
        Assert.True(e.BeginEncounter(Opposite(leave), maxHold: 4));
        Run(e, 1);
        e.EndEncounter(leave);
        Assert.Null(e.Snapshot.Encounter);
        Assert.True(e.IsPausing);
        Run(e, 300, until: p => p.SpeedFactor > 0);
        return e.Snapshot.Facing;
    }

    [Fact]
    public void FirstMoveAfterTheEncounterHeadsLeave()
    {
        for (ulong seed = 0; seed < 30; seed++)
        {
            Assert.True(FirstMoveFacing(500, Facing.Left, seed) == Facing.Left, $"seed {seed}");
            Assert.True(FirstMoveFacing(500, Facing.Right, seed) == Facing.Right, $"seed {seed}");
        }
    }

    [Fact]
    public void LeaveIsIgnoredWithTheEdgeWithin160Points()
    {
        for (ulong seed = 0; seed < 30; seed++)
        {
            Assert.True(FirstMoveFacing(100, Facing.Left, seed) == Facing.Right, $"seed {seed}");
            Assert.True(FirstMoveFacing(900, Facing.Right, seed) == Facing.Left, $"seed {seed}");
        }
    }

    [Fact]
    public void EndEncounterPausesOneToTwoSeconds()
    {
        for (ulong seed = 0; seed < 20; seed++)
        {
            var e = Make(seed: seed);
            Run(e, 0.5);
            e.Place(500);
            Assert.True(e.BeginEncounter(Facing.Left, maxHold: 4));
            Run(e, 1);
            e.EndEncounter(Facing.Right);
            var x = e.Snapshot.X;
            var pause = Run(e, 5, until: p => !p.IsPausing, check: (_, after) =>
            {
                if (after.Encounter is null && after.Action == PetAction.Idle && after.ElapsedInAction > 0)
                {
                    Assert.Equal(x, after.X);
                }
            });
            Assert.True(pause >= 1 - 1e-9, $"seed {seed}");
            Assert.True(pause <= 2 + Dt, $"seed {seed}");
        }
    }

    /// <summary>Ended while still braking: the pet brakes to a stop first, keeping its facing, then pauses.</summary>
    [Fact]
    public void EndWhileBrakingStillBrakes()
    {
        var e = Walking(Facing.Right);
        Assert.True(e.BeginEncounter(Facing.Left, maxHold: 4));
        e.EndEncounter(Facing.Left);
        Assert.Equal(EncounterPhase.Braking, e.Snapshot.Encounter);
        Run(e, 1, maxDrop: WalkDeceleration * Dt * Dt + 1e-9,
            until: p => p.Snapshot.Encounter is null, check: (_, after) => Assert.Equal(Facing.Right, after.Facing));
        Assert.Null(e.Snapshot.Encounter);
        Assert.True(e.IsPausing);
    }

    [Fact]
    public void EndEncounterOutsideAnEncounterDoesNothing()
    {
        var e = Walking(Facing.Right);
        var twin = Twin(e);
        e.EndEncounter(Facing.Left);
        for (var i = 0; i < 600; i++)
        {
            e.Tick(Dt, 0, 1000);
            twin.Tick(Dt, 0, 1000);
            Assert.Equal(e.Snapshot, twin.Snapshot);
        }
    }

    [Fact]
    public void EncounterIsNeitherARoutineNorANap()
    {
        var e = Make();
        e.Begin(Routine.Nap);
        Run(e, 200, until: p => p.Snapshot.Routine != Routine.Nap);
        Assert.Equal(0, e.TimeSinceNap, 1.0);
        var routine = e.Snapshot.Routine;
        Run(e, 0.1);
        Assert.True(e.CanEncounter, "pet should be able to greet");
        var sinceNap = e.TimeSinceNap;
        Assert.True(e.BeginEncounter(Facing.Left, maxHold: 4));
        Run(e, 1);
        e.EndEncounter(Facing.Right);
        Assert.Equal(routine, e.Snapshot.Routine);
        Assert.Equal(sinceNap + 1, e.TimeSinceNap, 1e-6);
        Run(e, 10, until: p => !p.IsPausing);
        Assert.True(e.Snapshot.Routine != routine, "the routine before still counts as the last one");
    }

    // MARK: - Review Focus 4: interrupted

    private enum Phase
    {
        Braking,
        Holding,
        Reply,
    }

    /// <summary>An engine in <paramref name="phase"/> of an encounter, with a partner that greets alongside it.</summary>
    private static (BehaviorEngine A, BehaviorEngine B) Greeting(Phase phase)
    {
        var a = Walking(Facing.Right);
        var b = Standing(520);
        Assert.True(a.BeginEncounter(Facing.Left, maxHold: 4));
        Assert.True(b.BeginEncounter(Facing.Left, maxHold: 4));
        var seconds = phase switch
        {
            Phase.Braking => 0.1,
            Phase.Holding => 1,
            _ => 2.5,
        };
        for (var i = 0; i < (int)Math.Round(seconds / Dt, MidpointRounding.AwayFromZero); i++)
        {
            a.Tick(Dt, 0, 1000);
            b.Tick(Dt, 0, 1000);
        }
        Assert.Equal(phase == Phase.Braking ? EncounterPhase.Braking : EncounterPhase.Facing, a.Snapshot.Encounter);
        return (a, b);
    }

    /// <summary>The partner ends its side when told, and is back in its routines' pause on the next tick.</summary>
    private static void PartnerResumes(BehaviorEngine b)
    {
        b.EndEncounter(Facing.Right);
        Assert.Null(b.Snapshot.Encounter);
        b.Tick(Dt, 0, 1000);
        Assert.Null(b.Snapshot.Encounter);
        Assert.True(b.IsPausing);
        Assert.Equal(BehaviorMode.Routine, b.Snapshot.Mode);
    }

    /// <summary>No stale hold: the interrupted pet never re-enters the encounter, and a late end changes nothing.</summary>
    private static void NoStaleHold(BehaviorEngine a)
    {
        var twin = Twin(a);
        a.EndEncounter(Facing.Left);
        for (var i = 0; i < (int)(10 / Dt); i++)
        {
            a.Tick(Dt, 0, 1000);
            twin.Tick(Dt, 0, 1000);
            Assert.Null(a.Snapshot.Encounter);
            Assert.Equal(a.Snapshot, twin.Snapshot);
        }
    }

    [Fact]
    public void PlaceEndsTheEncounter()
    {
        foreach (var phase in Enum.GetValues<Phase>())
        {
            var (a, b) = Greeting(phase);
            a.Place(300);
            Assert.True(a.Snapshot.Encounter is null, $"{phase}");
            Assert.Equal(300, a.Snapshot.X);
            PartnerResumes(b);
            NoStaleHold(a);
        }
    }

    [Fact]
    public void DropEndsTheEncounter()
    {
        foreach (var phase in Enum.GetValues<Phase>())
        {
            var (a, b) = Greeting(phase);
            a.Drop(300, 200);
            Assert.True(a.Snapshot.Encounter is null, $"{phase}");
            Assert.Equal(BehaviorMode.Falling, a.Snapshot.Mode);
            PartnerResumes(b);
            NoStaleHold(a);
        }
    }

    [Fact]
    public void PettingEndsTheEncounter()
    {
        foreach (var phase in new[] { Phase.Holding, Phase.Reply })
        {
            var (a, b) = Greeting(phase);
            Run(a, 0.5, hovered: true);
            Assert.True(a.Snapshot.Mode == BehaviorMode.Petted, $"{phase}");
            Assert.True(a.Snapshot.Encounter is null, $"{phase}");
            PartnerResumes(b);
            Run(a, 1, hovered: false);
            NoStaleHold(a);
        }
    }

    /// <summary>Hover that began before the encounter turns into petting while the pet still brakes.</summary>
    [Fact]
    public void PettingDuringTheBrakeEndsTheEncounter()
    {
        var a = Walking(Facing.Right);
        var b = Standing(520);
        Run(a, 0.3, hovered: true);
        Assert.Equal(BehaviorMode.Routine, a.Snapshot.Mode);
        Assert.True(a.BeginEncounter(Facing.Left, maxHold: 4));
        Assert.True(b.BeginEncounter(Facing.Left, maxHold: 4));
        EncounterPhase? phaseBeforePetting = null;
        for (var i = 0; i < 30 && a.Snapshot.Mode == BehaviorMode.Routine; i++)
        {
            phaseBeforePetting = a.Snapshot.Encounter;
            a.SetHovered(true);
            a.Tick(Dt, 0, 1000);
            b.Tick(Dt, 0, 1000);
        }
        Assert.Equal(EncounterPhase.Braking, phaseBeforePetting);
        Assert.Equal(BehaviorMode.Petted, a.Snapshot.Mode);
        Assert.Null(a.Snapshot.Encounter);
        PartnerResumes(b);
        Run(a, 1, hovered: false);
        NoStaleHold(a);
    }

    [Fact]
    public void AwayAfterTheEncounterSleepsOnceThePauseEnds()
    {
        var e = Standing();
        Assert.True(e.BeginEncounter(Facing.Left, maxHold: 4));
        e.SetUserAway(true);
        Run(e, 30, until: p => p.Snapshot.IsAwaySleeping);
        Assert.True(e.Snapshot.IsAwaySleeping);
        Assert.Null(e.Snapshot.Encounter);
    }
}

using static Miploo.Core.Tests.BehaviorTestSupport;

namespace Miploo.Core.Tests;

/// <summary>Continuous motion between actions: direction momentum, stopping at edges, whole cycles and eased
/// speed.</summary>
public class BehaviorTransitionTests
{
    private const double Dt = 1.0 / 30.0;
    private const double Wide = 1440.0;

    private static BehaviorEngine Make(IEnumerable<PetAction>? actions = null, double startX = 720, ulong seed = 42) =>
        Engine(actions ?? AllActions, startX, seed);

    private static double Cycle(PetAction action) => action.ExpectedFrameCount / action.DefaultFps;

    /// <summary>An engine paused at <paramref name="x"/> that has seen the range <c>0...maxX</c>, so moving steps
    /// can use momentum.</summary>
    private static BehaviorEngine Placed(double x, double maxX = Wide, ulong seed = 42)
    {
        var e = Make(seed: seed);
        e.Place(x);
        e.Tick(0.01, 0, maxX);
        return e;
    }

    /// <summary>Restarts the plan until its first moving step faces <paramref name="facing"/>.</summary>
    private static void Begin(BehaviorEngine e, Routine routine, IReadOnlyList<RoutineStep>? steps, Facing facing)
    {
        for (var i = 0; i < 200; i++)
        {
            e.Begin(routine, steps ?? routine.Steps);
            if (e.Snapshot.Facing == facing)
            {
                return;
            }
        }
        Assert.Fail($"never faced {facing}");
    }

    // MARK: - The owner's bug

    [Fact]
    public void FacingNeverFlipsMidStrideInWideRange() => SimulateFacing(Wide);

    [Fact]
    public void FacingNeverFlipsMidStrideInNarrowRange() => SimulateFacing(400);

    /// <summary>20 seeds, two simulated hours each at 30 Hz: facing changes only while standing, at least 3 s
    /// apart.</summary>
    private static void SimulateFacing(double range)
    {
        const int ticks = 2 * 3600 * 30;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var e = Make(startX: range / 2, seed: seed);
            var previous = e.Snapshot;
            var movedLastTick = false;
            var lastTurn = double.NegativeInfinity;
            var turns = 0;
            var badTurns = 0;
            var closeTurns = 0;
            var outside = 0;
            for (var i = 1; i <= ticks; i++)
            {
                e.Tick(Dt, 0, range);
                var s = e.Snapshot;
                var t = i * Dt;
                if (s.X < 0 || s.X > range)
                {
                    outside++;
                }
                var moved = s.X != previous.X;
                if (s.Facing != previous.Facing)
                {
                    turns++;
                    if (movedLastTick || moved)
                    {
                        badTurns++;
                    }
                    if (t - lastTurn < 3)
                    {
                        closeTurns++;
                    }
                    lastTurn = t;
                }
                movedLastTick = moved;
                previous = s;
            }
            Assert.True(turns > 10, $"seed {seed}");
            Assert.True(badTurns == 0, $"turned while moving, seed {seed}");
            Assert.True(closeTurns == 0, $"turns closer than 3 s, seed {seed}");
            Assert.True(outside == 0, $"left the range, seed {seed}");
        }
    }

    // MARK: - Momentum

    [Fact]
    public void MomentumTurnsOneMovingStartInFive()
    {
        var e = Make(startX: 0);
        e.Tick(0.01, -1e12, 1e12);
        var turns = 0;
        for (var i = 0; i < 2_000; i++)
        {
            var before = e.Snapshot.Facing;
            e.Begin(Routine.Stroll);
            if (e.Snapshot.Facing != before)
            {
                turns++;
            }
        }
        Assert.Equal(0.2, turns / 2_000.0, 0.03);
    }

    [Fact]
    public void NearAnEdgeThePetFacesAway()
    {
        var cases = new (double X, Facing Away)[]
        {
            (0.0, Facing.Right), (80, Facing.Right), (159.9, Facing.Right),
            (Wide, Facing.Left), (Wide - 80, Facing.Left), (Wide - 159.9, Facing.Left),
        };
        for (ulong seed = 0; seed < 40; seed++)
        {
            foreach (var (x, away) in cases)
            {
                foreach (var routine in new[] { Routine.Stroll, Routine.Sprint })
                {
                    var e = Placed(x, seed: seed);
                    for (var i = 0; i < 5; i++)
                    {
                        e.Begin(routine);
                        Assert.True(e.Snapshot.Facing == away, $"x {x} seed {seed} {routine}");
                    }
                }
            }
        }
    }

    [Fact]
    public void FirstStepKeepsRandomFacing()
    {
        var facings = new HashSet<Facing>();
        for (ulong seed = 0; seed < 40; seed++)
        {
            facings.Add(Make(seed: seed).Snapshot.Facing);
        }
        Assert.True(facings.SetEquals([Facing.Left, Facing.Right]));
    }

    [Fact]
    public void WithoutAKnownRangeFacingIsKept()
    {
        for (ulong seed = 0; seed < 40; seed++)
        {
            var e = Make(seed: seed);
            var facing = e.Snapshot.Facing;
            for (var i = 0; i < 20; i++)
            {
                e.Begin(Routine.Stroll);
                Assert.Equal(facing, e.Snapshot.Facing);
            }
        }
    }

    // MARK: - Edges

    [Fact]
    public void WalkingIntoTheEdgeStopsThereAndTurnsOnlyWhenMovingAgain()
    {
        var e = Placed(Wide - 240);
        Begin(e, Routine.Stroll,
            [new RoutineStep(PetAction.Walk, StepLength.Seconds(20, 20)), new RoutineStep(PetAction.Idle, StepLength.Seconds(2, 2))],
            Facing.Right);
        int? reachedTick = null;
        for (var i = 0; i < 600; i++)
        {
            e.Tick(Dt, 0, Wide);
            if (e.Snapshot.X == Wide)
            {
                reachedTick = i;
                break;
            }
            Assert.Equal(PetAction.Walk, e.Snapshot.Action);
        }
        Assert.NotNull(reachedTick);
        Assert.True(e.Snapshot.Facing == Facing.Right, "keeps facing the edge");
        Assert.True(e.Snapshot.Action == PetAction.Idle, "standing on the tick it arrives");
        Assert.Equal(0, e.Snapshot.ElapsedInAction);

        var headedAway = false;
        for (var i = 0; i < 30 * 600; i++)
        {
            var before = e.Snapshot;
            e.Tick(Dt, 0, Wide);
            var s = e.Snapshot;
            if (s.X != before.X)
            {
                Assert.True(s.X < Wide);
                Assert.Equal(Facing.Left, s.Facing);
                Assert.True(s.Action == PetAction.Walk || s.Action == PetAction.Run);
                headedAway = true;
                break;
            }
            if (s.Facing != before.Facing)
            {
                Assert.True(s.Action == PetAction.Walk || s.Action == PetAction.Run, "turns only when it starts moving");
            }
        }
        Assert.True(headedAway);
    }

    [Fact]
    public void RunThatReachesTheEdgeSkipsTheSlowDownWalk()
    {
        var e = Placed(Wide - 170);
        Begin(e, Routine.Sprint, null, Facing.Right);
        var actions = PlaySprint(e);
        Assert.Equal([PetAction.Run, PetAction.Idle], actions);
        Assert.Equal(Wide, e.Snapshot.X);
    }

    // MARK: - Whole cycles

    [Fact]
    public void LoopingStepsEndOnWholeCycles()
    {
        for (ulong seed = 1; seed <= 4; seed++)
        {
            var e = Make(seed: seed);
            var previous = e.Snapshot;
            var checkedCount = 0;
            for (var i = 0; i < 30 * 60 * 30; i++)
            {
                e.Tick(Dt, 0, Wide);
                var s = e.Snapshot;
                var stoppedAtEdge = s.X == 0 || s.X == Wide;
                if (s.ElapsedInAction == 0 && previous.Action.Loops && !previous.HoldsFirstFrame && !stoppedAtEdge)
                {
                    var ended = previous.ElapsedInAction + Dt;
                    var cycle = Cycle(previous.Action);
                    var cycles = ended / cycle;
                    var overshoot = (cycles - Math.Floor(cycles)) * cycle;
                    Assert.True(overshoot < Dt + 1e-6 || cycle - overshoot < 1e-6,
                        $"{previous.Action} ended at {ended} s, seed {seed}");
                    checkedCount++;
                }
                previous = s;
            }
            Assert.True(checkedCount > 50);
        }
    }

    [Fact]
    public void DurationIsRoundedUpToWholeCycles()
    {
        var e = Placed(700);
        e.Begin(Routine.Stroll,
            [new RoutineStep(PetAction.Walk, StepLength.Seconds(5, 5)), new RoutineStep(PetAction.Idle, StepLength.Seconds(2, 2))]);
        Assert.Equal(6 * Cycle(PetAction.Walk), e.Duration, 1e-9);
        e.Begin(Routine.LookAround, [new RoutineStep(PetAction.Idle, StepLength.Seconds(3.1, 3.1))]);
        Assert.Equal(3 * Cycle(PetAction.Idle), e.Duration, 1e-9);
    }

    [Fact]
    public void HeldFramesAndPausesKeepTheirDrawnDuration()
    {
        var walkOnly = new BehaviorEngine(Timings([PetAction.Walk]), 300, new SplitMix64(1));
        walkOnly.Begin(Routine.Stroll, [new RoutineStep(PetAction.Idle, StepLength.Seconds(2.5, 2.5))]);
        Assert.True(walkOnly.Snapshot.HoldsFirstFrame);
        Assert.Equal(2.5, walkOnly.Duration, 1e-12);

        var placedPet = Make();
        for (var i = 0; i < 40; i++)
        {
            placedPet.Place(300);
            var cycles = placedPet.Duration / Cycle(PetAction.Idle);
            if (Math.Abs(cycles - Math.Round(cycles, MidpointRounding.AwayFromZero)) > 1e-6)
            {
                return;
            }
        }
        Assert.Fail("a place pause was rounded to whole cycles");
    }

    // MARK: - Eased speed

    private static void WalkStep(BehaviorEngine e, double seconds = 5) =>
        e.Begin(Routine.Stroll,
            [new RoutineStep(PetAction.Walk, StepLength.Seconds(seconds, seconds)), new RoutineStep(PetAction.Idle, StepLength.Seconds(2, 2))]);

    [Fact]
    public void SpeedEasesInAndOut()
    {
        var e = Make(startX: 0);
        e.Tick(0.01, -1e9, 1e9);
        WalkStep(e);
        var duration = e.Duration;
        Assert.Equal(0, e.SpeedFactor);
        e.Tick(0.15, -1e9, 1e9);
        Assert.Equal(0.5, e.SpeedFactor, 1e-9);
        e.Tick(0.15, -1e9, 1e9);
        Assert.Equal(1, e.SpeedFactor, 1e-9);
        e.Tick(duration - 0.6, -1e9, 1e9);
        Assert.Equal(1, e.SpeedFactor, 1e-9);
        e.Tick(0.15, -1e9, 1e9);
        Assert.Equal(0.5, e.SpeedFactor, 1e-9);
        e.Tick(0.1, -1e9, 1e9);
        Assert.Equal(0.05 / 0.3, e.SpeedFactor, 1e-9);
        Assert.Equal(PetAction.Walk, e.Snapshot.Action);
    }

    /// <summary>Plays one step from its start to its end and returns the distance travelled.</summary>
    private static (double Distance, double Duration) Travel(PetAction action, double seconds, double dt)
    {
        var e = Make(startX: 0);
        e.Tick(0.01, -1e9, 1e9);
        e.Begin(Routine.Sprint,
            [new RoutineStep(action, StepLength.Seconds(seconds, seconds)), new RoutineStep(PetAction.Idle, StepLength.Seconds(2, 2))]);
        var duration = e.Duration;
        var start = e.Snapshot.X;
        while (e.StepIndex == 0)
        {
            e.Tick(dt, -1e9, 1e9);
        }
        return (Math.Abs(e.Snapshot.X - start), duration);
    }

    [Fact]
    public void StepDistanceIsFullSpeedTimesDurationLessTheRamps()
    {
        foreach (var (action, speed) in new[] { (PetAction.Walk, 40.0), (PetAction.Run, 110.0) })
        {
            foreach (var seconds in new[] { 2.0, 4.3, 9.9 })
            {
                var step = Travel(action, seconds, Dt);
                Assert.Equal(speed * (step.Duration - 0.3), step.Distance, 1e-6);
            }
        }
    }

    [Fact]
    public void TravelDoesNotDependOnTickRate()
    {
        foreach (var (action, seconds) in new[] { (PetAction.Walk, 6.2), (PetAction.Run, 3.1) })
        {
            var fast = Travel(action, seconds, 1.0 / 30.0);
            var slow = Travel(action, seconds, 1.0 / 5.0);
            Assert.Equal(fast.Distance, slow.Distance, 0.5);
        }
    }

    [Fact]
    public void RampShapes()
    {
        var longRamp = new SpeedRamp(2);
        Assert.Equal(0, longRamp.Factor(0));
        Assert.Equal(0.5, longRamp.Factor(0.15), 1e-12);
        Assert.Equal(1, longRamp.Factor(1));
        Assert.Equal(0.5, longRamp.Factor(1.85), 1e-12);
        Assert.Equal(0, longRamp.Factor(2));
        Assert.Equal(1.7, longRamp.Distance(0, 2), 1e-12);
        Assert.Equal(0.15, longRamp.Distance(0, 0.3), 1e-12);
        Assert.Equal(0.15, longRamp.Distance(1.7, 5), 1e-12);

        var shortRamp = new SpeedRamp(0.4);
        Assert.Equal(shortRamp.Factor(0.1), shortRamp.Factor(0.3), 1e-12);
        Assert.Equal(0.2 / 0.3, shortRamp.Factor(0.2), 1e-12);
        Assert.Equal(0.4 * 0.4 / 1.2, shortRamp.Distance(0, 0.4), 1e-12);

        Assert.Equal(0, new SpeedRamp(0).Distance(0, 1));
        Assert.Equal(0, new SpeedRamp(double.NaN).Factor(0.5));
    }

    // MARK: - Routine shapes

    /// <summary>Plays the sprint just begun to its end and returns the action of each step; <paramref name="check"/>
    /// sees every sprint snapshot. The next routine is never a sprint (no repeats).</summary>
    private static List<PetAction> PlaySprint(BehaviorEngine e, Action<BehaviorSnapshot>? check = null)
    {
        var actions = new List<PetAction> { e.Snapshot.Action };
        var lastStep = e.StepIndex;
        for (var i = 0; i < 30 * 30; i++)
        {
            e.Tick(Dt, 0, Wide);
            if (e.Snapshot.Routine != Routine.Sprint)
            {
                break;
            }
            check?.Invoke(e.Snapshot);
            if (e.StepIndex != lastStep)
            {
                actions.Add(e.Snapshot.Action);
            }
            lastStep = e.StepIndex;
        }
        return actions;
    }

    [Fact]
    public void SprintSlowsThroughAWalk()
    {
        Assert.Equal(
            [
                new RoutineStep(PetAction.Run, StepLength.Seconds(2, 4)),
                new RoutineStep(PetAction.Walk, StepLength.Playthrough),
                new RoutineStep(PetAction.Idle, StepLength.Seconds(2, 4)),
            ],
            Routine.Sprint.Steps);
        var e = Placed(720);
        e.Begin(Routine.Sprint);
        var facing = e.Snapshot.Facing;
        Assert.Equal([PetAction.Run, PetAction.Walk, PetAction.Idle], PlaySprint(e, s => Assert.Equal(facing, s.Facing)));
    }

    [Fact]
    public void RestEndsStanding()
    {
        Assert.Equal(
            [
                new RoutineStep(PetAction.Idle, StepLength.Seconds(1, 2)),
                new RoutineStep(PetAction.Sit, StepLength.Seconds(6, 15)),
                new RoutineStep(PetAction.Idle, StepLength.Seconds(0.8, 1.5)),
            ],
            Routine.Rest.Steps);
    }

    [Fact]
    public void EveryRoutineEndsOnIdle()
    {
        foreach (var routine in Routine.AllCases)
        {
            Assert.True(routine.Steps[^1].Action == PetAction.Idle, $"{routine}");
        }
    }

    [Fact]
    public void WalkOnlyPetStrollsAndNeverStandsLongerThanThePause()
    {
        var e = Make([PetAction.Walk], startX: 300);
        var still = 0.0;
        var longest = 0.0;
        var moving = 0;
        for (var i = 0; i < 2 * 3600 * 30; i++)
        {
            var before = e.Snapshot.X;
            e.Tick(Dt, 0, 1000);
            Assert.Equal(PetAction.Walk, e.Snapshot.Action);
            if (e.Snapshot.X == before)
            {
                still += Dt;
                longest = Math.Max(longest, still);
            }
            else
            {
                still = 0;
                moving++;
            }
        }
        Assert.True(longest <= 5 + 2 * Dt);
        Assert.True(moving > 2 * 3600 * 30 / 2);
    }

    // MARK: - Interruptions

    /// <summary>Walks until at full speed mid-stride, then lets <paramref name="interrupt"/> cut the routine
    /// short.</summary>
    private static BehaviorEngine InterruptedWalk(Action<BehaviorEngine> interrupt)
    {
        var e = Placed(700);
        WalkStep(e, seconds: 8);
        for (var i = 0; i < 30; i++)
        {
            e.Tick(Dt, 0, Wide);
        }
        Assert.Equal(1, e.SpeedFactor, 1e-9);
        interrupt(e);
        return e;
    }

    [Fact]
    public void InterruptedRoutineStartsTheNextMoveFromRest()
    {
        var interruptions = new (string Name, Action<BehaviorEngine> Interrupt)[]
        {
            ("place", e => e.Place(400)),
            ("drop", e => e.Drop(400, 300)),
            ("pet", e =>
            {
                for (var i = 0; i < 20; i++)
                {
                    e.SetHovered(true);
                    e.Tick(Dt, 0, Wide);
                }
                e.SetHovered(false);
            }),
        };
        foreach (var (name, interrupt) in interruptions)
        {
            var e = InterruptedWalk(interrupt);
            Assert.True(e.SpeedFactor == 0, name);
            double? firstMove = null;
            for (var i = 0; i < 30 * 120; i++)
            {
                var before = e.Snapshot.X;
                e.Tick(Dt, 0, Wide);
                if (e.Snapshot.X != before)
                {
                    firstMove = Math.Abs(e.Snapshot.X - before);
                    break;
                }
            }
            Assert.True(firstMove is not null, name);
            Assert.True((firstMove ?? double.PositiveInfinity) < 0.1, $"{name}: the next move eases in from 0");
        }
    }

    [Fact]
    public void StopAtEdgeLeavesNoStateAfterPlace()
    {
        var e = Placed(Wide - 200);
        Begin(e, Routine.Stroll,
            [new RoutineStep(PetAction.Walk, StepLength.Seconds(20, 20)), new RoutineStep(PetAction.Idle, StepLength.Seconds(5, 5))],
            Facing.Right);
        while (e.Snapshot.X < Wide)
        {
            e.Tick(Dt, 0, Wide);
        }
        e.Place(700);
        e.Tick(0.01, 0, Wide);
        var turns = 0;
        for (var i = 0; i < 500; i++)
        {
            var before = e.Snapshot.Facing;
            e.Begin(Routine.Stroll);
            if (e.Snapshot.Facing != before)
            {
                turns++;
            }
        }
        Assert.Equal(0.2, turns / 500.0, 0.06); // momentum, not a forced turn
    }

    // MARK: - Speech

    [Fact]
    public void NewStepOrdersSpeakNoEvents()
    {
        foreach (var routine in new[] { Routine.Rest, Routine.Sprint, Routine.Stroll, Routine.LookAround })
        {
            var e = Placed(720);
            e.Begin(routine);
            SpeechObservation? previous = null;
            var events = new List<SpeechEvent>();
            var ticks = 0;
            while (e.Snapshot.Routine == routine && ticks < 30 * 40)
            {
                var observed = new SpeechObservation(e.Snapshot.Mode, e.Snapshot.Action, IsDragging: false);
                events.AddRange(SpeechTriggers.Events(previous, observed));
                previous = observed;
                e.Tick(Dt, 0, Wide);
                ticks++;
            }
            Assert.True(e.Snapshot.Routine != routine, $"{routine} finished");
            Assert.Empty(events);
        }
    }

    // MARK: - Robustness (round 3)

    /// <summary>Hand-edited timings with absurd fps keep a finite step no longer than its range max plus one
    /// cycle.</summary>
    [Fact]
    public void AbsurdFpsNeverFreezesThePet()
    {
        foreach (var timing in new[] { new ActionTiming(6, 0.01), new ActionTiming(1, 1.7e308) })
        {
            var actions = Timings(AllActions);
            actions[PetAction.Idle] = timing;
            actions[PetAction.Walk] = timing;
            var cycle = timing.FrameCount / timing.Fps;
            var e = new BehaviorEngine(actions, 720, new SplitMix64(3));
            e.Tick(Dt, 0, Wide);
            foreach (var (routine, maxSeconds) in new[] { (Routine.LookAround, 8.0), (Routine.Stroll, 10.0) })
            {
                e.Begin(routine);
                Assert.True(double.IsFinite(e.Duration), $"{routine} fps {timing.Fps}");
                Assert.True(e.Duration <= maxSeconds + Math.Min(cycle, maxSeconds), $"{routine} fps {timing.Fps}");
                var ticks = 0;
                while (e.Snapshot.Routine == routine && e.StepIndex == 0 && ticks < 30 * 12)
                {
                    e.Tick(Dt, 0, Wide);
                    ticks++;
                }
                Assert.True(ticks < 30 * 12, $"{routine} moves on, fps {timing.Fps}");
            }
        }
    }

    [Fact]
    public void FirstWalkAtAnEdgeTurnsAwayOnTheFirstTick()
    {
        foreach (var (x, away) in new[] { (Wide, Facing.Left), (0.0, Facing.Right) })
        {
            for (ulong seed = 0; seed < 200; seed++)
            {
                var e = Make(startX: x, seed: seed);
                Assert.Equal(PetAction.Walk, e.Snapshot.Action);
                e.Tick(Dt, 0, Wide);
                Assert.True(e.Snapshot.Facing == away, $"x {x} seed {seed}");
                Assert.True(e.Snapshot.Action == PetAction.Walk, $"x {x} seed {seed}");
                Assert.True(e.StepIndex == 0, $"first walk still playing, x {x} seed {seed}");
                Assert.True(e.Snapshot.X != x, $"x {x} seed {seed}");
            }
        }
    }

    [Fact]
    public void FirstWalkWithRoomKeepsItsRandomFacing()
    {
        var facings = new HashSet<Facing>();
        for (ulong seed = 0; seed < 40; seed++)
        {
            var e = Make(startX: 720, seed: seed);
            var facing = e.Snapshot.Facing;
            e.Tick(Dt, 0, Wide);
            Assert.Equal(facing, e.Snapshot.Facing);
            facings.Add(facing);
        }
        Assert.True(facings.SetEquals([Facing.Left, Facing.Right]));
    }
}

using static Miploo.Core.Tests.BehaviorTestSupport;

namespace Miploo.Core.Tests;

public class BehaviorEngineTests
{
    private static BehaviorEngine Make(IEnumerable<PetAction> actions, double startX = 100, ulong seed = 42) =>
        Engine(actions, startX, seed);

    [Fact]
    public void StartsWalking()
    {
        var e = Make(AllActions);
        Assert.Equal(PetAction.Walk, e.Snapshot.Action);
        Assert.Equal(100, e.Snapshot.X);
        Assert.Equal(0, e.Snapshot.ElapsedInAction);
    }

    [Fact]
    public void WalkOnlyNeverLeavesWalk()
    {
        var e = Make([PetAction.Walk]);
        for (var i = 0; i < 2_000; i++)
        {
            e.Tick(0.1, 0, 1000);
            Assert.Equal(PetAction.Walk, e.Snapshot.Action);
        }
    }

    [Fact]
    public void WalkMovesFortyPointsPerSecond()
    {
        ulong seed = 0;
        var e = Make([PetAction.Walk], seed: seed);
        while (e.Snapshot.Facing != Facing.Right)
        {
            seed++;
            e = Make([PetAction.Walk], seed: seed);
        }
        // Eases in over 0.3 s: 6 pt in the ramp, then full speed.
        e.Tick(0.5, 0, 1000);
        Assert.Equal(114, e.Snapshot.X, 1e-9);
        e.Tick(0.5, 0, 1000);
        Assert.Equal(134, e.Snapshot.X, 1e-9);
        Assert.Equal(PetAction.Walk, e.Snapshot.Action);
    }

    /// <summary>At an edge the pet stops facing it and turns only when its next walk starts.</summary>
    [Fact]
    public void StopsAtEdgesAndTurnsOnlyWhenWalkingAgain()
    {
        var e = Make([PetAction.Walk], startX: 150);
        var reachedMax = false;
        var reachedMin = false;
        for (var i = 0; i < 5_000; i++)
        {
            var before = e.Snapshot;
            e.Tick(0.1, 0, 300);
            var s = e.Snapshot;
            Assert.True(s.X >= 0);
            Assert.True(s.X <= 300);
            if (s.X != before.X && s.X == 300)
            {
                reachedMax = true;
                Assert.Equal(Facing.Right, s.Facing);
                Assert.True(s.HoldsFirstFrame, "stands on arrival");
            }
            if (s.X != before.X && s.X == 0)
            {
                reachedMin = true;
                Assert.Equal(Facing.Left, s.Facing);
                Assert.True(s.HoldsFirstFrame, "stands on arrival");
            }
            if (s.Facing != before.Facing)
            {
                Assert.False(s.HoldsFirstFrame, "turns only when a walk starts");
                Assert.Equal(0, s.ElapsedInAction);
            }
        }
        Assert.True(reachedMax);
        Assert.True(reachedMin);
    }

    [Fact]
    public void OnlyImportedActionsAreChosen()
    {
        var e = Make([PetAction.Walk, PetAction.Sit]);
        var seen = new HashSet<PetAction>();
        for (var i = 0; i < 20_000; i++)
        {
            e.Tick(0.1, 0, 1000);
            seen.Add(e.Snapshot.Action);
        }
        Assert.True(seen.IsSubsetOf([PetAction.Walk, PetAction.Sit]));
        Assert.True(seen.SetEquals([PetAction.Walk, PetAction.Sit]));
    }

    [Fact]
    public void StartsWithStroll()
    {
        var e = Make(AllActions);
        Assert.Equal(Routine.Stroll, e.Snapshot.Routine);
        Assert.False(e.Snapshot.HoldsFirstFrame);
    }

    /// <summary>Plays <paramref name="routine"/> from its start and returns the action of every step until
    /// another routine begins.</summary>
    private static List<PetAction> StepActions(Routine routine, IEnumerable<PetAction> actions, ulong seed = 5)
    {
        var e = Make(actions, seed: seed);
        e.Begin(routine);
        var result = new List<PetAction> { e.Snapshot.Action };
        for (var i = 0; i < 100; i++)
        {
            e.Tick(1_000, 0, 1000);
            if (e.Snapshot.Routine != routine)
            {
                break;
            }
            result.Add(e.Snapshot.Action);
        }
        return result;
    }

    [Fact]
    public void NapPlaysStretchSleepStretchIdleInOrder()
    {
        Assert.Equal(
            [PetAction.Stretch, PetAction.Sleep, PetAction.Stretch, PetAction.Idle],
            StepActions(Routine.Nap, AllActions));
    }

    [Fact]
    public void MissingStepIsSkipped()
    {
        Assert.Equal([PetAction.Sleep, PetAction.Idle], StepActions(Routine.Nap, AllExcept(PetAction.Stretch)));
    }

    [Fact]
    public void WalkOnlyPetMostlyWalksWithHeldPauses()
    {
        var e = Make([PetAction.Walk]);
        var heldTicks = 0;
        var movingTicks = 0;
        for (var i = 0; i < 18_000; i++)
        {
            var before = e.Snapshot;
            e.Tick(1.0 / 30.0, 0, 1000);
            Assert.Equal(PetAction.Walk, e.Snapshot.Action);
            Assert.Equal(Routine.Stroll, e.Snapshot.Routine);
            if (e.Snapshot.HoldsFirstFrame)
            {
                heldTicks++;
            }
            else
            {
                movingTicks++;
            }
            if (before.HoldsFirstFrame)
            {
                Assert.Equal(before.X, e.Snapshot.X);
            }
        }
        Assert.True(heldTicks > 0);
        Assert.True(movingTicks > heldTicks);
    }

    [Fact]
    public void LookAroundNeedsIdleSprite()
    {
        var noIdle = RoutinePicks([PetAction.Walk, PetAction.Sit, PetAction.Run], count: 2_000);
        Assert.DoesNotContain(Routine.LookAround, noIdle);
        Assert.Contains(Routine.Rest, noIdle);
        Assert.Contains(Routine.Sprint, noIdle);
        Assert.Equal([Routine.Stroll], RoutinePicks([PetAction.Walk], count: 200).ToHashSet());
        Assert.Contains(Routine.LookAround, RoutinePicks([PetAction.Walk, PetAction.Idle], count: 200));
    }

    [Fact]
    public void PauseAfterPlaceIsNotARoutine()
    {
        var pickedLookAround = false;
        for (ulong seed = 0; seed < 200; seed++)
        {
            var e = Make(AllActions, seed: seed);
            e.Begin(Routine.Stroll);
            e.Place(300);
            Assert.True(e.Snapshot.Routine == Routine.Stroll, "a pause reports the last real routine");
            e.Tick(1_000, 0, 1000);
            Assert.Equal(0, e.StepIndex);
            Assert.True(e.Snapshot.Routine != Routine.Stroll, "no repeat of the last real routine");
            if (e.Snapshot.Routine == Routine.LookAround)
            {
                pickedLookAround = true;
            }
        }
        Assert.True(pickedLookAround);
    }

    [Fact]
    public void NapInterruptedBeforeSleepDoesNotStartCooldown()
    {
        var e = Make(AllActions);
        e.Begin(Routine.Nap);
        Assert.Equal(PetAction.Stretch, e.Snapshot.Action);
        e.Place(200);
        Assert.Equal(double.PositiveInfinity, e.TimeSinceNap);

        var petted = Make(AllActions);
        petted.Begin(Routine.Nap);
        for (var i = 0; i < 60; i++)
        {
            petted.SetHovered(true);
            petted.Tick(0.01, 0, 1000);
        }
        Assert.Equal(BehaviorMode.Petted, petted.Snapshot.Mode);
        Assert.Equal(double.PositiveInfinity, petted.TimeSinceNap);
    }

    [Fact]
    public void NapInterruptedOrFinishedAfterSleepStartsCooldown()
    {
        var e = Make(AllActions);
        e.Begin(Routine.Nap);
        e.Tick(1_000, 0, 1000);
        Assert.Equal(PetAction.Sleep, e.Snapshot.Action);
        e.Drop(200, 300);
        Assert.Equal(0, e.TimeSinceNap);

        var finished = Make(AllActions);
        finished.Begin(Routine.Nap);
        for (var i = 0; i < 4; i++)
        {
            finished.Tick(1_000, 0, 1000);
        }
        Assert.NotEqual(Routine.Nap, finished.Snapshot.Routine);
        Assert.Equal(0, finished.TimeSinceNap);
        finished.Tick(1, 0, 1000);
        Assert.Equal(1, finished.TimeSinceNap, 1e-9);
    }

    [Fact]
    public void EmptyPlanFallsBackToStroll()
    {
        // Far from both edges: a walk that reaches an edge ends there.
        var e = Make([PetAction.Walk], startX: 500);
        e.Begin(Routine.Rest, [new RoutineStep(PetAction.Sit, StepLength.Seconds(5, 5))]);
        Assert.Equal(Routine.Stroll, e.Snapshot.Routine);
        Assert.Equal(PetAction.Walk, e.Snapshot.Action);
        Assert.False(e.Snapshot.HoldsFirstFrame);
        for (var i = 0; i < 30; i++)
        {
            e.Tick(0.1, 0, 1000);
        }
        Assert.Equal(3, e.Snapshot.ElapsedInAction, 1e-9);
        Assert.Equal(0, e.StepIndex);
    }

    /// <summary>Returns the first <paramref name="count"/> routines started after the initial one.
    /// Each 1,000 s tick ends exactly one step, so landing on step 0 means a routine just began.</summary>
    private static List<Routine> RoutinePicks(IEnumerable<PetAction> actions, int count, ulong seed = 42)
    {
        var e = Make(actions, seed: seed);
        var picks = new List<Routine>();
        while (picks.Count < count)
        {
            e.Tick(1_000, 0, 1000);
            if (e.StepIndex == 0)
            {
                picks.Add(e.Snapshot.Routine);
            }
        }
        return picks;
    }

    [Fact]
    public void IneligibleRoutineNeverPicked()
    {
        var noSleep = RoutinePicks(AllExcept(PetAction.Sleep), count: 2_000);
        Assert.DoesNotContain(Routine.Nap, noSleep);
        var noRun = RoutinePicks(AllExcept(PetAction.Run), count: 2_000);
        Assert.DoesNotContain(Routine.Sprint, noRun);
        Assert.Contains(Routine.Nap, noRun);
    }

    [Fact]
    public void SameRoutineNotRepeated()
    {
        var previous = Routine.Stroll;
        foreach (var routine in RoutinePicks(AllActions, count: 2_000))
        {
            Assert.NotEqual(previous, routine);
            previous = routine;
        }
    }

    [Fact]
    public void RoutineWeightsRoughlyHold()
    {
        var counts = RoutinePicks(AllActions, count: 20_000).CountBy(routine => routine)
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        int Count(Routine routine) => counts.GetValueOrDefault(routine);
        foreach (var routine in Routine.AllCases.Where(r => r != Routine.Stroll))
        {
            Assert.True(Count(Routine.Stroll) > Count(routine), $"{routine}");
        }
        foreach (var routine in Routine.AllCases.Where(r => r != Routine.Sprint))
        {
            Assert.True(Count(Routine.Sprint) < Count(routine), $"{routine}");
        }
    }

    [Fact]
    public void NapCooldown()
    {
        var e = Make(AllActions, seed: 9);
        const double dt = 0.5;
        double? sinceNapEnded = null;
        var napsChecked = 0;
        var previous = e.Snapshot.Routine;
        for (var i = 0; i < 200_000; i++)
        {
            e.Tick(dt, 0, 1000);
            if (sinceNapEnded is { } since)
            {
                sinceNapEnded = since + dt;
            }
            var current = e.Snapshot.Routine;
            if (current == previous)
            {
                continue;
            }
            if (previous == Routine.Nap)
            {
                sinceNapEnded = 0;
            }
            if (current == Routine.Nap && sinceNapEnded is { } sinceEnd)
            {
                Assert.True(sinceEnd >= BehaviorEngine.NapCooldown - 1e-9);
                napsChecked++;
            }
            previous = current;
        }
        Assert.Equal(120, BehaviorEngine.NapCooldown);
        Assert.True(napsChecked > 10, $"{napsChecked} naps checked");
    }

    [Fact]
    public void ReactiveActionsNeverChosen()
    {
        var e = Make(AllActions);
        for (var i = 0; i < 18_000; i++)
        {
            e.Tick(1.0 / 30.0, 0, 1000);
            Assert.False(e.Snapshot.Action.IsReactive);
        }
    }

    [Fact]
    public void SameSeedGivesSameSnapshots()
    {
        var a = Make(AllActions, seed: 77);
        var b = Make(AllActions, seed: 77);
        for (var i = 0; i < 20_000; i++)
        {
            var dt = i % 3 == 0 ? 0.05 : 0.2;
            a.Tick(dt, 0, 800);
            b.Tick(dt, 0, 800);
            Assert.Equal(a.Snapshot, b.Snapshot);
        }
    }

    [Fact]
    public void StretchLastsOnePlaythrough()
    {
        var e = Make(AllActions, seed: 11);
        e.Begin(Routine.Nap);
        Assert.Equal(PetAction.Stretch, e.Snapshot.Action);
        Assert.Equal(0, e.Snapshot.ElapsedInAction);

        for (var i = 0; i < 99; i++)
        {
            e.Tick(0.01, 0, 1000);
        }
        Assert.Equal(0.99, e.Snapshot.ElapsedInAction, 1e-6);
        Assert.Equal(PetAction.Stretch, e.Snapshot.Action);

        e.Tick(0.02, 0, 1000);
        Assert.Equal(PetAction.Sleep, e.Snapshot.Action);
    }

    [Fact]
    public void ShrunkBoundsClampPosition()
    {
        var e = Make([PetAction.Walk], startX: 900);
        e.Tick(0.1, 0, 500);
        Assert.True(e.Snapshot.X <= 500);
        Assert.True(e.Snapshot.X >= 0);
    }

    [Fact]
    public void PlaceRestartsAtGivenX()
    {
        var e = Make(AllActions);
        for (var i = 0; i < 37; i++)
        {
            e.Tick(0.1, 0, 1000);
        }
        e.Place(250);
        Assert.Equal(250, e.Snapshot.X);
        Assert.Equal(PetAction.Idle, e.Snapshot.Action);
        Assert.False(e.Snapshot.HoldsFirstFrame);
        Assert.Equal(0, e.Snapshot.ElapsedInAction);
        e.Tick(2.5, 0, 1000);
        Assert.Equal(250, e.Snapshot.X);
        Assert.Equal(PetAction.Idle, e.Snapshot.Action);

        var walkOnly = Make([PetAction.Walk]);
        walkOnly.Tick(1, 0, 1000);
        walkOnly.Place(40);
        Assert.Equal(40, walkOnly.Snapshot.X);
        Assert.Equal(PetAction.Walk, walkOnly.Snapshot.Action);
        Assert.True(walkOnly.Snapshot.HoldsFirstFrame);
        Assert.Equal(0, walkOnly.Snapshot.ElapsedInAction);
        walkOnly.Tick(2.5, 0, 1000);
        Assert.Equal(40, walkOnly.Snapshot.X);
    }

    [Fact]
    public void FrameIndexLoopsAndClamps()
    {
        var timing = new ActionTiming(8, 8);
        Assert.Equal(0, ActionTiming.FrameIndex(1.0, timing, loops: true));
        Assert.Equal(4, ActionTiming.FrameIndex(0.5, timing, loops: true));
        Assert.Equal(7, ActionTiming.FrameIndex(5.0, timing, loops: false));
        Assert.Equal(4, ActionTiming.FrameIndex(0.5, timing, loops: false));
        Assert.Equal(0, ActionTiming.FrameIndex(1, new ActionTiming(0, 8), loops: true));
        Assert.Equal(0, ActionTiming.FrameIndex(1, new ActionTiming(8, 0), loops: true));
    }

    [Fact]
    public void InvalidDeltaIsIgnored()
    {
        var e = Make([PetAction.Walk]);
        var start = e.Snapshot;
        e.Tick(0, 0, 1000);
        e.Tick(-1, 0, 1000);
        e.Tick(double.NaN, 0, 1000);
        e.Tick(double.PositiveInfinity, 0, 1000);
        Assert.Equal(start, e.Snapshot);
    }

    [Fact]
    public void HugeDeltaMakesOneTransition()
    {
        var e = Make([PetAction.Walk, PetAction.Idle]);
        e.Tick(1_000_000, 0, 1000);
        Assert.Equal(PetAction.Idle, e.Snapshot.Action);
        Assert.Equal(0, e.Snapshot.ElapsedInAction);
        Assert.True(e.Snapshot.X >= 0);
        Assert.True(e.Snapshot.X <= 1000);
    }

    [Fact]
    public void PetWiderThanScreenStaysAtMinX()
    {
        var e = Make([PetAction.Walk], startX: 300);
        for (var i = 0; i < 50; i++)
        {
            e.Tick(0.1, 20, 10);
            Assert.Equal(20, e.Snapshot.X);
        }
    }

    [Fact]
    public void RequiresAWalkAction()
    {
        // Swift: precondition(actions[.walk] != nil); the port throws instead of trapping.
        Assert.Throws<ArgumentException>(() => Make([PetAction.Idle]));
    }
}

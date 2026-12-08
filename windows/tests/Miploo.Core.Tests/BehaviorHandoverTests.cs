using static Miploo.Core.Tests.BehaviorTestSupport;

namespace Miploo.Core.Tests;

/// <summary>A run that hands over to a walk without stopping, and braking before the screen edge.</summary>
public class BehaviorHandoverTests
{
    private const double Wide = 1440.0;

    private static BehaviorEngine Make(double startX, ulong seed = 42) => Engine(AllActions, startX, seed);

    /// <summary>One tick of a recorded run.</summary>
    private readonly record struct TickRecord(PetAction Action, int StepIndex, double Distance, double X);

    /// <summary>Plays from the current step until the plan's step 2 (or a new routine) starts.</summary>
    private static List<TickRecord> Record(BehaviorEngine e, double dt, double minX, double maxX)
    {
        var ticks = new List<TickRecord>();
        for (var i = 0; i < (int)(60 / dt); i++)
        {
            var before = e.Snapshot.X;
            e.Tick(dt, minX, maxX);
            ticks.Add(new TickRecord(e.Snapshot.Action, e.StepIndex, Math.Abs(e.Snapshot.X - before), e.Snapshot.X));
            if (e.Snapshot.Action == PetAction.Idle)
            {
                break;
            }
        }
        return ticks;
    }

    private static readonly RoutineStep[] SprintSteps =
    [
        new(PetAction.Run, StepLength.Seconds(3, 3)),
        new(PetAction.Walk, StepLength.Playthrough),
        new(PetAction.Idle, StepLength.Seconds(2, 2)),
    ];

    // MARK: - Run hands over to walk

    [Fact]
    public void RunHandsOverToWalkWithoutStopping()
    {
        const double dt = 1.0 / 30.0;
        var e = Make(startX: 0);
        e.Tick(0.01, -1e9, 1e9);
        e.Begin(Routine.Sprint, SprintSteps);
        var ticks = Record(e, dt, -1e9, 1e9);
        var speeds = ticks.Select(t => t.Distance / dt).ToList();
        var lastFullRun = Enumerable.Range(0, ticks.Count)
            .LastOrDefault(i => ticks[i].Action == PetAction.Run && speeds[i] > 110 - 1e-6, -1);
        var firstWalk = ticks.FindIndex(t => t.Action == PetAction.Walk);
        Assert.True(lastFullRun >= 0 && firstWalk >= 0, "no run then walk");
        Assert.Equal(40, speeds[firstWalk + 1], 1e-6); // the walk starts at full walk speed
        // The walk lasts one cycle (0.89 s); its ease-out is the last 0.3 s.
        var walkTicks = Enumerable.Range(0, ticks.Count).Where(i => ticks[i].Action == PetAction.Walk).ToList();
        var easeOutStart = walkTicks[0] + (int)Math.Floor((8.0 / 9.0 - 0.3) / dt) - 1;
        for (var i = lastFullRun; i <= easeOutStart; i++)
        {
            Assert.True(speeds[i] >= 40 - 1e-6, $"tick {i} {ticks[i].Action}");
        }
        var run = ticks.Skip(lastFullRun).Where(t => t.Action == PetAction.Run).Select(t => t.Distance).ToList();
        Assert.True(run.Count > 5, "the run eases over 0.3 s");
        Assert.Equal(run.OrderDescending().ToList(), run); // the run slows down steadily
        Assert.True(speeds[ticks.Count - 2] < 40 * 0.25, "the walk still eases out to 0");
    }

    [Fact]
    public void HandoverTravelDoesNotDependOnTickRate()
    {
        double Travel(double dt)
        {
            var e = Make(startX: 0);
            e.Tick(0.01, -1e9, 1e9);
            e.Begin(Routine.Sprint, SprintSteps);
            var start = e.Snapshot.X;
            Record(e, dt, -1e9, 1e9);
            return Math.Abs(e.Snapshot.X - start);
        }
        var fast = Travel(1.0 / 30.0);
        var slow = Travel(1.0 / 5.0);
        Assert.True(fast > 300);
        Assert.Equal(fast, slow, 0.5);
    }

    [Fact]
    public void RampWithLevels()
    {
        var run = new SpeedRamp(2, startLevel: 0, endLevel: 40.0 / 110.0);
        Assert.Equal((1 + 40.0 / 110.0) / 2, run.Factor(1.85), 1e-12);
        Assert.Equal(40.0 / 110.0, run.Factor(2), 1e-12);
        Assert.Equal(0.3 * (1 + 40.0 / 110.0) / 2, run.Distance(1.7, 2), 1e-12);
        var walk = new SpeedRamp(1, startLevel: 1, endLevel: 0);
        Assert.Equal(1, walk.Factor(0));
        Assert.Equal(0.85, walk.Distance(0, 1), 1e-12);
        Assert.Equal(0.85, walk.Distance(0, 0.4) + walk.Distance(0.4, 1), 1e-12);
    }

    // MARK: - Braking before the edge

    /// <summary>Heads right from <c>Wide - 400</c> at full speed into the right edge with one long moving step.</summary>
    private static List<TickRecord> ApproachEdge(PetAction action, double dt)
    {
        for (ulong seed = 0; seed < 100; seed++)
        {
            var e = Make(startX: 720, seed: seed);
            e.Place(Wide - 400);
            e.Tick(0.01, 0, Wide);
            e.Begin(Routine.Sprint,
                [new RoutineStep(action, StepLength.Seconds(30, 30)), new RoutineStep(PetAction.Idle, StepLength.Seconds(5, 5))]);
            if (e.Snapshot.Facing != Facing.Right)
            {
                continue;
            }
            return Record(e, dt, 0, Wide);
        }
        Assert.Fail("never faced right");
        return [];
    }

    [Fact]
    public void BrakesSmoothlyIntoTheEdge()
    {
        const double dt = 1.0 / 30.0;
        foreach (var (action, speed) in new[] { (PetAction.Walk, 40.0), (PetAction.Run, 110.0) })
        {
            var ticks = ApproachEdge(action, dt);
            Assert.True(ticks.Count > 10, $"{action}");
            var last = ticks[^1];
            Assert.True(last.X == Wide, $"{action} ends at the edge");
            Assert.True(last.Action == PetAction.Idle, $"{action} stands on arrival");
            Assert.All(ticks, t => Assert.True(t.X <= Wide));
            var fullTick = speed * dt;
            var moving = ticks.Take(ticks.Count - 1).ToList();
            var braking = moving.FindLastIndex(t => t.Distance > fullTick - 1e-6);
            Assert.True(braking >= 0, $"{action} never reached full speed");
            var stretch = moving.Skip(braking).Select(t => t.Distance).ToList();
            Assert.True(stretch.Count > 3, $"{action} brakes over several ticks");
            for (var i = 1; i < stretch.Count; i++)
            {
                Assert.True(stretch[i] <= stretch[i - 1] + 1e-9, $"{action} slows monotonically");
            }
            Assert.True(last.Distance < 0.25 * fullTick, $"{action} arrival tick");
            Assert.True(moving[^1].Distance < 0.25 * fullTick, $"{action} tick before the end");
        }
    }

    [Fact]
    public void BrakingAtFiveHertzStillEndsAtTheEdge()
    {
        const double dt = 1.0 / 5.0;
        foreach (var (action, speed) in new[] { (PetAction.Walk, 40.0), (PetAction.Run, 110.0) })
        {
            var ticks = ApproachEdge(action, dt);
            Assert.NotEmpty(ticks);
            var last = ticks[^1];
            Assert.Equal(Wide, last.X);
            Assert.Equal(PetAction.Idle, last.Action);
            Assert.All(ticks, t => Assert.True(t.X <= Wide));
            Assert.True(last.Distance < 0.5 * speed * dt, $"{action}: no jump from full speed to 0");
        }
    }

    [Fact]
    public void BrakingNeverCrawls()
    {
        var ticks = ApproachEdge(PetAction.Walk, 1.0 / 120.0);
        Assert.Equal(Wide, ticks[^1].X);
        var slow = ticks.Count(t => t.Action == PetAction.Walk && t.Distance < 1e-3);
        Assert.True(slow < 5, "no long crawl toward the edge");
    }
}

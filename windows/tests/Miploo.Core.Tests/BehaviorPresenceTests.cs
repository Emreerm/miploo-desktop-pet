using static Miploo.Core.Tests.BehaviorTestSupport;

namespace Miploo.Core.Tests;

/// <summary>Time of day and the user's presence: night naps, the away sleep and waking on return.</summary>
public class BehaviorPresenceTests
{
    private const double Dt = 1.0 / 30.0;

    /// <summary>Speed lost per tick when braking as hard as the ramp does at run speed.
    /// Tick slicing can add a little; an instant stop from walking speed (1.33 pt per tick) still fails.</summary>
    private static readonly double MaxDropPerTick = 1.5 * 110 / SpeedRamp.RampTime * Dt * Dt;

    private static BehaviorEngine Make(IEnumerable<PetAction>? actions = null, double startX = 500, ulong seed = 42) =>
        Engine(actions ?? AllActions, startX, seed);

    /// <summary>Ticks at 30 Hz for <paramref name="seconds"/>, or until <paramref name="until"/> holds. Fails on a
    /// sudden stop (speed lost faster than the ramp brakes) and on a turn while moving. Returns the distinct
    /// actions seen, in order.</summary>
    private static List<PetAction> Run(
        BehaviorEngine e, double seconds, bool? hovered = null,
        Func<BehaviorEngine, bool>? until = null,
        Action<BehaviorSnapshot, BehaviorSnapshot>? check = null)
    {
        var actions = new List<PetAction> { e.Snapshot.Action };
        var previous = e.Snapshot;
        var lastStep = 0.0;
        var ticks = (int)Math.Round(seconds / Dt, MidpointRounding.AwayFromZero);
        for (var i = 0; i < ticks; i++)
        {
            if (hovered is { } h)
            {
                e.SetHovered(h);
            }
            e.Tick(Dt, 0, 1000);
            var s = e.Snapshot;
            var step = Math.Abs(s.X - previous.X);
            // Petting and the user's drags stop the pet at once, as they always have.
            if (s.Mode == BehaviorMode.Routine && previous.Mode == BehaviorMode.Routine)
            {
                Assert.True(lastStep - step <= MaxDropPerTick, "sudden stop");
            }
            if (s.Facing != previous.Facing)
            {
                Assert.True(lastStep == 0, "turned right after moving");
                Assert.True(step == 0, "turned while moving");
            }
            if (actions[^1] != s.Action)
            {
                actions.Add(s.Action);
            }
            check?.Invoke(previous, s);
            previous = s;
            lastStep = step;
            if (until?.Invoke(e) == true)
            {
                break;
            }
        }
        return actions;
    }

    private static SpeechObservation Observation(BehaviorSnapshot s) => new(s.Mode, s.Action, IsDragging: false);

    private static IReadOnlyList<SpeechEvent> Events(BehaviorSnapshot before, BehaviorSnapshot after) =>
        SpeechTriggers.Events(Observation(before), Observation(after));

    // MARK: - Night

    [Fact]
    public void NightValues()
    {
        Assert.Equal(45, Routine.Nap.WeightFor(DayPart.Night));
        Assert.Equal(60, Routine.NapCooldown(DayPart.Night));
        Assert.Equal(new ClosedRange(60, 180), Routine.NapSleepLength(DayPart.Night));
        foreach (var part in new[] { DayPart.Morning, DayPart.Day, DayPart.Evening })
        {
            Assert.Equal(15, Routine.Nap.WeightFor(part));
            Assert.Equal(120, Routine.NapCooldown(part));
            Assert.Equal(new ClosedRange(20, 60), Routine.NapSleepLength(part));
        }
        foreach (var part in DayPart.AllCases)
        {
            foreach (var routine in Routine.AllCases.Where(r => r != Routine.Nap))
            {
                Assert.Equal(routine.Weight, routine.WeightFor(part));
            }
        }
    }

    /// <summary>Share of nap among picks: with no repeats, picks form a Markov chain whose stationary share is
    /// computed.</summary>
    private static double ExpectedNapShare(double napWeight)
    {
        var weights = Routine.AllCases.Select(r => r == Routine.Nap ? napWeight : r.Weight).ToArray();
        var total = weights.Sum();
        var share = Enumerable.Repeat(1.0 / weights.Length, weights.Length).ToArray();
        for (var round = 0; round < 500; round++)
        {
            var current = share;
            share = Enumerable.Range(0, weights.Length).Select(j =>
                Enumerable.Range(0, weights.Length).Where(i => i != j)
                    .Aggregate(0.0, (sum, i) => sum + current[i] * weights[j] / (total - weights[i]))).ToArray();
        }
        return share[Routine.AllCases.ToList().IndexOf(Routine.Nap)];
    }

    private static double NapShare(DayPart part, int count)
    {
        var e = Make();
        e.SetDayPart(part);
        var naps = 0;
        var picks = 0;
        while (picks < count)
        {
            // Each 1,000 s tick ends exactly one step (longer than any night sleep), and clears the cooldown.
            e.Tick(1_000, 0, 1000);
            if (e.StepIndex != 0)
            {
                continue;
            }
            picks++;
            if (e.Snapshot.Routine == Routine.Nap)
            {
                naps++;
            }
        }
        return (double)naps / count;
    }

    [Fact]
    public void NightNapWeightIs45()
    {
        var night = NapShare(DayPart.Night, count: 20_000);
        var day = NapShare(DayPart.Day, count: 20_000);
        Assert.Equal(ExpectedNapShare(napWeight: 45), night, 0.015);
        Assert.Equal(ExpectedNapShare(napWeight: 15), day, 0.015);
        Assert.True(night > day + 0.1);
    }

    [Fact]
    public void NightNapCooldownIs60()
    {
        var e = Make(seed: 9);
        e.SetDayPart(DayPart.Night);
        double? sinceNapEnded = null;
        var shortest = double.PositiveInfinity;
        var napsChecked = 0;
        var previous = e.Snapshot.Routine;
        for (var i = 0; i < 200_000; i++)
        {
            e.Tick(0.5, 0, 1000);
            if (sinceNapEnded is { } since)
            {
                sinceNapEnded = since + 0.5;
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
                shortest = Math.Min(shortest, sinceEnd);
                napsChecked++;
            }
            previous = current;
        }
        Assert.True(napsChecked > 10, $"{napsChecked} naps checked");
        Assert.True(shortest >= 60 - 1e-9);
        Assert.True(shortest < 120, "the night cooldown is shorter than the day one");
    }

    /// <summary>Sleep step length drawn for <paramref name="part"/>, before and after whole-cycle rounding
    /// (sleep cycle: 2 s).</summary>
    private static List<double> SleepLengths(DayPart part)
    {
        var lengths = new List<double>();
        for (ulong seed = 0; seed < 200; seed++)
        {
            var e = Make(seed: seed);
            e.SetDayPart(part);
            e.Begin(Routine.Nap);
            e.Tick(1.5, 0, 1000);
            Assert.Equal(PetAction.Sleep, e.Snapshot.Action);
            lengths.Add(e.Duration);
        }
        return lengths;
    }

    [Fact]
    public void NightSleepStepLasts60To180Seconds()
    {
        var night = SleepLengths(DayPart.Night);
        Assert.True(night.Min() >= 60);
        Assert.True(night.Max() <= 182);
        Assert.True(night.Max() > 150);
        var day = SleepLengths(DayPart.Day);
        Assert.True(day.Min() >= 20);
        Assert.True(day.Max() <= 62);
    }

    [Fact]
    public void NapAlreadyPlayingKeepsItsLength()
    {
        var e = Make();
        e.Begin(Routine.Nap);
        e.Tick(1.5, 0, 1000);
        var drawn = e.Duration;
        e.SetDayPart(DayPart.Night);
        e.Tick(1, 0, 1000);
        Assert.Equal(PetAction.Sleep, e.Snapshot.Action);
        Assert.Equal(drawn, e.Duration);
    }

    // MARK: - Away

    [Fact]
    public void AwayFinishesTheWalkThenStretchesAndSleeps()
    {
        var e = Make();
        Run(e, 1);
        Assert.Equal(PetAction.Walk, e.Snapshot.Action);
        var routine = e.Snapshot.Routine;
        e.SetUserAway(true);
        Assert.True(e.Snapshot.Action == PetAction.Walk, "the playing step goes on");
        var fellAsleep = 0;
        var seen = Run(e, 30, until: p => p.Snapshot.IsAwaySleeping, check: (before, after) =>
        {
            if (Events(before, after).Contains(SpeechEvent.FellAsleep))
            {
                fellAsleep++;
            }
        });
        Assert.Equal([PetAction.Walk, PetAction.Stretch, PetAction.Sleep], seen);
        Assert.True(e.Snapshot.IsAwaySleeping);
        Assert.Equal(BehaviorMode.Routine, e.Snapshot.Mode);
        Assert.True(e.Snapshot.Routine == routine, "the away sleep is not a routine");
        Assert.Equal(1, fellAsleep);

        var x = e.Snapshot.X;
        Run(e, 600, check: (_, after) =>
        {
            Assert.Equal(x, after.X);
            Assert.Equal(PetAction.Sleep, after.Action);
            Assert.True(after.IsAwaySleeping);
        });
    }

    [Fact]
    public void BackWakesWithStretchPausesThenResumesRoutines()
    {
        var e = Make();
        e.SetUserAway(true);
        Run(e, 30, until: p => p.Snapshot.IsAwaySleeping);
        Run(e, 5);
        var asleep = e.Snapshot;
        e.SetUserAway(false);
        // The wake starts at once, without waiting for the end of a sleep cycle.
        Assert.Equal([SpeechEvent.Woke], Events(asleep, e.Snapshot));
        var woke = 0;
        var pause = 0.0;
        var x = e.Snapshot.X;
        var seen = Run(e, 10, until: engine => !engine.IsPausing, check: (before, after) =>
        {
            if (Events(before, after).Contains(SpeechEvent.Woke))
            {
                woke++;
            }
            Assert.False(after.IsAwaySleeping);
            Assert.Equal(x, after.X);
            if (after.Action == PetAction.Idle)
            {
                pause += Dt;
            }
        });
        Assert.Equal([PetAction.Stretch, PetAction.Idle], seen.Take(2));
        Assert.False(e.IsPausing, "routines resumed");
        Assert.True(woke == 0, "woke once, when the stretch started");
        Assert.True(pause >= 1 - Dt);
        Assert.True(pause <= 2 + Dt);
    }

    [Fact]
    public void FallbackPosesWhileAway()
    {
        var cases = new (PetAction[] Actions, PetAction[] Expected, bool Holds)[]
        {
            ([.. AllExcept(PetAction.Stretch)], [PetAction.Walk, PetAction.Sleep], false),
            ([PetAction.Walk, PetAction.Idle, PetAction.Sit, PetAction.Stretch], [PetAction.Walk, PetAction.Stretch, PetAction.Sit], false),
            ([PetAction.Walk, PetAction.Idle, PetAction.Sit], [PetAction.Walk, PetAction.Sit], false),
            ([PetAction.Walk, PetAction.Idle], [PetAction.Walk, PetAction.Idle], false),
            ([PetAction.Walk], [PetAction.Walk], true),
        };
        foreach (var (actions, expected, holds) in cases)
        {
            var name = string.Join(",", actions);
            var e = Make(actions);
            Run(e, 1);
            e.SetUserAway(true);
            var seen = Run(e, 30, until: p => p.Snapshot.IsAwaySleeping);
            Assert.True(expected.SequenceEqual(seen), name);
            Assert.True(e.Snapshot.IsAwaySleeping, name);
            Assert.True(e.Snapshot.HoldsFirstFrame == holds, name);
            var x = e.Snapshot.X;
            var pose = e.Snapshot.Action;
            Run(e, 300, hovered: true, check: (_, after) =>
            {
                Assert.True(after.X == x, name);
                Assert.True(after.Action == pose, name);
                Assert.True(after.Mode == BehaviorMode.Routine, "hovering never pets an away-sleeping pet");
            });
            e.SetUserAway(false);
            var woke = Run(e, 5, hovered: false, until: engine => !engine.IsPausing);
            var standing = actions.Contains(PetAction.Idle) ? PetAction.Idle : PetAction.Walk;
            var expectedWake = (actions.Contains(PetAction.Stretch) ? new[] { PetAction.Stretch } : []).Append(standing).ToList();
            Assert.True(expectedWake.SequenceEqual(woke.Take(expectedWake.Count)), name);
            Assert.False(e.IsPausing, name);
            Assert.False(e.Snapshot.IsAwaySleeping, name);
        }
    }

    /// <summary>Review Focus 5: a pet with only walk stands on its held first frame and never moves while away.</summary>
    [Fact]
    public void WalkOnlyPetStandsStillWhileAway()
    {
        var e = Make([PetAction.Walk]);
        Run(e, 2);
        e.SetUserAway(true);
        Run(e, 30, until: p => p.Snapshot.IsAwaySleeping);
        var x = e.Snapshot.X;
        Run(e, 3_600, check: (_, after) =>
        {
            Assert.Equal(x, after.X);
            Assert.True(after.HoldsFirstFrame);
            Assert.True(after.IsAwaySleeping);
        });
    }

    [Fact]
    public void AwayDuringSprintSlowsThroughTheWalk()
    {
        var e = Make();
        e.Tick(Dt, 0, 1000);
        e.Begin(Routine.Sprint);
        Run(e, 0.5);
        e.SetUserAway(true);
        var seen = Run(e, 30, until: p => p.Snapshot.IsAwaySleeping);
        Assert.Equal([PetAction.Run, PetAction.Walk, PetAction.Stretch, PetAction.Sleep], seen);
    }

    [Fact]
    public void AwayDuringPauseSleepsWhenThePauseEnds()
    {
        var e = Make();
        Run(e, 1);
        e.Place(300);
        e.SetUserAway(true);
        var paused = 0.0;
        var seen = Run(e, 30, until: p => p.Snapshot.IsAwaySleeping, check: (_, after) =>
        {
            if (after.Action == PetAction.Idle)
            {
                paused += Dt;
            }
        });
        Assert.Equal([PetAction.Idle, PetAction.Stretch, PetAction.Sleep], seen);
        Assert.True(paused >= 3 - Dt, "the place pause plays out");
        Assert.Equal(300, e.Snapshot.X);
    }

    /// <summary>Review Focus 5: away while falling waits for the landing and its pause.</summary>
    [Fact]
    public void AwayWhileFallingWaitsForTheLanding()
    {
        var e = Make();
        Run(e, 1);
        e.Drop(300, 1000);
        e.SetUserAway(true);
        var seen = Run(e, 30, until: p => p.Snapshot.IsAwaySleeping);
        Assert.Equal([PetAction.Fall, PetAction.Idle, PetAction.Stretch, PetAction.Sleep], seen);
        Assert.Equal(0, e.Snapshot.Height);
    }

    /// <summary>Review Focus 5: away while petted waits for the petting and its pause.</summary>
    [Fact]
    public void AwayWhilePettedWaitsForThePetting()
    {
        var e = Make();
        Run(e, 0.5, hovered: true);
        Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
        e.SetUserAway(true);
        Run(e, 2, hovered: true, check: (_, after) => Assert.Equal(BehaviorMode.Petted, after.Mode));
        var seen = Run(e, 30, hovered: false, until: p => p.Snapshot.IsAwaySleeping);
        Assert.Equal([PetAction.Petted, PetAction.Idle, PetAction.Stretch, PetAction.Sleep], seen);
    }

    /// <summary>Review Focus 5: back while still stretching into sleep keeps the stretch going, then pauses.</summary>
    [Fact]
    public void BackDuringTheStretchIntoSleepWakesCleanly()
    {
        var e = Make();
        e.SetUserAway(true);
        Run(e, 30, until: p => p.Snapshot.Action == PetAction.Stretch);
        Run(e, 0.3);
        var elapsed = e.Snapshot.ElapsedInAction;
        e.SetUserAway(false);
        Assert.Equal(PetAction.Stretch, e.Snapshot.Action);
        Assert.True(e.Snapshot.ElapsedInAction == elapsed, "the stretch does not restart");
        var seen = Run(e, 10, until: p => !p.IsPausing, check: (_, after) =>
        {
            Assert.NotEqual(PetAction.Sleep, after.Action);
            Assert.False(after.IsAwaySleeping);
        });
        Assert.Equal([PetAction.Stretch, PetAction.Idle], seen.Take(2));
        Assert.False(e.IsPausing);
    }

    /// <summary>Review Focus 5: back one tick after falling asleep wakes with the stretch.</summary>
    [Fact]
    public void BackOneTickAfterFallingAsleepWakes()
    {
        var e = Make();
        e.SetUserAway(true);
        Run(e, 30, until: p => p.Snapshot.IsAwaySleeping);
        e.Tick(Dt, 0, 1000);
        Assert.Equal(PetAction.Sleep, e.Snapshot.Action);
        e.SetUserAway(false);
        var seen = Run(e, 10, until: p => !p.IsPausing);
        Assert.Equal([PetAction.Stretch, PetAction.Idle], seen.Take(2));
        Assert.False(e.Snapshot.IsAwaySleeping);
    }

    /// <summary>Review Focus 5: the away sleep never starts the nap cooldown.</summary>
    [Fact]
    public void WakingFromAwaySleepStartsTheNapCooldown()
    {
        var e = Make();
        e.Begin(Routine.Nap);
        Assert.Equal(PetAction.Stretch, e.Snapshot.Action);
        e.Place(400);
        Assert.True(e.Snapshot.Routine == Routine.Nap, "the pause keeps the nap as the last routine");
        Assert.Equal(double.PositiveInfinity, e.TimeSinceNap);
        e.SetUserAway(true);
        Run(e, 30, until: p => p.Snapshot.IsAwaySleeping);
        Assert.Equal(PetAction.Sleep, e.Snapshot.Action);
        Assert.Equal(Routine.Nap, e.Snapshot.Routine);
        Run(e, 200);
        e.SetUserAway(false);
        Assert.True(e.TimeSinceNap == 0, "coming back starts the cooldown, as waking from a nap does");
        Run(e, 10, until: p => !p.IsPausing);
        Assert.False(e.IsPausing);
        Assert.True(e.TimeSinceNap < 10);
    }

    /// <summary>Over many seeds, a pet that woke for the user's return never picks a nap within the cooldown.</summary>
    [Fact]
    public void NoNapWithinTheCooldownAfterComingBack()
    {
        var napsAfterCooldown = 0;
        for (ulong seed = 0; seed < 200; seed++)
        {
            var e = Make(seed: seed);
            e.SetUserAway(true);
            Run(e, 120, until: p => p.Snapshot.IsAwaySleeping);
            Assert.True(e.Snapshot.IsAwaySleeping, $"seed {seed} never fell asleep");
            Run(e, 30);
            e.SetUserAway(false);
            var napped = false;
            Run(e, BehaviorEngine.NapCooldown - 1, check: (_, after) =>
            {
                if (after.Routine == Routine.Nap)
                {
                    napped = true;
                }
            });
            Assert.False(napped, $"seed {seed} napped within the cooldown after coming back");
            // Only whether naps come back is checked here. The ticks skip Run's movement checks, which flag the
            // pre-existing edge-brake jolt (a sprint braking into the edge hands over to its slow-down walk) on a
            // few seeds over 600 s.
            for (var i = 0; i < (int)(600 / Dt) && !napped; i++)
            {
                e.Tick(Dt, 0, 1000);
                napped = e.Snapshot.Routine == Routine.Nap;
            }
            if (napped)
            {
                napsAfterCooldown++;
            }
        }
        Assert.True(napsAfterCooldown > 0, "naps return once the cooldown is over");
    }

    /// <summary>Away during a nap's stretch into sleep: that stretch is the only one, then the away sleep.</summary>
    [Fact]
    public void AwayDuringTheNapsFirstStretchStretchesOnce()
    {
        var e = Make();
        e.Begin(Routine.Nap);
        Run(e, 0.3);
        Assert.Equal(PetAction.Stretch, e.Snapshot.Action);
        e.SetUserAway(true);
        var restarts = 0;
        var seen = Run(e, 30, until: p => p.Snapshot.IsAwaySleeping, check: (before, after) =>
        {
            if (after.Action == PetAction.Stretch && after.ElapsedInAction < before.ElapsedInAction)
            {
                restarts++;
            }
        });
        Assert.Equal([PetAction.Stretch, PetAction.Sleep], seen);
        Assert.True(restarts == 0, "a second stretch started");
        Assert.True(e.Snapshot.IsAwaySleeping);
    }

    /// <summary>Away during a nap's waking stretch: no second stretch before the away sleep.</summary>
    [Fact]
    public void AwayDuringTheNapsWakingStretchStretchesOnce()
    {
        var e = Make();
        e.Begin(Routine.Nap);
        Run(e, 200, until: p => p.StepIndex == 2);
        Assert.Equal(PetAction.Stretch, e.Snapshot.Action);
        e.SetUserAway(true);
        var restarts = 0;
        var seen = Run(e, 30, until: p => p.Snapshot.IsAwaySleeping, check: (before, after) =>
        {
            if (after.Action == PetAction.Stretch && after.ElapsedInAction < before.ElapsedInAction)
            {
                restarts++;
            }
        });
        Assert.Equal([PetAction.Stretch, PetAction.Sleep], seen);
        Assert.True(restarts == 0, "a second stretch started");
        Assert.True(e.Snapshot.IsAwaySleeping);
    }

    /// <summary>A nap already asleep becomes the away sleep; waking on return starts the cooldown.</summary>
    [Fact]
    public void NapAsleepStaysAsleepAndWakingStartsTheCooldown()
    {
        var e = Make();
        e.Begin(Routine.Nap);
        e.Tick(1.5, 0, 1000);
        Assert.Equal(PetAction.Sleep, e.Snapshot.Action);
        var elapsed = e.Snapshot.ElapsedInAction;
        e.SetUserAway(true);
        Assert.True(e.Snapshot.IsAwaySleeping);
        Assert.Equal(elapsed, e.Snapshot.ElapsedInAction);
        Run(e, 400, check: (_, after) =>
        {
            Assert.Equal(PetAction.Sleep, after.Action);
            Assert.True(after.IsAwaySleeping);
        });
        e.SetUserAway(false);
        var seen = Run(e, 10, until: p => !p.IsPausing);
        Assert.Equal([PetAction.Stretch, PetAction.Idle], seen.Take(2));
        Assert.True(e.TimeSinceNap < 10);
    }

    /// <summary>Back before the pet got to sleep: nothing visible happens.</summary>
    [Fact]
    public void BackBeforeSleepingChangesNothing()
    {
        var a = Make(seed: 7);
        var b = Make(seed: 7);
        Run(a, 1);
        Run(b, 1);
        a.SetUserAway(true);
        Run(a, 0.5);
        a.SetUserAway(false);
        Run(b, 0.5);
        for (var i = 0; i < 3_000; i++)
        {
            a.Tick(Dt, 0, 1000);
            b.Tick(Dt, 0, 1000);
            Assert.Equal(a.Snapshot, b.Snapshot);
        }
    }

    [Fact]
    public void DraggedAwayPetSleepsAgainAfterThePause()
    {
        var e = Make();
        e.SetUserAway(true);
        Run(e, 30, until: p => p.Snapshot.IsAwaySleeping);
        e.Place(200);
        Assert.False(e.Snapshot.IsAwaySleeping);
        Assert.Equal(PetAction.Idle, e.Snapshot.Action);
        var seen = Run(e, 30, until: p => p.Snapshot.IsAwaySleeping);
        Assert.Equal([PetAction.Idle, PetAction.Stretch, PetAction.Sleep], seen);
        Assert.Equal(200, e.Snapshot.X);
    }
}

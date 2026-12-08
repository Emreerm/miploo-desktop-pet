using static Miploo.Core.Tests.BehaviorTestSupport;

namespace Miploo.Core.Tests;

public class BehaviorReactionTests
{
    private static BehaviorEngine Make(IEnumerable<PetAction>? actions = null, double startX = 100, ulong seed = 42) =>
        Engine(actions ?? AllActions, startX, seed);

    private static void Run(BehaviorEngine e, double seconds, double dt = 1.0 / 120.0, bool? hovered = null,
                            Action<BehaviorSnapshot>? check = null)
    {
        var ticks = (int)Math.Round(seconds / dt, MidpointRounding.AwayFromZero);
        for (var i = 0; i < ticks; i++)
        {
            if (hovered is { } h)
            {
                e.SetHovered(h);
            }
            e.Tick(dt, 0, 1000);
            check?.Invoke(e.Snapshot);
        }
    }

    [Fact]
    public void Constants()
    {
        Assert.Equal(2000, BehaviorEngine.Gravity);
        Assert.Equal(0.4, BehaviorEngine.HoverDwell);
        Assert.Equal(0.6, BehaviorEngine.HoverLinger);
    }

    // MARK: - Falling

    [Fact]
    public void DropFromThousandPointsLandsAfterOneSecond()
    {
        var e = Make();
        e.Drop(300, 1000);
        Assert.Equal(BehaviorMode.Falling, e.Snapshot.Mode);
        Assert.Equal(1000, e.Snapshot.Height);
        Assert.Equal(0, e.Snapshot.ElapsedInAction);
        for (var i = 1; i <= 126; i++)
        {
            e.Tick(1.0 / 120.0, 0, 1000);
            Assert.Equal(300, e.Snapshot.X);
            if (i == 114)
            {
                Assert.Equal(BehaviorMode.Falling, e.Snapshot.Mode);
                Assert.True(e.Snapshot.Height > 0);
            }
        }
        Assert.Equal(0, e.Snapshot.Height);
        Assert.Equal(BehaviorMode.Routine, e.Snapshot.Mode);
    }

    /// <summary>Landing time differs from the exact 1.0 s by at most one tick, whatever the tick rate.</summary>
    [Fact]
    public void LandingTimeDoesNotDependOnTickRate()
    {
        foreach (var dt in new[] { 1.0 / 120.0, 1.0 / 60.0, 1.0 / 30.0, 0.3 })
        {
            var e = Make();
            e.Drop(300, 1000);
            var t = 0.0;
            while (e.Snapshot.Mode == BehaviorMode.Falling && t < 10)
            {
                e.Tick(dt, 0, 1000);
                t += dt;
            }
            Assert.True(e.Snapshot.Height == 0, $"dt {dt}");
            Assert.True(t >= 1.0 - 1e-9, $"dt {dt}");
            Assert.True(t <= 1.0 + dt + 1e-9, $"dt {dt}");
        }
    }

    [Fact]
    public void DropWithZeroHeightDoesNotFall()
    {
        foreach (var height in new[] { 0.0, -50, double.NaN })
        {
            var e = Make();
            e.Tick(1, 0, 1000);
            e.Drop(200, height);
            Assert.Equal(BehaviorMode.Routine, e.Snapshot.Mode);
            Assert.Equal(0, e.Snapshot.Height);
            Assert.Equal(200, e.Snapshot.X);
            Assert.Equal(PetAction.Idle, e.Snapshot.Action);
            e.Tick(1, 0, 1000);
            Assert.Equal(BehaviorMode.Routine, e.Snapshot.Mode);
            Assert.Equal(200, e.Snapshot.X);
        }
    }

    private static void AssertPose(BehaviorMode mode, PetAction[] available, PetAction action, bool holds)
    {
        var pose = mode.ReactionAction(available.ToHashSet());
        Assert.Equal(action, pose.Action);
        Assert.Equal(holds, pose.HoldsFirstFrame);
    }

    [Fact]
    public void FallUsesFallSpriteThenFallbacks()
    {
        AssertPose(BehaviorMode.Falling, [PetAction.Walk, PetAction.Idle, PetAction.Fall], PetAction.Fall, holds: false);
        AssertPose(BehaviorMode.Falling, [PetAction.Walk, PetAction.Idle], PetAction.Idle, holds: false);
        AssertPose(BehaviorMode.Falling, [PetAction.Walk], PetAction.Walk, holds: true);
    }

    [Fact]
    public void PettedFallbackChain()
    {
        AssertPose(BehaviorMode.Petted, [PetAction.Walk, PetAction.Sit, PetAction.Idle, PetAction.Petted], PetAction.Petted, holds: false);
        AssertPose(BehaviorMode.Petted, [PetAction.Walk, PetAction.Sit, PetAction.Idle], PetAction.Sit, holds: false);
        AssertPose(BehaviorMode.Petted, [PetAction.Walk, PetAction.Idle], PetAction.Idle, holds: false);
        AssertPose(BehaviorMode.Petted, [PetAction.Walk], PetAction.Walk, holds: true);
    }

    [Fact]
    public void PausePoseIsIdleOrHeldWalk()
    {
        AssertPose(BehaviorMode.Routine, [PetAction.Walk, PetAction.Idle], PetAction.Idle, holds: false);
        AssertPose(BehaviorMode.Routine, [PetAction.Walk, PetAction.Sit], PetAction.Walk, holds: true);
    }

    [Fact]
    public void FallingUsesFallActionWithoutMovement()
    {
        var e = Make();
        e.Drop(300, 2000);
        Assert.Equal(PetAction.Fall, e.Snapshot.Action);
        Assert.False(e.Snapshot.HoldsFirstFrame);
        var previousHeight = e.Snapshot.Height;
        Run(e, 1.2, check: s =>
        {
            Assert.Equal(PetAction.Fall, s.Action);
            Assert.Equal(300, s.X);
            Assert.True(s.Height < previousHeight);
            previousHeight = s.Height;
        });
        Assert.Equal(1.2, e.Snapshot.ElapsedInAction, 1e-6);

        var walkOnly = Make([PetAction.Walk]);
        walkOnly.Drop(50, 100);
        Assert.Equal(PetAction.Walk, walkOnly.Snapshot.Action);
        Assert.True(walkOnly.Snapshot.HoldsFirstFrame);
    }

    [Fact]
    public void FallingClampsX()
    {
        var e = Make();
        e.Drop(5_000, 500);
        e.Tick(0.1, 0, 800);
        Assert.Equal(800, e.Snapshot.X);
        Assert.Equal(BehaviorMode.Falling, e.Snapshot.Mode);
    }

    [Fact]
    public void LandingPausesBeforeNextRoutine()
    {
        foreach (var walkOnly in new[] { false, true })
        {
            var f = Make(walkOnly ? [PetAction.Walk] : AllActions);
            f.Drop(300, 400);
            while (f.Snapshot.Mode == BehaviorMode.Falling)
            {
                f.Tick(1.0 / 60.0, 0, 1000);
            }
            Assert.Equal(0, f.Snapshot.ElapsedInAction);
            Run(f, 1, dt: 1.0 / 60.0, check: s =>
            {
                Assert.Equal(BehaviorMode.Routine, s.Mode);
                Assert.Equal(300, s.X);
                if (walkOnly)
                {
                    Assert.Equal(PetAction.Walk, s.Action);
                    Assert.True(s.HoldsFirstFrame);
                }
                else
                {
                    Assert.Equal(PetAction.Idle, s.Action);
                }
            });
        }
    }

    // MARK: - Petting

    [Fact]
    public void PassingMouseDoesNotPet()
    {
        var e = Make();
        Run(e, 0.3, hovered: true, check: s => Assert.NotEqual(BehaviorMode.Petted, s.Mode));
        Run(e, 2, hovered: false, check: s => Assert.NotEqual(BehaviorMode.Petted, s.Mode));
    }

    [Fact]
    public void DwellStartsPettingAndLingerEndsIt()
    {
        var e = Make();
        Run(e, 0.5, hovered: true);
        Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
        Assert.Equal(PetAction.Petted, e.Snapshot.Action);
        Run(e, 0.5, hovered: false);
        Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
        Run(e, 0.2, hovered: false);
        Assert.Equal(BehaviorMode.Routine, e.Snapshot.Mode);
        Assert.Equal(PetAction.Idle, e.Snapshot.Action);
        Assert.Equal(0.1, e.Snapshot.ElapsedInAction, 0.02);
    }

    [Fact]
    public void PettingStaysWhileHovered()
    {
        var e = Make();
        Run(e, 0.5, hovered: true);
        Run(e, 30, hovered: true, check: s => Assert.Equal(BehaviorMode.Petted, s.Mode));
    }

    [Fact]
    public void PettingRestartsElapsed()
    {
        var e = Make();
        Run(e, 0.39, hovered: true);
        Assert.Equal(BehaviorMode.Routine, e.Snapshot.Mode);
        while (e.Snapshot.Mode != BehaviorMode.Petted)
        {
            e.SetHovered(true);
            e.Tick(1.0 / 120.0, 0, 1000);
        }
        Assert.Equal(0, e.Snapshot.ElapsedInAction);
    }

    [Fact]
    public void SleepingPetIsNotWoken()
    {
        var e = Make();
        e.Begin(Routine.Nap);
        while (e.Snapshot.Action != PetAction.Sleep)
        {
            e.Tick(0.05, 0, 1000);
        }
        Run(e, 2, dt: 1.0 / 30.0, hovered: true, check: s =>
        {
            Assert.Equal(PetAction.Sleep, s.Action);
            Assert.Equal(BehaviorMode.Routine, s.Mode);
        });
    }

    /// <summary>Hover during sleep does not count: the wake-up stretch plays, then petting needs a fresh dwell.</summary>
    [Fact]
    public void HoverDuringSleepNeedsFreshDwellAfterWaking()
    {
        var e = Make();
        e.Begin(Routine.Nap);
        while (e.Snapshot.Action != PetAction.Sleep)
        {
            e.Tick(0.05, 0, 1000);
        }
        const double dt = 1.0 / 120.0;
        var ticks = 0;
        while (e.Snapshot.Action == PetAction.Sleep && ticks < 10_000)
        {
            e.SetHovered(true);
            e.Tick(dt, 0, 1000);
            ticks++;
        }
        Assert.Equal(PetAction.Stretch, e.Snapshot.Action);
        Assert.Equal(BehaviorMode.Routine, e.Snapshot.Mode);
        Run(e, 0.38, dt: dt, hovered: true, check: s =>
        {
            Assert.Equal(BehaviorMode.Routine, s.Mode);
            Assert.Equal(PetAction.Stretch, s.Action);
        });
        Run(e, 0.05, dt: dt, hovered: true);
        Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
    }

    [Fact]
    public void NoMovementWhilePetted()
    {
        foreach (var walkOnly in new[] { false, true })
        {
            var e = Make(walkOnly ? [PetAction.Walk] : AllActions, startX: 500);
            Assert.Equal(PetAction.Walk, e.Snapshot.Action);
            Run(e, 0.5, hovered: true);
            Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
            var x = e.Snapshot.X;
            Run(e, 3, hovered: true, check: s =>
            {
                Assert.Equal(x, s.X);
                Assert.Equal(BehaviorMode.Petted, s.Mode);
            });
            Assert.Equal(walkOnly, e.Snapshot.HoldsFirstFrame);
        }
    }

    [Fact]
    public void DropDuringPettingFalls()
    {
        var e = Make();
        Run(e, 0.5, hovered: true);
        Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
        e.Drop(120, 500);
        Assert.Equal(BehaviorMode.Falling, e.Snapshot.Mode);
        Assert.Equal(PetAction.Fall, e.Snapshot.Action);
        Assert.Equal(0, e.Snapshot.ElapsedInAction);
        Assert.Equal(120, e.Snapshot.X);
        Run(e, 0.5, hovered: true, check: s => Assert.NotEqual(BehaviorMode.Petted, s.Mode));
    }

    [Fact]
    public void FallingPetIsNotPetted()
    {
        var e = Make();
        e.Drop(120, 3000);
        Run(e, 1.5, hovered: true, check: s => Assert.Equal(BehaviorMode.Falling, s.Mode));
    }

    // MARK: - Robustness

    [Fact]
    public void HugeDeltaKeepsEngineValid()
    {
        var walking = Make(startX: 500);
        Assert.Equal(PetAction.Walk, walking.Snapshot.Action);
        walking.Tick(10_000, 0, 1000);
        Assert.True(walking.Snapshot.X >= 0);
        Assert.True(walking.Snapshot.X <= 1000);
        Assert.Equal(BehaviorMode.Routine, walking.Snapshot.Mode);
        Assert.Equal(0, walking.Snapshot.Height);

        var falling = Make();
        falling.Drop(2_000, 800);
        falling.Tick(10_000, 0, 1000);
        Assert.Equal(0, falling.Snapshot.Height);
        Assert.Equal(BehaviorMode.Routine, falling.Snapshot.Mode);
        Assert.Equal(1000, falling.Snapshot.X);
        Assert.Equal(PetAction.Idle, falling.Snapshot.Action);

        foreach (var e in new[] { walking, falling })
        {
            Run(e, 60, dt: 0.5, check: s =>
            {
                Assert.True(s.X >= 0 && s.X <= 1000);
                Assert.Equal(0, s.Height);
                Assert.True(double.IsFinite(s.ElapsedInAction));
            });
        }
    }

    [Fact]
    public void SameSeedAndCallsGiveSameSnapshots()
    {
        static List<BehaviorSnapshot> Play()
        {
            var e = Make(seed: 99);
            var result = new List<BehaviorSnapshot>();
            for (var i = 0; i < 12_000; i++)
            {
                e.SetHovered(i / 150 % 3 == 0);
                if (i % 2_500 == 1_000)
                {
                    e.Drop(i % 700, 600);
                }
                if (i % 3_100 == 2_000)
                {
                    e.Place(i % 500);
                }
                e.Tick(i % 4 == 0 ? 1.0 / 30.0 : 1.0 / 120.0, 0, 900);
                result.Add(e.Snapshot);
            }
            return result;
        }
        var first = Play();
        Assert.Equal(first, Play());
        Assert.Contains(first, s => s.Mode == BehaviorMode.Petted);
        Assert.Contains(first, s => s.Mode == BehaviorMode.Falling);
    }
}

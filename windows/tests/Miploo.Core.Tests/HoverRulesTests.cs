using static Miploo.Core.Tests.BehaviorTestSupport;

namespace Miploo.Core.Tests;

/// <summary><see cref="HoverRules"/> decides what the app reports to <see cref="BehaviorEngine.SetHovered"/>;
/// these tests drive both together at the app's 30 Hz tick, so "petting" means the engine actually entered
/// <see cref="BehaviorMode.Petted"/>.</summary>
public class HoverRulesTests
{
    private const double Dt = 1.0 / 30.0;

    private readonly record struct Point(double X, double Y);

    private static BehaviorEngine Make() => Engine(AllActions, 500, 42);

    /// <summary>One app tick: the rules judge the cursor, the engine gets the result, then advances.</summary>
    private static void Tick(HoverRules rules, BehaviorEngine engine, Point cursor, bool onPet)
    {
        var hovered = rules.Update(cursor.X, cursor.Y, onPet, isPetted: engine.Snapshot.Mode == BehaviorMode.Petted);
        engine.SetHovered(hovered);
        engine.Tick(Dt, 0, 1000);
    }

    /// <summary>Runs <paramref name="seconds"/> of ticks; <paramref name="cursor"/> gets the tick number.</summary>
    private static void Run(HoverRules rules, BehaviorEngine engine, double seconds, Func<int, Point> cursor,
                            bool onPet = true, Action<BehaviorSnapshot>? check = null)
    {
        var ticks = (int)Math.Round(seconds / Dt, MidpointRounding.AwayFromZero);
        for (var i = 0; i < ticks; i++)
        {
            Tick(rules, engine, cursor(i), onPet);
            check?.Invoke(engine.Snapshot);
        }
    }

    /// <summary>The cursor is moved off the pet, then onto it, where it stays at <paramref name="rest"/>.</summary>
    private static void MoveOnto(HoverRules rules, BehaviorEngine engine, Point rest)
    {
        Tick(rules, engine, rest with { X = rest.X - 300 }, onPet: false);
        Tick(rules, engine, rest with { X = rest.X - 150 }, onPet: false);
        Tick(rules, engine, rest, onPet: true);
    }

    [Fact]
    public void RestTolerance()
    {
        Assert.Equal(3, HoverRules.RestTolerance);
    }

    // MARK: - Starting

    [Fact]
    public void PetArrivingUnderAParkedCursorIsNeverPetted()
    {
        var rules = new HoverRules();
        var e = Make();
        var parked = new Point(500, 10);
        Run(rules, e, 1, _ => parked, onPet: false);
        Run(rules, e, 10, _ => parked, check: s => Assert.NotEqual(BehaviorMode.Petted, s.Mode));
    }

    [Fact]
    public void CursorMovedOntoThePetAndRestingStartsPettingAfterTheDwell()
    {
        var rules = new HoverRules();
        var e = Make();
        var rest = new Point(500, 10);
        MoveOnto(rules, e, rest);
        Run(rules, e, 0.36, _ => rest, check: s => Assert.NotEqual(BehaviorMode.Petted, s.Mode));
        Run(rules, e, 0.1, _ => rest);
        Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
    }

    [Fact]
    public void CursorParkedOnThePetMovingWithinItStartsPetting()
    {
        var rules = new HoverRules();
        var e = Make();
        Run(rules, e, 2, _ => new Point(500, 10));
        Assert.NotEqual(BehaviorMode.Petted, e.Snapshot.Mode);
        var rest = new Point(520, 14);
        Tick(rules, e, rest, onPet: true);
        Run(rules, e, 0.5, _ => rest);
        Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
    }

    [Fact]
    public void SlowContinuousPassDoesNotPet()
    {
        foreach (var speed in new[] { 15.0, 60.0, 200.0 })
        {
            var rules = new HoverRules();
            var e = Make();
            Run(rules, e, 10, i => new Point(100 + speed * i * Dt, 10),
                check: s => Assert.True(s.Mode != BehaviorMode.Petted, $"{speed} pt/s"));
        }
    }

    [Fact]
    public void SmallJitterWhileRestingStillPets()
    {
        var rules = new HoverRules();
        var e = Make();
        var rest = new Point(500, 10);
        MoveOnto(rules, e, rest);
        Point Jitter(int i) => new(rest.X + (i % 2 == 0 ? 2 : -2), rest.Y + (i % 3 == 0 ? 1 : 0));
        Run(rules, e, 0.5, Jitter);
        Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
        Run(rules, e, 5, Jitter, check: s => Assert.Equal(BehaviorMode.Petted, s.Mode));
    }

    [Fact]
    public void PetReturningUnderAParkedCursorDoesNotCount()
    {
        var rules = new HoverRules();
        var e = Make();
        var rest = new Point(500, 10);
        MoveOnto(rules, e, rest);
        Run(rules, e, 0.2, _ => rest);
        // The pet walks out from under the cursor before the dwell fills, then comes back.
        Run(rules, e, 1, _ => rest, onPet: false);
        Run(rules, e, 5, _ => rest, check: s => Assert.NotEqual(BehaviorMode.Petted, s.Mode));
    }

    // MARK: - While petted

    [Fact]
    public void StrokingThePetKeepsPetting()
    {
        var rules = new HoverRules();
        var e = Make();
        var rest = new Point(500, 10);
        MoveOnto(rules, e, rest);
        Run(rules, e, 0.5, _ => rest);
        Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
        Run(rules, e, 3, i => new Point(480 + i % 20 * 4, 10), check: s => Assert.Equal(BehaviorMode.Petted, s.Mode));
    }

    [Fact]
    public void LeavingLingersThenEndsPetting()
    {
        var rules = new HoverRules();
        var e = Make();
        var rest = new Point(500, 10);
        MoveOnto(rules, e, rest);
        Run(rules, e, 0.5, _ => rest);
        Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
        var away = new Point(900, 400);
        Run(rules, e, 0.5, _ => away, onPet: false);
        Assert.Equal(BehaviorMode.Petted, e.Snapshot.Mode);
        Run(rules, e, 0.2, _ => away, onPet: false);
        Assert.Equal(BehaviorMode.Routine, e.Snapshot.Mode);
    }

    [Fact]
    public void SleepingPetIsNotWoken()
    {
        var rules = new HoverRules();
        var e = Make();
        e.Begin(Routine.Nap);
        while (e.Snapshot.Action != PetAction.Sleep)
        {
            e.Tick(0.05, 0, 1000);
        }
        var rest = new Point(500, 10);
        MoveOnto(rules, e, rest);
        Run(rules, e, 2, _ => rest, check: s =>
        {
            Assert.Equal(PetAction.Sleep, s.Action);
            Assert.Equal(BehaviorMode.Routine, s.Mode);
        });
    }

    // MARK: - Pure rule

    [Fact]
    public void FirstSampleIsTreatedAsParked()
    {
        var rules = new HoverRules();
        Assert.False(rules.Update(10, 10, onPet: true, isPetted: false));
        Assert.False(rules.Update(10, 10, onPet: true, isPetted: false));
    }

    [Fact]
    public void MovingTickIsNotHoverButTheRestAfterItIs()
    {
        var rules = new HoverRules();
        Assert.False(rules.Update(0, 0, onPet: false, isPetted: false));
        Assert.False(rules.Update(50, 0, onPet: true, isPetted: false));
        Assert.True(rules.Update(50, 0, onPet: true, isPetted: false));
        Assert.False(rules.Update(50, 0, onPet: false, isPetted: false));
    }

    [Fact]
    public void OffThePetIsNeverHoverEvenWhilePetted()
    {
        var rules = new HoverRules();
        Assert.False(rules.Update(0, 0, onPet: false, isPetted: true));
        Assert.False(rules.Update(90, 0, onPet: false, isPetted: true));
        Assert.True(rules.Update(90, 0, onPet: true, isPetted: true));
    }

    [Fact]
    public void NonFiniteCursorIsNotHoverAndForgetsTheRest()
    {
        var rules = new HoverRules();
        rules.Update(0, 0, onPet: false, isPetted: false);
        rules.Update(50, 0, onPet: true, isPetted: false);
        Assert.False(rules.Update(double.NaN, 0, onPet: true, isPetted: false));
        Assert.False(rules.Update(50, 0, onPet: true, isPetted: false));
    }
}

namespace Miploo.Core.Tests;

public class SpawnLayoutTests
{
    [Fact]
    public void OnePetStartsInTheMiddle()
    {
        Assert.Equal([500.0], SpawnLayout.StartPositions(count: 1, minX: 0, maxX: 1000));
    }

    [Fact]
    public void TwoPetsSplitTheRangeInThirds()
    {
        var positions = SpawnLayout.StartPositions(count: 2, minX: 100, maxX: 400);
        Assert.Equal([200.0, 300.0], positions);
    }

    [Fact]
    public void FivePetsAreDistinctAndStrictlyInside()
    {
        var positions = SpawnLayout.StartPositions(count: 5, minX: 0, maxX: 1440);
        Assert.Equal(5, positions.Count);
        Assert.Equal(5, positions.ToHashSet().Count);
        foreach (var x in positions)
        {
            Assert.True(x > 0);
            Assert.True(x < 1440);
        }
        Assert.Equal(positions.Order(), positions);
    }

    [Fact]
    public void EveryCountUpToFiveStaysInsideAndDistinct()
    {
        for (var count = 1; count <= 5; count++)
        {
            var positions = SpawnLayout.StartPositions(count: count, minX: -800, maxX: 600);
            Assert.Equal(count, positions.Count);
            Assert.True(count == positions.ToHashSet().Count, $"count {count}");
            Assert.True(positions.All(x => x > -800 && x < 600), $"count {count}");
        }
    }

    [Fact]
    public void DegenerateRangeReturnsTheMiddle()
    {
        Assert.Equal([50.0, 50.0, 50.0], SpawnLayout.StartPositions(count: 3, minX: 50, maxX: 50));
        Assert.Equal([200.0, 200.0], SpawnLayout.StartPositions(count: 2, minX: 300, maxX: 100));
    }

    [Fact]
    public void NonFiniteRangeFallsBackToZero()
    {
        Assert.Equal([0.0, 0.0], SpawnLayout.StartPositions(count: 2, minX: double.NaN, maxX: 100));
        Assert.Equal([0.0], SpawnLayout.StartPositions(count: 1, minX: 0, maxX: double.PositiveInfinity));
    }

    [Fact]
    public void ZeroOrNegativeCountIsEmpty()
    {
        Assert.Empty(SpawnLayout.StartPositions(count: 0, minX: 0, maxX: 100));
        Assert.Empty(SpawnLayout.StartPositions(count: -2, minX: 0, maxX: 100));
    }

    // New pets next to running ones

    [Fact]
    public void NewPetsWithNothingRunningUseTheEvenSpread()
    {
        Assert.Equal([200.0, 300.0], SpawnLayout.Positions(forNew: 2, occupied: [], minX: 100, maxX: 400));
    }

    [Fact]
    public void NewPetAvoidsTheRunningOne()
    {
        // One pet runs in the middle; the new one takes a free slot of the two-pet spread, not the middle.
        var positions = SpawnLayout.Positions(forNew: 1, occupied: [500], minX: 0, maxX: 1000);
        Assert.Single(positions);
        Assert.True(Math.Abs(positions[0] - 500) >= 150);
    }

    [Fact]
    public void NewPetsTakeTheSlotsFarthestFromRunningPets()
    {
        // Slots for 4 pets over 0…1000: 200, 400, 600, 800. Pets run at 200 and 400.
        var positions = SpawnLayout.Positions(forNew: 2, occupied: [200, 400], minX: 0, maxX: 1000);
        Assert.Equal(new HashSet<double> { 600, 800 }, positions.ToHashSet());
    }

    [Fact]
    public void NewPetsNeverStackOnRunningOnesOrEachOther()
    {
        double[] occupied = [130, 900];
        var positions = SpawnLayout.Positions(forNew: 3, occupied: occupied, minX: 0, maxX: 1200);
        Assert.Equal(3, positions.Count);
        Assert.Equal(3, positions.ToHashSet().Count);
        foreach (var x in positions)
        {
            Assert.DoesNotContain(x, occupied);
            Assert.True(x > 0 && x < 1200);
        }
    }

    [Fact]
    public void NoNewPetsIsEmpty()
    {
        Assert.Empty(SpawnLayout.Positions(forNew: 0, occupied: [10], minX: 0, maxX: 100));
    }

    [Fact]
    public void NonFiniteOccupiedPositionsAreIgnored()
    {
        Assert.Equal([500.0], SpawnLayout.Positions(forNew: 1, occupied: [double.NaN], minX: 0, maxX: 1000));
    }
}

namespace Miploo.Core.Tests;

public class RandomSourceTests
{
    private const int Draws = 10_000;

    public static TheoryData<string> Sources => new() { "splitmix", "system" };

    private static IRandomSource Make(string kind) => kind switch
    {
        "splitmix" => new SplitMix64(seed: 7),
        "system" => new SystemRandomSource(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [Fact]
    public void SplitMix64SeedOneMatchesSwiftFirstThreeValues()
    {
        // Values of the Swift SplitMix64 in BehaviorEngineTests.swift for seed 1.
        var rng = new SplitMix64(seed: 1);
        Assert.Equal(0x910A_2DEC_8902_5CC1UL, rng.NextUInt64());
        Assert.Equal(0xBEEB_8DA1_658E_EC67UL, rng.NextUInt64());
        Assert.Equal(0xF893_A2EE_FB32_555EUL, rng.NextUInt64());
    }

    [Fact]
    public void SplitMix64IsDeterministicPerSeed()
    {
        var a = new SplitMix64(seed: 42);
        var b = new SplitMix64(seed: 42);
        for (var i = 0; i < 100; i++)
        {
            Assert.Equal(a.NextUInt64(), b.NextUInt64());
        }
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void NextDoubleStaysInClosedRange(string kind)
    {
        var rng = Make(kind);
        for (var i = 0; i < Draws; i++)
        {
            var x = rng.NextDouble(2.5, 7.25);
            Assert.InRange(x, 2.5, 7.25);
        }
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void NextDoubleWithEqualBoundsReturnsBound(string kind)
    {
        Assert.Equal(3.0, Make(kind).NextDouble(3.0, 3.0));
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void NextDoubleBelowStaysInHalfOpenRange(string kind)
    {
        var rng = Make(kind);
        for (var i = 0; i < Draws; i++)
        {
            var x = rng.NextDoubleBelow(4.0);
            Assert.True(x >= 0 && x < 4.0, $"{x} outside [0, 4)");
        }
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void NextIndexStaysInRangeAndCoversAll(string kind)
    {
        var rng = Make(kind);
        var seen = new bool[7];
        for (var i = 0; i < Draws; i++)
        {
            var index = rng.NextIndex(7);
            Assert.InRange(index, 0, 6);
            seen[index] = true;
        }
        Assert.All(seen, Assert.True);
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void NextBoolGivesBothValues(string kind)
    {
        var rng = Make(kind);
        var trues = 0;
        for (var i = 0; i < Draws; i++)
        {
            if (rng.NextBool())
            {
                trues++;
            }
        }
        Assert.InRange(trues, Draws / 4, Draws * 3 / 4);
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public void InvalidArgumentsThrow(string kind)
    {
        var rng = Make(kind);
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextIndex(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextDoubleBelow(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextDoubleBelow(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextDouble(2, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextDouble(double.NaN, 1));
    }
}

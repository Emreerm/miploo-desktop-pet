namespace Miploo.Core.Tests;

/// <summary>Port of EncounterRulesTests.swift. Which two pets meet: close enough, both free, neither greeted lately,
/// the pair not greeted lately.</summary>
public class EncounterRulesTests
{
    private static EncounterCandidate Pet(string id, double minX, double maxX, bool can = true) =>
        new(id, minX, maxX, can);

    /// <summary>"left right", or null (the Swift test compares <c>[left, right]</c> arrays).</summary>
    private static string? Names((string Left, string Right)? pair) =>
        pair is { } p ? $"{p.Left} {p.Right}" : null;

    [Fact]
    public void Values()
    {
        Assert.Equal(24, EncounterRules.MaxGap);
        Assert.Equal(60, EncounterRules.PetCooldown);
        Assert.Equal(180, EncounterRules.PairCooldown);
    }

    [Fact]
    public void GapOfExactly24DoesNotMeet()
    {
        var rules = new EncounterRules();
        Assert.Null(rules.Pair([Pet("a", 0, 80), Pet("b", 104, 184)], now: 0, isUserAway: false));
    }

    [Fact]
    public void GapJustUnder24Meets()
    {
        var rules = new EncounterRules();
        var pair = rules.Pair([Pet("a", 0, 80), Pet("b", 103.9, 183.9)], now: 0, isUserAway: false);
        Assert.Equal("a b", Names(pair));
    }

    [Fact]
    public void OverlapByOnePointDoesNotMeet()
    {
        var rules = new EncounterRules();
        Assert.Null(rules.Pair([Pet("a", 0, 80), Pet("b", 79, 159)], now: 0, isUserAway: false));
        Assert.Null(rules.Pair([Pet("b", 50, 130), Pet("a", 0, 80)], now: 0, isUserAway: false));
    }

    [Fact]
    public void TouchingPetsMeetLeftFirst()
    {
        var rules = new EncounterRules();
        var pair = rules.Pair([Pet("b", 80, 160), Pet("a", 0, 80)], now: 0, isUserAway: false);
        // gap 0 meets; the pet on the left comes first, whatever the order given
        Assert.Equal("a b", Names(pair));
    }

    [Fact]
    public void NearerOverlappingPairDoesNotBlockAFartherValidPair()
    {
        var rules = new EncounterRules();
        // a–b overlap by 30 (nearest, but skipped), b–c gap 10, a–c gap 60.
        EncounterCandidate[] pets = [Pet("a", 0, 80), Pet("b", 50, 130), Pet("c", 140, 220)];
        Assert.Equal("b c", Names(rules.Pair(pets, now: 0, isUserAway: false)));
    }

    [Fact]
    public void IneligiblePetNeverMeets()
    {
        var rules = new EncounterRules();
        Assert.Null(rules.Pair([Pet("a", 0, 80), Pet("b", 90, 170, can: false)], now: 0, isUserAway: false));
        Assert.Null(rules.Pair([Pet("a", 0, 80, can: false), Pet("b", 90, 170)], now: 0, isUserAway: false));
    }

    [Fact]
    public void AwayUserMeansNoEncounter()
    {
        var rules = new EncounterRules();
        Assert.Null(rules.Pair([Pet("a", 0, 80), Pet("b", 90, 170)], now: 0, isUserAway: true));
    }

    [Fact]
    public void FewerThanTwoPetsOrSameIdNeverMeet()
    {
        var rules = new EncounterRules();
        Assert.Null(rules.Pair([], now: 0, isUserAway: false));
        Assert.Null(rules.Pair([Pet("a", 0, 80)], now: 0, isUserAway: false));
        Assert.Null(rules.Pair([Pet("a", 0, 80), Pet("a", 10, 90)], now: 0, isUserAway: false));
    }

    [Fact]
    public void NonFiniteAreaNeverMeets()
    {
        var rules = new EncounterRules();
        Assert.Null(rules.Pair([Pet("a", 0, double.NaN), Pet("b", 90, 170)], now: 0, isUserAway: false));
        Assert.Null(rules.Pair([Pet("a", 0, 80), Pet("b", double.NegativeInfinity, 170)], now: 0, isUserAway: false));
    }

    [Fact]
    public void ClosestPairWinsAmongThree()
    {
        var rules = new EncounterRules();
        // a–b gap 20, b–c gap 5, a–c far.
        EncounterCandidate[] pets = [Pet("a", 0, 80), Pet("b", 100, 180), Pet("c", 185, 265)];
        Assert.Equal("b c", Names(rules.Pair(pets, now: 0, isUserAway: false)));
    }

    [Fact]
    public void PairDoesNotRecord()
    {
        var rules = new EncounterRules();
        EncounterCandidate[] pets = [Pet("a", 0, 80), Pet("b", 90, 170)];
        Assert.NotNull(rules.Pair(pets, now: 0, isUserAway: false));
        Assert.NotNull(rules.Pair(pets, now: 1, isUserAway: false));
    }

    [Fact]
    public void PetCooldownIsSixtySeconds()
    {
        var rules = new EncounterRules();
        rules.Record("a", "b", now: 100);
        // a meets c: the pair a–c is new, but a greeted 59.9 s ago.
        EncounterCandidate[] pets = [Pet("a", 0, 80), Pet("c", 90, 170)];
        Assert.Null(rules.Pair(pets, now: 159.9, isUserAway: false));
        Assert.Equal("a c", Names(rules.Pair(pets, now: 160, isUserAway: false)));
        EncounterCandidate[] other = [Pet("c", 0, 80), Pet("b", 90, 170)];
        Assert.Null(rules.Pair(other, now: 159.9, isUserAway: false)); // b greeted too
        Assert.NotNull(rules.Pair(other, now: 160, isUserAway: false));
    }

    [Fact]
    public void PairCooldownIs180SecondsWhicheverOrder()
    {
        foreach (var (first, second) in new[] { ("a", "b"), ("b", "a") })
        {
            var rules = new EncounterRules();
            rules.Record(first, second, now: 100);
            EncounterCandidate[] pets = [Pet("a", 0, 80), Pet("b", 90, 170)];
            Assert.True(rules.Pair(pets, now: 279.9, isUserAway: false) is null, $"recorded {first}-{second}");
            Assert.Equal("a b", Names(rules.Pair(pets, now: 280, isUserAway: false)));
            EncounterCandidate[] swapped = [Pet("b", 0, 80), Pet("a", 90, 170)];
            Assert.True(rules.Pair(swapped, now: 279.9, isUserAway: false) is null, "positions swapped");
            Assert.Equal("b a", Names(rules.Pair(swapped, now: 280, isUserAway: false)));
        }
    }

    [Fact]
    public void CooledDownPairGivesWayToTheNextClosest()
    {
        var rules = new EncounterRules();
        rules.Record("b", "c", now: 0);
        // Gaps: a–b 20, b–c 5, c–d 15.
        EncounterCandidate[] pets = [Pet("a", 0, 80), Pet("b", 100, 180), Pet("c", 185, 265), Pet("d", 280, 360)];
        Assert.True(rules.Pair(pets, now: 30, isUserAway: false) is null, "b and c both greeted 30 s ago");
        // b–c waits for its pair cooldown; c–d is closer than a–b
        Assert.Equal("c d", Names(rules.Pair(pets, now: 60, isUserAway: false)));
    }

    [Fact]
    public void KeepOnlyForgetsRemovedPets()
    {
        var rules = new EncounterRules();
        rules.Record("a", "b", now: 100);
        rules.Keep(only: new HashSet<string> { "b", "c" });
        Assert.True(rules.Pair([Pet("a", 0, 80), Pet("c", 90, 170)], now: 101, isUserAway: false) is not null,
            "a was forgotten: no pet cooldown");
        Assert.True(rules.Pair([Pet("b", 0, 80), Pet("c", 90, 170)], now: 101, isUserAway: false) is null,
            "b is kept and still cooling down");
        Assert.True(rules.Pair([Pet("a", 0, 80), Pet("b", 90, 170)], now: 160, isUserAway: false) is not null,
            "the a–b pair was forgotten with a");
    }
}

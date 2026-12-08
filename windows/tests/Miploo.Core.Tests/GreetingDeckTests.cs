namespace Miploo.Core.Tests;

/// <summary>Port of GreetingDeckTests.swift: every eligible exchange once before any comes again, never the same twice
/// in a row, day-part exchanges only in their part, and a language or hour change does not bring one back early.
/// </summary>
public class GreetingDeckTests
{
    private static readonly string[] Languages = ["en-US", "tr-TR"];
    private static readonly ulong[] Seeds = [1, 2, 3, 7, 42];

    /// <summary>One hour per day part.</summary>
    private static readonly int[] Hours = [9, 15, 20, 2];

    private static HashSet<string> EligibleIds(string language, int hour) =>
        new(GreetingExchange.All(language).Where(e => e.IsEligible(hour)).Select(e => e.Id), StringComparer.Ordinal);

    private static List<string> Draws(GreetingDeck deck, int count, string language, int hour) =>
        Enumerable.Range(0, count).Select(_ => deck.Draw(language, hour).Id).ToList();

    private static GreetingDeck Deck(ulong seed) => new(new SplitMix64(seed));

    [Fact]
    public void EachRoundDealsEveryEligibleExchangeOnce()
    {
        foreach (var seed in Seeds)
        {
            foreach (var language in Languages)
            {
                foreach (var hour in Hours)
                {
                    var deck = Deck(seed);
                    var eligible = EligibleIds(language, hour);
                    var dealt = Draws(deck, 2000, language, hour);
                    for (var start = 0; start < dealt.Count - eligible.Count + 1; start += eligible.Count)
                    {
                        var round = dealt.GetRange(start, eligible.Count);
                        Assert.True(eligible.SetEquals(round) && round.Count == eligible.Count,
                            $"seed {seed} {language} {hour} round at {start}");
                    }
                }
            }
        }
    }

    [Fact]
    public void NeverTheSameTwiceInARowAndNotAgainWithinHalfADeck()
    {
        foreach (var seed in Seeds)
        {
            foreach (var language in Languages)
            {
                foreach (var hour in Hours)
                {
                    var deck = Deck(seed);
                    var window = EligibleIds(language, hour).Count / 2 + 1;
                    var dealt = Draws(deck, 2000, language, hour);
                    AssertNoRepeat(dealt, window, $"seed {seed} {language} {hour}");
                }
            }
        }
    }

    /// <summary>Hours wander through the day, a few meetings at a time: day-part exchanges only in their part, and the
    /// half-deck window still holds.</summary>
    [Fact]
    public void WanderingHoursKeepDayPartsAndTheWindow()
    {
        foreach (var seed in Seeds)
        {
            foreach (var language in Languages)
            {
                var deck = Deck(seed);
                var picker = new SplitMix64(unchecked(seed + 99));
                var smallest = Enumerable.Range(0, 24).Min(hour => EligibleIds(language, hour).Count);
                var dealt = new List<string>();
                var hour = 0;
                for (var index = 0; index < 2000; index++)
                {
                    if (index % 5 == 0)
                    {
                        hour = picker.NextIndex(24);
                    }
                    var exchange = deck.Draw(language, hour);
                    Assert.True(exchange.IsEligible(hour), $"{exchange.Id} at {hour}, seed {seed}");
                    dealt.Add(exchange.Id);
                }
                AssertNoRepeat(dealt, smallest / 2 + 1, $"seed {seed} {language}");
            }
        }
    }

    /// <summary>Twenty morning meetings, then the day: the general exchanges the morning used stay used, so the day
    /// first deals everything it has not heard yet.</summary>
    [Fact]
    public void ChangingTheDayPartMidDeckDealsTheUnheardFirst()
    {
        foreach (var seed in Seeds)
        {
            foreach (var language in Languages)
            {
                var deck = Deck(seed);
                var morning = Draws(deck, 20, language, 9);
                var unheard = EligibleIds(language, 15);
                unheard.ExceptWith(morning);
                var day = Draws(deck, unheard.Count, language, 15);
                Assert.True(unheard.SetEquals(day), $"seed {seed} {language}");
                Assert.True(day.Distinct().Count() == unheard.Count, $"no repeat inside, seed {seed} {language}");
            }
        }
    }

    /// <summary>Languages keep separate decks: interleaving them keeps each language's rounds whole.</summary>
    [Fact]
    public void SwitchingLanguagesKeepsEachDeck()
    {
        foreach (var seed in Seeds)
        {
            var deck = Deck(seed);
            var picker = new SplitMix64(unchecked(seed + 7));
            var dealt = Languages.ToDictionary(language => language, _ => new List<string>());
            for (var draw = 0; draw < 2000; draw++)
            {
                var language = Languages[picker.NextIndex(2)];
                dealt[language].Add(deck.Draw(language, 15).Id);
            }
            foreach (var language in Languages)
            {
                var eligible = EligibleIds(language, 15);
                var ids = dealt[language];
                Assert.True(ids.Count > eligible.Count * 3, language);
                for (var start = 0; start < ids.Count - eligible.Count + 1; start += eligible.Count)
                {
                    Assert.True(eligible.SetEquals(ids.GetRange(start, eligible.Count)), $"seed {seed} {language}");
                }
                AssertNoRepeat(ids, eligible.Count / 2 + 1, $"seed {seed} {language}");
            }
        }
    }

    [Fact]
    public void SameSeedSameDeal()
    {
        var first = Deck(5);
        var second = Deck(5);
        var other = Deck(6);
        var a = new List<string>();
        var b = new List<string>();
        var c = new List<string>();
        for (var index = 0; index < 300; index++)
        {
            var language = Languages[index % 2];
            var hour = index / 7 % 24;
            a.Add(first.Draw(language, hour).Id);
            b.Add(second.Draw(language, hour).Id);
            c.Add(other.Draw(language, hour).Id);
        }
        Assert.Equal(a, b);
        Assert.NotEqual(a, c); // the seed matters
    }

    [Fact]
    public void DealIsShuffled()
    {
        var orders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var seed in Seeds)
        {
            orders.Add(string.Join('|', Draws(Deck(seed), 10, "en", 15)));
        }
        Assert.Equal(Seeds.Length, orders.Count);
    }

    private static void AssertNoRepeat(List<string> dealt, int window, string message)
    {
        var last = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < dealt.Count; index++)
        {
            var id = dealt[index];
            if (last.TryGetValue(id, out var previous))
            {
                Assert.True(index - previous >= window, $"{id} at {index}, {message}");
            }
            last[id] = index;
        }
    }
}

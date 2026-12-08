using System.Globalization;

namespace Miploo.Core.Tests;

/// <summary>Port of SpeechDayPartTests.swift: morning greetings only in the morning, part lines only in their part,
/// lunch at noon.</summary>
public class SpeechDayPartTests
{
    private static readonly string[] Languages = ["en-US", "tr-TR"];
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr");

    private static IReadOnlyList<string> Lines(SpeechEvent ev, string language, int hour, bool first = false) =>
        SpeechLines.Lines(ev, language, hour, first);

    private static bool IsMorningGreeting(string line)
    {
        var lower = line.ToLower(Turkish);
        return lower.Contains("günaydın", StringComparison.Ordinal) || lower.Contains("morning", StringComparison.Ordinal);
    }

    private static bool IsNightWording(string line)
    {
        var lower = line.ToLower(Turkish);
        return new[] { "gece", "akşam", "night", "evening" }.Any(word => lower.Contains(word, StringComparison.Ordinal));
    }

    private static HashSet<string> Set(IEnumerable<string> lines) => new(lines, StringComparer.Ordinal);

    [Fact]
    public void EnoughPartLines()
    {
        foreach (var language in Languages)
        {
            foreach (var part in DayPart.AllCases)
            {
                var ambient = SpeechLines.PartAmbient(part, language);
                Assert.True(ambient.Count >= 4, $"{part} {language}");
                Assert.True(Set(ambient).Count == ambient.Count, $"duplicate in {part} {language}");
            }
            Assert.True(SpeechLines.LunchLines(language).Count >= 2, language);
            Assert.True(SpeechLines.MorningWoke(language).Count >= 3, language);
            Assert.True(SpeechLines.MorningWelcome(language).Count >= 3, language);
        }
    }

    /// <summary>Every hour's ambient pool is the general pool, its own part's lines, and lunch lines at 12 and 13
    /// only.</summary>
    [Fact]
    public void AmbientPoolHoldsOnlyItsOwnPartsLines()
    {
        foreach (var language in Languages)
        {
            var general = SpeechLines.Lines(SpeechEvent.Ambient, language);
            var lunch = SpeechLines.LunchLines(language);
            for (var hour = 0; hour < 24; hour++)
            {
                var part = DayPart.FromHour(hour);
                var expected = general.Concat(SpeechLines.PartAmbient(part, language)).ToList();
                if (hour == 12 || hour == 13)
                {
                    expected.AddRange(lunch);
                }
                var pool = Lines(SpeechEvent.Ambient, language, hour);
                Assert.True(Set(pool).SetEquals(expected), $"hour {hour} {language}");
                Assert.True(Set(pool).Count == pool.Count, $"duplicate at hour {hour} {language}");
                foreach (var other in DayPart.AllCases.Where(other => other != part))
                {
                    var foreign = Set(SpeechLines.PartAmbient(other, language));
                    Assert.False(foreign.Overlaps(pool), $"{other} line at hour {hour} {language}");
                }
                if (hour != 12 && hour != 13)
                {
                    Assert.False(Set(lunch).Overlaps(pool), $"lunch at hour {hour} {language}");
                }
            }
        }
    }

    [Fact]
    public void PartPoolsShareNoLines()
    {
        foreach (var language in Languages)
        {
            var seen = Set(SpeechLines.Lines(SpeechEvent.Ambient, language));
            var pools = DayPart.AllCases.Select(part => SpeechLines.PartAmbient(part, language))
                .Append(SpeechLines.LunchLines(language));
            foreach (var pool in pools)
            {
                Assert.False(seen.Overlaps(pool), $"{string.Join(", ", pool)} {language}");
                seen.UnionWith(pool);
            }
        }
    }

    [Fact]
    public void MorningGreetingsOnlyInTheMorning()
    {
        foreach (var language in Languages)
        {
            for (var hour = 0; hour < 24; hour++)
            {
                var morning = DayPart.FromHour(hour) == DayPart.Morning;
                foreach (var ev in SpeechEvent.AllCases)
                {
                    foreach (var first in new[] { false, true })
                    {
                        var pool = Lines(ev, language, hour, first);
                        if (!morning)
                        {
                            Assert.False(pool.Any(IsMorningGreeting), $"{ev} at hour {hour} {language}");
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void GeneralPoolsHaveNoMorningGreeting()
    {
        foreach (var language in Languages)
        {
            foreach (var ev in SpeechEvent.AllCases)
            {
                Assert.False(SpeechLines.Lines(ev, language).Any(IsMorningGreeting), $"{ev} {language}");
            }
        }
    }

    [Fact]
    public void WokeAddsMorningGreetingsInTheMorning()
    {
        foreach (var language in Languages)
        {
            var general = SpeechLines.Lines(SpeechEvent.Woke, language);
            var greetings = SpeechLines.MorningWoke(language);
            Assert.True(greetings.All(IsMorningGreeting), language);
            for (var hour = 0; hour < 24; hour++)
            {
                var expected = DayPart.FromHour(hour) == DayPart.Morning ? general.Concat(greetings) : general;
                Assert.True(Set(Lines(SpeechEvent.Woke, language, hour)).SetEquals(expected), $"hour {hour} {language}");
            }
        }
    }

    [Fact]
    public void WelcomeBackSaysGoodMorningOnlyOnTheFirstMorningReturn()
    {
        foreach (var language in Languages)
        {
            var general = SpeechLines.Lines(SpeechEvent.WelcomedBack, language);
            var morning = SpeechLines.MorningWelcome(language);
            Assert.True(morning.All(IsMorningGreeting), language);
            for (var hour = 0; hour < 24; hour++)
            {
                Assert.True(Lines(SpeechEvent.WelcomedBack, language, hour, first: false).SequenceEqual(general),
                    $"hour {hour} {language}");
                var firstMorning = DayPart.FromHour(hour) == DayPart.Morning;
                Assert.True(
                    Lines(SpeechEvent.WelcomedBack, language, hour, first: true).SequenceEqual(firstMorning ? morning : general),
                    $"first return, hour {hour} {language}");
            }
        }
    }

    [Fact]
    public void FallingAsleepSaysGoodNightOnlyInTheEveningAndAtNight()
    {
        foreach (var language in Languages)
        {
            var general = SpeechLines.Lines(SpeechEvent.FellAsleep, language);
            var night = SpeechLines.NightSleep(language);
            Assert.True(general.Count >= 3, language);
            Assert.True(night.Count >= 3, language);
            Assert.False(general.Any(IsNightWording), language);
            Assert.False(Set(general).Overlaps(night), language);
            for (var hour = 0; hour < 24; hour++)
            {
                var late = DayPart.FromHour(hour) is DayPart.Evening or DayPart.Night;
                var pool = Lines(SpeechEvent.FellAsleep, language, hour);
                Assert.True(Set(pool).SetEquals(late ? general.Concat(night) : general), $"hour {hour} {language}");
                Assert.True(pool.Count >= 3, $"hour {hour} {language}");
                if (!late)
                {
                    Assert.False(pool.Any(IsNightWording), $"hour {hour} {language}");
                }
            }
        }
    }

    [Fact]
    public void NoGeneralPoolHasNightWording()
    {
        foreach (var language in Languages)
        {
            foreach (var ev in SpeechEvent.AllCases)
            {
                Assert.False(SpeechLines.Lines(ev, language).Any(IsNightWording), $"{ev} {language}");
            }
        }
    }

    [Fact]
    public void OtherEventsIgnoreTheHour()
    {
        foreach (var language in Languages)
        {
            foreach (var ev in new[]
                     {
                         SpeechEvent.Petted, SpeechEvent.PickedUp, SpeechEvent.Landed, SpeechEvent.Greeting,
                         SpeechEvent.GreetingReply,
                     })
            {
                for (var hour = 0; hour < 24; hour++)
                {
                    Assert.True(Lines(ev, language, hour).SequenceEqual(SpeechLines.Lines(ev, language)),
                        $"{ev} hour {hour} {language}");
                }
            }
        }
    }

    [Fact]
    public void HourOutsideTheDayWraps()
    {
        Assert.Equal(Lines(SpeechEvent.Ambient, "en", hour: 12), Lines(SpeechEvent.Ambient, "en", hour: 24 + 12));
        Assert.Equal(Lines(SpeechEvent.Woke, "tr", hour: 8), Lines(SpeechEvent.Woke, "tr", hour: -16));
    }

    [Fact]
    public void LanguagesDifferPerPart()
    {
        foreach (var part in DayPart.AllCases)
        {
            Assert.False(SpeechLines.PartAmbient(part, "en").SequenceEqual(SpeechLines.PartAmbient(part, "tr")));
        }
        Assert.False(SpeechLines.LunchLines("en").SequenceEqual(SpeechLines.LunchLines("tr")));
    }
}

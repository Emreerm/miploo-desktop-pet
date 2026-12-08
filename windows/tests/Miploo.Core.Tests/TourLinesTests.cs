namespace Miploo.Core.Tests;

/// <summary>Port of TourLinesTests.swift. The <c>.lookUp</c> line is the Windows wording (the paw sits in the
/// notification area by the clock, not in a menu bar up top); every other line is the Mac text, checked against
/// TourLines.swift by <see cref="TourLinesParityTests"/>.</summary>
public class TourLinesTests
{
    private static readonly string[] Languages = ["en-US", "tr-TR"];
    private static readonly TourStep[] ActionSteps = [TourStep.PetMe, TourStep.LiftMe, TourStep.DropMe];

    private static string Line(TourStep step, string language) => Line(step, "Boncuk", language);

    private static string Line(TourStep step, string name, string language, Func<string, bool>? canDraw = null) =>
        TourLines.Line(step, name, language, canDraw ?? (_ => true));

    [Fact]
    public void TurkishStepLinesMatchTheSpec()
    {
        Assert.Equal("Merhaba! Ben Boncuk.", Line(TourStep.Hello, "tr-TR"));
        Assert.Equal("Üstüme gel, sev beni!", Line(TourStep.PetMe, "tr-TR"));
        Assert.Equal("Şimdi tut ve kaldır!", Line(TourStep.LiftMe, "tr-TR"));
        Assert.Equal("Bırak, düşeyim!", Line(TourStep.DropMe, "tr-TR"));
        Assert.Equal("Saat yanındaki patiye bak!", Line(TourStep.LookUp, "tr-TR")); // Mac: "Yukarıdaki patiye bak!"
        Assert.Equal("Hadi, kendi petini yap!", Line(TourStep.MakeYourOwn, "tr-TR"));
    }

    [Fact]
    public void EnglishStepLinesMatchTheSpec()
    {
        Assert.Equal("Hi! I'm Boncuk.", Line(TourStep.Hello, "en-US"));
        Assert.Equal("Hover over me to pet me!", Line(TourStep.PetMe, "en-US"));
        Assert.Equal("Now grab me and lift!", Line(TourStep.LiftMe, "en-US"));
        Assert.Equal("Let go, I'll drop!", Line(TourStep.DropMe, "en-US"));
        Assert.Equal("See the paw by the clock!", Line(TourStep.LookUp, "en-US")); // Mac: "Look at the paw up top!"
        Assert.Equal("Go on, make your own pet!", Line(TourStep.MakeYourOwn, "en-US"));
    }

    [Fact]
    public void HelloNamesAnotherGuide()
    {
        Assert.Equal("Merhaba! Ben Tarçın.", Line(TourStep.Hello, "Tarçın", "tr-TR"));
        Assert.Equal("Hi! I'm Tarçın.", Line(TourStep.Hello, "Tarçın", "en-US"));
        Assert.Equal("Hi! I'm Tarçın.", Line(TourStep.Hello, "  Tarçın ", "en-US")); // the name is trimmed
    }

    [Fact]
    public void HelloFallsBackWhenTheNameDoesNotFit()
    {
        var longName = new string('a', 30);
        Assert.Equal("Merhaba!", Line(TourStep.Hello, longName, "tr-TR"));
        Assert.Equal("Hi there!", Line(TourStep.Hello, longName, "en-US"));
    }

    [Fact]
    public void HelloFallsBackForAnUndrawableName()
    {
        Assert.Equal("Merhaba!", Line(TourStep.Hello, "Boncuk", "tr-TR", _ => false));
        Assert.Equal("Hi there!", Line(TourStep.Hello, "Boncuk", "en-US", _ => false));
        Func<string, bool> drawable = text => !text.Contains("🐶", StringComparison.Ordinal);
        Assert.Equal("Hi there!", Line(TourStep.Hello, "Bon🐶", "en-US", drawable));
    }

    [Fact]
    public void HelloFallsBackForANameWithAControlCharacter()
    {
        foreach (var name in new[] { "Bon\ncuk", "Bon\tcuk", "Bon\u0007cuk", "Bon\u2028cuk" })
        {
            Assert.True(Line(TourStep.Hello, name, "tr-TR") == "Merhaba!", name);
            Assert.True(Line(TourStep.Hello, name, "en-US") == "Hi there!", name);
        }
    }

    /// <summary>Port addition: Foundation's <c>whitespacesAndNewlines</c> also trims U+200B ZERO WIDTH SPACE, which
    /// <see cref="string.Trim()"/> keeps (and which would then count as a format character); a BOM is not trimmed and
    /// gives the unnamed hello. Found by the parity run in <see cref="EncounterTourParityTests"/>.</summary>
    [Fact]
    public void HelloTrimsWhatFoundationTrims()
    {
        Assert.Equal("Hi! I'm Bo.", Line(TourStep.Hello, "\u200BBo\u200B", "en-US"));
        Assert.Equal("Hi! I'm Bo.", Line(TourStep.Hello, "\u3000Bo\u00A0\u0085", "en-US"));
        Assert.Equal("Hi there!", Line(TourStep.Hello, "Bo\uFEFF", "en-US"));
    }

    [Fact]
    public void HelloFallsBackForABlankName()
    {
        foreach (var name in new[] { "", "   ", "\n" })
        {
            Assert.Equal("Merhaba!", Line(TourStep.Hello, name, "tr-TR"));
            Assert.Equal("Hi there!", Line(TourStep.Hello, name, "en-US"));
        }
    }

    [Fact]
    public void EveryLineFitsOneLineAndTheFont()
    {
        var characters = FontCharacters.Load();
        foreach (var language in Languages)
        {
            var lines = Enum.GetValues<TourStep>().SelectMany(step => TourLines.Cheers(step, language)).ToList();
            lines.AddRange(Enum.GetValues<TourStep>().Select(step => Line(step, language)));
            lines.Add(Line(TourStep.Hello, "", language));
            foreach (var line in lines)
            {
                Assert.False(line.Length == 0);
                Assert.True(SpeechLinesTests.Count(line) <= SpeechLines.MaxLength, line);
                Assert.False(SpeechLinesTests.HasNewline(line), line);
                Assert.False(line.Contains("...", StringComparison.Ordinal), $"use the one-character ellipsis: {line}");
                foreach (var rune in line.EnumerateRunes())
                {
                    Assert.True(characters.Contains(rune.Value), $"{line}: U+{rune.Value:x}");
                }
            }
        }
    }

    [Fact]
    public void CheersOnlyForActionSteps()
    {
        foreach (var language in Languages)
        {
            foreach (var step in Enum.GetValues<TourStep>())
            {
                var cheers = TourLines.Cheers(step, language);
                if (ActionSteps.Contains(step))
                {
                    Assert.True(cheers.Count >= 3, $"{step} {language}");
                    Assert.True(cheers.Distinct(StringComparer.Ordinal).Count() == cheers.Count, $"duplicate in {step} {language}");
                }
                else
                {
                    Assert.True(cheers.Count == 0, $"{step} {language}");
                }
            }
        }
    }

    [Fact]
    public void CheersDifferFromEverySpeechLineAndStepLine()
    {
        foreach (var language in Languages)
        {
            var others = ExistingLines(language);
            others.UnionWith(Enum.GetValues<TourStep>().Select(step => Line(step, language)));
            foreach (var step in ActionSteps)
            {
                foreach (var cheer in TourLines.Cheers(step, language))
                {
                    Assert.False(others.Contains(cheer), $"{cheer} is already a line");
                }
            }
            var all = ActionSteps.SelectMany(step => TourLines.Cheers(step, language)).ToList();
            Assert.True(all.Distinct(StringComparer.Ordinal).Count() == all.Count, $"a cheer repeats across steps in {language}");
        }
    }

    [Fact]
    public void LanguagesDifferAndFollowL10n()
    {
        foreach (var step in Enum.GetValues<TourStep>())
        {
            Assert.True(Line(step, "en-US") != Line(step, "tr-TR"), $"{step}");
            Assert.Equal(Line(step, "tr-TR"), Line(step, "tr"));
            Assert.Equal(Line(step, "en-US"), Line(step, "de-DE"));
        }
        foreach (var step in ActionSteps)
        {
            Assert.NotEqual(TourLines.Cheers(step, "tr-TR"), TourLines.Cheers(step, "en-US"));
        }
    }

    /// <summary>Every line a pet may say outside the tour: the event pools at every hour and every exchange, named
    /// and unnamed.</summary>
    private static HashSet<string> ExistingLines(string language)
    {
        var lines = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ev in SpeechEvent.AllCases)
        {
            lines.UnionWith(SpeechLines.Lines(ev, language));
            for (var hour = 0; hour < 24; hour++)
            {
                foreach (var first in new[] { false, true })
                {
                    lines.UnionWith(SpeechLines.Lines(ev, language, hour, first));
                }
            }
        }
        foreach (var exchange in GreetingExchange.All(language))
        {
            foreach (var name in new[] { null, "Boncuk", "Tarçın" })
            {
                var texts = exchange.Texts(name, name, _ => true);
                lines.Add(texts.Opener);
                lines.Add(texts.Reply);
            }
        }
        return lines;
    }
}

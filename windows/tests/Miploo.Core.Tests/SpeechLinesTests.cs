using System.Globalization;

namespace Miploo.Core.Tests;

/// <summary>Port of SpeechLinesTests.swift. The Swift <c>fontCharacters()</c> (CoreText) is
/// <see cref="FontCharacters.Load"/> (the font's cmap, same file).</summary>
public class SpeechLinesTests
{
    private static readonly string[] Languages = ["en-US", "tr-TR"];

    /// <summary>Swift <c>Character.isNewline</c>: LF, VT, FF, CR, NEL, LS, PS (CR LF is one of them too).</summary>
    internal static bool HasNewline(string text) =>
        text.Any(c => c is '\n' or '\u000B' or '\u000C' or '\r' or '\u0085' or '\u2028' or '\u2029');

    internal static int Count(string text) => new StringInfo(text).LengthInTextElements;

    /// <summary>Every line any pool can give: the general pools, every hour's pools with and without a first
    /// return, and every exchange's opener and reply, named with sample names.</summary>
    private static HashSet<string> EveryLine(string language)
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
            foreach (var name in new[] { "Tarçın", "Bo", "Furby", "Pamuk Şeker" })
            {
                var texts = exchange.Texts(name, name, _ => true);
                lines.Add(texts.Opener);
                lines.Add(texts.Reply);
            }
        }
        return lines;
    }

    [Fact]
    public void EveryLineFitsOneLineAndTheFont()
    {
        var characters = FontCharacters.Load();
        foreach (var language in Languages)
        {
            foreach (var line in EveryLine(language))
            {
                Assert.True(Count(line) <= SpeechLines.MaxLength, line);
                Assert.False(line.Length == 0);
                Assert.False(HasNewline(line), line);
                Assert.False(line.Contains("...", StringComparison.Ordinal), $"use the one-character ellipsis: {line}");
                foreach (var rune in line.EnumerateRunes())
                {
                    Assert.True(characters.Contains(rune.Value), $"{line}: U+{rune.Value:x}");
                }
            }
        }
    }

    [Fact]
    public void FontCoversTurkishAndEllipsis()
    {
        var characters = FontCharacters.Load();
        foreach (var rune in "çÇğĞıİöÖşŞüÜ…".EnumerateRunes())
        {
            Assert.True(characters.Contains(rune.Value), $"U+{rune.Value:x}");
        }
    }

    [Fact]
    public void EnoughLinesPerEventAndLanguage()
    {
        foreach (var language in Languages)
        {
            foreach (var ev in SpeechEvent.AllCases)
            {
                var minimum = ev == SpeechEvent.FellAsleep ? 3 : 6;
                var lines = SpeechLines.Lines(ev, language);
                Assert.True(lines.Count >= minimum, $"{ev} {language}");
                Assert.True(lines.Distinct(StringComparer.Ordinal).Count() == lines.Count, $"duplicate in {ev} {language}");
            }
        }
    }

    [Fact]
    public void TurkishLinesSayPetNotHayvan()
    {
        foreach (var line in EveryLine("tr-TR"))
        {
            Assert.False(line.ToLowerInvariant().Contains("hayvan", StringComparison.Ordinal), line);
        }
    }

    [Fact]
    public void LanguagesDiffer()
    {
        foreach (var ev in SpeechEvent.AllCases)
        {
            Assert.False(SpeechLines.Lines(ev, "en-US").SequenceEqual(SpeechLines.Lines(ev, "tr-TR")), $"{ev}");
        }
    }

    [Fact]
    public void LanguageRuleMatchesL10n()
    {
        Assert.Equal(SpeechLines.Lines(SpeechEvent.Woke, "tr-TR"), SpeechLines.Lines(SpeechEvent.Woke, "tr"));
        Assert.Equal(SpeechLines.Lines(SpeechEvent.Woke, "tr-TR"), SpeechLines.Lines(SpeechEvent.Woke, "TR-tr"));
        Assert.Equal(SpeechLines.Lines(SpeechEvent.Woke, "en-US"), SpeechLines.Lines(SpeechEvent.Woke, "de-DE"));
        Assert.Equal(SpeechLines.Lines(SpeechEvent.Woke, "en-US"), SpeechLines.Lines(SpeechEvent.Woke, ""));
    }
}

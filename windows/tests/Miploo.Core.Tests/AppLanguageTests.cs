using System.Globalization;

namespace Miploo.Core.Tests;

/// <summary>Tests that change the process-wide language (or the injected system languages) run in this
/// collection, one at a time, never next to another test class.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessLanguageCollection
{
    public const string Name = "Process language";
}

[Collection(ProcessLanguageCollection.Name)]
public sealed class AppLanguageTests : IDisposable
{
    private readonly AppLanguage _savedChoice;
    private readonly Func<IReadOnlyList<string>> _savedSystemLanguages;

    public AppLanguageTests()
    {
        _savedChoice = L10n.LanguageChoice;
        _savedSystemLanguages = L10n.SystemLanguagesProvider;
    }

    /// <summary>The language is process-wide: every test that sets it puts it back, so the suite stays
    /// order-independent.</summary>
    public void Dispose()
    {
        L10n.SetLanguage(_savedChoice);
        L10n.SetSystemLanguages(_savedSystemLanguages);
    }

    // Code resolution

    [Fact]
    public void SystemUsesTheFirstSystemLanguage()
    {
        Assert.Equal("tr-TR", AppLanguage.System.Code(["tr-TR", "en-US"]));
        Assert.Equal("de-DE", AppLanguage.System.Code(["de-DE", "tr-TR"]));
    }

    [Fact]
    public void SystemWithNoSystemLanguageIsEnglish()
    {
        Assert.Equal("en", AppLanguage.System.Code([]));
    }

    [Fact]
    public void ExplicitChoicesIgnoreTheSystem()
    {
        Assert.Equal("tr", AppLanguage.Turkish.Code(["en-US"]));
        Assert.Equal("en", AppLanguage.English.Code(["tr-TR"]));
        Assert.Equal("tr", AppLanguage.Turkish.Code([]));
        Assert.Equal("en", AppLanguage.English.Code([]));
    }

    /// <summary>The language strings are actually built in, by the same "tr…" rule as every table.</summary>
    [Fact]
    public void ResolveGivesTheLanguageTheStringsUse()
    {
        Assert.Equal(AppLanguage.Turkish, AppLanguage.System.Resolve(["tr-TR", "en-US"]));
        Assert.Equal(AppLanguage.Turkish, AppLanguage.System.Resolve(["TR"]));
        Assert.Equal(AppLanguage.English, AppLanguage.System.Resolve(["de-DE", "tr-TR"]));
        Assert.Equal(AppLanguage.English, AppLanguage.System.Resolve([]));
        Assert.Equal(AppLanguage.Turkish, AppLanguage.Turkish.Resolve(["en-US"]));
        Assert.Equal(AppLanguage.English, AppLanguage.English.Resolve(["tr-TR"]));
    }

    /// <summary>A Turkish process culture (dotless i) does not change the rule.</summary>
    [Fact]
    public void ResolveIgnoresTheProcessCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.Equal(AppLanguage.Turkish, AppLanguage.System.Resolve(["TR-tr"]));
            Assert.Equal(AppLanguage.English, AppLanguage.System.Resolve(["IT-it"]));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void RawValuesAreStableForStoredPreferences()
    {
        Assert.Equal([AppLanguage.System, AppLanguage.Turkish, AppLanguage.English], AppLanguage.AllCases);
        Assert.True(AppLanguage.TryParse("system", out var system));
        Assert.Equal(AppLanguage.System, system);
        Assert.True(AppLanguage.TryParse("tr", out var turkish));
        Assert.Equal(AppLanguage.Turkish, turkish);
        Assert.True(AppLanguage.TryParse("en", out var english));
        Assert.Equal(AppLanguage.English, english);
        Assert.False(AppLanguage.TryParse("de", out _));
        Assert.Equal("system", AppLanguage.System.RawValue);
        Assert.Equal("tr", AppLanguage.Turkish.RawValue);
        Assert.Equal("en", AppLanguage.English.RawValue);
    }

    // Display names

    [Fact]
    public void LanguageNamesAreNotTranslated()
    {
        foreach (var language in new[] { "en-US", "tr-TR" })
        {
            Assert.Equal("Türkçe", AppLanguage.Turkish.DisplayName(language));
            Assert.Equal("English", AppLanguage.English.DisplayName(language));
        }
    }

    [Fact]
    public void SystemNameIsLocalized()
    {
        Assert.Equal("System", AppLanguage.System.DisplayName("en-US"));
        Assert.Equal("Sistem", AppLanguage.System.DisplayName("tr-TR"));
    }

    [Fact]
    public void LanguageMenuTitleShowsBothWordsInBothLanguages()
    {
        Assert.Equal("Language / Dil", L10n.String(L10n.Key.Language, "en-US"));
        Assert.Equal("Language / Dil", L10n.String(L10n.Key.Language, "tr-TR"));
    }

    // Process-wide language

    /// <summary>The Swift test also checks <c>PetNameProblem.tooLong(max: 30).message()</c> in both languages;
    /// that assertion moves to the task that ports <c>PetName</c>.</summary>
    [Fact]
    public void StringsFollowTheChosenLanguage()
    {
        L10n.SetLanguage(AppLanguage.Turkish);
        Assert.Equal(AppLanguage.Turkish, L10n.LanguageChoice);
        Assert.Equal("tr", L10n.CurrentLanguage);
        Assert.Equal("Konuşma Balonları", L10n.String(L10n.Key.SpeechBubbles));
        Assert.Equal("8 bulundu, 6 bekleniyordu", L10n.Format(L10n.Key.ImportMismatch, null, 8, 6));
        Assert.Equal("En fazla 30 karakter kullanın.", PetNameProblem.TooLong(30).Message());
        Assert.Equal("Sistem", AppLanguage.System.DisplayName());

        L10n.SetLanguage(AppLanguage.English);
        Assert.Equal("en", L10n.CurrentLanguage);
        Assert.Equal("Speech Bubbles", L10n.String(L10n.Key.SpeechBubbles));
        Assert.Equal("8 found, 6 expected", L10n.Format(L10n.Key.ImportMismatch, null, 8, 6));
        Assert.Equal("Use at most 30 characters.", PetNameProblem.TooLong(30).Message());
    }

    /// <summary>Swift compares with <c>Locale.preferredLanguages</c>; here the system languages are whatever
    /// the app injected (by default the process UI culture).</summary>
    [Fact]
    public void SystemChoiceFollowsTheSystemAgain()
    {
        L10n.SetLanguage(AppLanguage.Turkish);
        L10n.SetLanguage(AppLanguage.System);
        Assert.Equal(AppLanguage.System, L10n.LanguageChoice);
        Assert.Equal(AppLanguage.System.Code(L10n.SystemLanguages), L10n.CurrentLanguage);
        Assert.Equal(
            L10n.String(L10n.Key.SpeechBubbles, L10n.SystemLanguages.FirstOrDefault() ?? "en"),
            L10n.String(L10n.Key.SpeechBubbles));
    }

    /// <summary>Windows only: the system languages are injected and read again on every lookup, so a change
    /// of the Windows display language is followed without restarting.</summary>
    [Fact]
    public void SystemChoiceUsesTheInjectedSystemLanguagesOnEveryRead()
    {
        IReadOnlyList<string> languages = ["tr-TR", "en-US"];
        L10n.SetSystemLanguages(() => languages);
        L10n.SetLanguage(AppLanguage.System);
        Assert.Equal("tr-TR", L10n.CurrentLanguage);
        Assert.Equal("Konuşma Balonları", L10n.String(L10n.Key.SpeechBubbles));

        languages = ["en-GB"];
        Assert.Equal("en-GB", L10n.CurrentLanguage);
        Assert.Equal("Speech Bubbles", L10n.String(L10n.Key.SpeechBubbles));

        languages = [];
        Assert.Equal("en", L10n.CurrentLanguage);

        L10n.SetLanguage(AppLanguage.Turkish);
        Assert.Equal("tr", L10n.CurrentLanguage);
    }

    [Fact]
    public void DefaultSystemLanguagesAreTheProcessUiCulture()
    {
        L10n.SetSystemLanguages(null);
        var name = CultureInfo.CurrentUICulture.Name;
        string[] expected = name.Length == 0 ? [] : [name];
        Assert.Equal(expected, L10n.SystemLanguages);
    }

    [Fact]
    public void ExplicitLanguageArgumentStillWins()
    {
        L10n.SetLanguage(AppLanguage.Turkish);
        Assert.Equal("Speech Bubbles", L10n.String(L10n.Key.SpeechBubbles, "en-US"));
        L10n.SetLanguage(AppLanguage.English);
        Assert.Equal("Konuşma Balonları", L10n.String(L10n.Key.SpeechBubbles, "tr-TR"));
    }

    [Fact]
    public void CurrentLanguageCanBeReadFromManyThreads()
    {
        L10n.SetLanguage(AppLanguage.Turkish);
        var failures = 0;
        Parallel.For(0, 200, index =>
        {
            if (index % 50 == 0)
            {
                L10n.SetLanguage(AppLanguage.Turkish);
            }
            if (L10n.CurrentLanguage != "tr")
            {
                Interlocked.Increment(ref failures);
            }
        });
        Assert.Equal(0, failures);
    }

    // Localized text kept for later

    [Fact]
    public void LocalizedTextRendersInTheLanguageCurrentWhenShown()
    {
        var notice = LocalizedText.Key(L10n.Key.PetRemovedElsewhere, new LocalizedText.Argument.Text("Rex"));
        Assert.Equal("“Rex” was deleted outside this window.", notice.String("en-US"));
        Assert.Equal("“Rex” bu pencerenin dışında silindi.", notice.String("tr-TR"));
        L10n.SetLanguage(AppLanguage.Turkish);
        Assert.Equal("“Rex” bu pencerenin dışında silindi.", notice.String());
        L10n.SetLanguage(AppLanguage.English);
        Assert.Equal("“Rex” was deleted outside this window.", notice.String());
    }

    [Fact]
    public void LocalizedTextFormatsNumbersAndKeepsVerbatimText()
    {
        Assert.Equal(
            L10n.Format(L10n.Key.ImportErrorRowCount, "tr-TR", 7, 8),
            LocalizedText.Key(L10n.Key.ImportErrorRowCount,
                new LocalizedText.Argument.Int(7), new LocalizedText.Argument.Int(8)).String("tr-TR"));
        Assert.Equal("Saved sheet", LocalizedText.Key(L10n.Key.ImportStoredSheet).String("en-US"));
        Assert.Equal("walk%d.png", LocalizedText.Verbatim("walk%d.png").String("tr-TR"));
        Assert.Equal("walk{0}.png", LocalizedText.Verbatim("walk{0}.png").String("tr-TR"));
        Assert.Equal(LocalizedText.Key(L10n.Key.ImportStoredSheet), LocalizedText.Key(L10n.Key.ImportStoredSheet));
        Assert.NotEqual(LocalizedText.Key(L10n.Key.ImportStoredSheet), LocalizedText.Verbatim("Saved sheet"));
    }

    /// <summary>Windows only: equality compares the arguments too, as Swift's synthesized Equatable does.</summary>
    [Fact]
    public void LocalizedTextEqualityComparesArguments()
    {
        var rex = LocalizedText.Key(L10n.Key.PetRemovedElsewhere, new LocalizedText.Argument.Text("Rex"));
        Assert.Equal(rex, LocalizedText.Key(L10n.Key.PetRemovedElsewhere, new LocalizedText.Argument.Text("Rex")));
        Assert.Equal(rex.GetHashCode(),
            LocalizedText.Key(L10n.Key.PetRemovedElsewhere, new LocalizedText.Argument.Text("Rex")).GetHashCode());
        Assert.NotEqual(rex, LocalizedText.Key(L10n.Key.PetRemovedElsewhere, new LocalizedText.Argument.Text("Kedi")));
        Assert.NotEqual(rex, LocalizedText.Key(L10n.Key.PetRemovedChangesDropped, new LocalizedText.Argument.Text("Rex")));
        Assert.NotEqual<LocalizedText.Argument>(new LocalizedText.Argument.Int(7), new LocalizedText.Argument.Text("7"));
        Assert.Equal(LocalizedText.Verbatim("a"), LocalizedText.Verbatim("a"));
    }
}

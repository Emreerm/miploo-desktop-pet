using System.Globalization;

namespace Miploo.Core;

/// <summary>The language the app shows, chosen in the menu. <see cref="System"/> follows the first Windows UI
/// language (injected with <see cref="L10n.SetSystemLanguages"/>). Raw values (<c>system</c>, <c>tr</c>,
/// <c>en</c>) via <c>RawValue</c> are the stored preference. Declaration order is the Swift <c>allCases</c>
/// order.</summary>
public enum AppLanguage
{
    System,
    Turkish,
    English,
}

public static class AppLanguageExtensions
{
    private static readonly AppLanguage[] AllCasesArray = [AppLanguage.System, AppLanguage.Turkish, AppLanguage.English];

    extension(AppLanguage)
    {
        public static IReadOnlyList<AppLanguage> AllCases => AllCasesArray;

        /// <summary>Swift <c>AppLanguage(rawValue:)</c>: exact, case-sensitive match of the raw value.</summary>
        public static bool TryParse(string? rawValue, out AppLanguage language)
        {
            foreach (var candidate in AllCasesArray)
            {
                if (string.Equals(candidate.RawValue, rawValue, StringComparison.Ordinal))
                {
                    language = candidate;
                    return true;
                }
            }
            language = default;
            return false;
        }
    }

    extension(AppLanguage language)
    {
        public string RawValue => language switch
        {
            AppLanguage.System => "system",
            AppLanguage.Turkish => "tr",
            AppLanguage.English => "en",
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown app language."),
        };

        /// <summary>The language code strings are built with: the first system language for
        /// <see cref="AppLanguage.System"/> ("en" when the list is empty), otherwise the choice's own code.</summary>
        public string Code(IReadOnlyList<string> systemLanguages)
        {
            ArgumentNullException.ThrowIfNull(systemLanguages);
            return language == AppLanguage.System
                ? (systemLanguages.Count > 0 ? systemLanguages[0] : "en")
                : language.RawValue;
        }

        /// <summary>The language strings are built in for this choice: <see cref="AppLanguage.Turkish"/> or
        /// <see cref="AppLanguage.English"/>, by the rule every localized table uses on <see cref="Code"/>
        /// ("tr…" is Turkish, anything else English).</summary>
        public AppLanguage Resolve(IReadOnlyList<string> systemLanguages) =>
            L10n.IsTurkish(language.Code(systemLanguages)) ? AppLanguage.Turkish : AppLanguage.English;

        /// <summary>The menu title. Each language is named in itself, so someone who cannot read the current
        /// language still finds their own; only <see cref="AppLanguage.System"/> is translated.
        /// <paramref name="displayLanguage"/> <c>null</c> means <see cref="L10n.CurrentLanguage"/>.</summary>
        public string DisplayName(string? displayLanguage = null) => language switch
        {
            AppLanguage.System => L10n.String(L10n.Key.LanguageSystem, displayLanguage),
            AppLanguage.Turkish => "Türkçe",
            AppLanguage.English => "English",
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown app language."),
        };
    }
}

/// <summary>The process-wide language choice. The app sets it on the UI thread; tests and any thread read it, so
/// access goes through a lock. The system languages come from an injected provider, read on every lookup.</summary>
internal sealed class LanguageSetting
{
    public static LanguageSetting Shared { get; } = new();

    private readonly Lock _lock = new();
    private AppLanguage _choice = AppLanguage.System;
    private Func<IReadOnlyList<string>> _systemLanguages = DefaultSystemLanguages;

    /// <summary>Until the app injects the Windows UI languages: the process UI culture, or none when it is the
    /// invariant culture (then <see cref="AppLanguage.System"/> resolves to "en").</summary>
    public static IReadOnlyList<string> DefaultSystemLanguages()
    {
        var name = CultureInfo.CurrentUICulture.Name;
        return name.Length == 0 ? [] : [name];
    }

    public AppLanguage Choice
    {
        get { lock (_lock) { return _choice; } }
        set { lock (_lock) { _choice = value; } }
    }

    public Func<IReadOnlyList<string>> SystemLanguagesProvider
    {
        get { lock (_lock) { return _systemLanguages; } }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            lock (_lock) { _systemLanguages = value; }
        }
    }

    /// <summary>The provider's current list; a provider that returns <c>null</c> counts as an empty list.</summary>
    public IReadOnlyList<string> SystemLanguages => SystemLanguagesProvider() ?? [];

    /// <summary>Resolved on every read, so <see cref="AppLanguage.System"/> follows a change of the display
    /// language. The provider runs outside the lock.</summary>
    public string Code => Choice.Code(SystemLanguages);
}

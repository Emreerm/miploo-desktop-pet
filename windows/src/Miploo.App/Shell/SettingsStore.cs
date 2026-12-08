using System.Text.Json.Nodes;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>The user's preferences (Swift <c>Settings</c>, Settings.swift), kept in <c>settings.json</c> through
/// <see cref="AppSettings"/>, the file's one writer. Keys and defaults are the Mac's: <c>petSize</c> (medium),
/// <c>isHidden</c> (false), <c>speechBubbles</c> (true when absent), <c>language</c> (system), <c>tourSeen</c> (false),
/// <c>samplePetInstalled</c> (false), <c>selectedPetID</c> (none).</summary>
/// <remarks>
/// <para>Reading is tolerant, key by key: a missing, damaged or hand-edited file, or one key of the wrong type or
/// spelling, gives that key's default (values are case-sensitive, as on the Mac). Unknown keys are kept.</para>
/// <para>Launch options (<c>--size</c>, <c>--speech-bubbles</c>, <c>--language</c>) win over the file for this run
/// and are never written (the Mac's argument domain). A set on an overridden key is the user's choice: it is written
/// and applies, and the option no longer applies to that key.</para>
/// <para>A setter writes its key at once, atomically. A write the file system refuses (a locked or read-only file)
/// never throws: the new value applies for this run, one warning line is reported per failure, the old file stays
/// whole, and the value is written again with the next write that succeeds.</para>
/// <para><see cref="Changed"/> is raised once per real change of a value the screen shows (size, hidden, bubbles,
/// language), on the setter's thread, after the value is in place; never for a same-value set. As on the Mac
/// (Settings.swift:88-105, PetLibraryModel.swift:231) <c>tourSeen</c>, <c>samplePetInstalled</c> and
/// <c>selectedPetID</c> do not raise it.</para>
/// <para>Thread-safe: values and writes are serialized by a lock; handlers run outside it.</para>
/// </remarks>
public sealed class SettingsStore
{
    public const string PetSizeKey = "petSize";
    public const string IsHiddenKey = "isHidden";
    public const string SpeechBubblesKey = AppSettings.SpeechBubblesKey;
    public const string LanguageKey = "language";
    public const string TourSeenKey = "tourSeen";
    public const string SamplePetInstalledKey = AppSettings.SamplePetInstalledKey;
    public const string SelectedPetIdKey = "selectedPetID";

    private readonly Lock _lock = new();
    private readonly AppSettings _file;
    /// <summary>Launch-option values still in force, by key.</summary>
    private readonly Dictionary<string, JsonNode> _overrides = new(StringComparer.Ordinal);
    /// <summary>Values set in this run that the file does not hold yet (a refused write), by key; null removes.</summary>
    private readonly Dictionary<string, JsonNode?> _unsaved = new(StringComparer.Ordinal);

    /// <param name="path">The settings file (<c>settings.json</c> in the data root).</param>
    /// <param name="overrides">This run's launch options; only the ones that name a setting are used.</param>
    /// <param name="warn">Hears, one line each, why a file present was not used and why a value was not saved.</param>
    public SettingsStore(string path, LaunchOptions overrides, Action<string>? warn)
        : this(path, overrides, warn, move: null)
    {
    }

    /// <param name="move">Tests: replaces the final move of the temp file over the settings file.</param>
    internal SettingsStore(string path, LaunchOptions overrides, Action<string>? warn, Action<string, string>? move)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        _file = AppSettings.LoadFile(path, warn, move);
        if (overrides.Size is { } size)
        {
            _overrides[PetSizeKey] = JsonValue.Create(size.RawValue);
        }
        if (overrides.SpeechBubbles is { } bubbles)
        {
            _overrides[SpeechBubblesKey] = JsonValue.Create(bubbles);
        }
        if (overrides.Language is { } language)
        {
            _overrides[LanguageKey] = JsonValue.Create(language.RawValue);
        }
    }

    /// <summary>The store for <c>settings.json</c> in <paramref name="dataRoot"/>.</summary>
    public static SettingsStore Open(string dataRoot, LaunchOptions overrides, Action<string>? warn)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataRoot);
        return new SettingsStore(Path.Combine(dataRoot, AppSettings.FileName), overrides, warn);
    }

    /// <summary>Raised once per real change of size, hidden, bubbles or language, on the setter's thread.</summary>
    public event Action? Changed;

    public string FilePath => _file.FilePath;

    /// <summary>Whether a launch option still decides <paramref name="key"/> for this run.</summary>
    public bool IsOverridden(string key)
    {
        lock (_lock)
        {
            return _overrides.ContainsKey(key);
        }
    }

    /// <summary>Mac <c>petSize</c>: medium unless the file says small, medium or large.</summary>
    public PetSize PetSize
    {
        get => PetSize.TryParse(String(PetSizeKey), out var size) ? size : PetSize.Medium;
        set => Set(PetSizeKey, JsonValue.Create(value.RawValue), () => PetSize == value, notify: true);
    }

    /// <summary>Mac <c>isHidden</c>: "Hide Pet" / "Hide All Pets"; false unless the file says <c>true</c>.</summary>
    public bool IsHidden
    {
        get => Bool(IsHiddenKey) ?? false;
        set => Set(IsHiddenKey, JsonValue.Create(value), () => IsHidden == value, notify: true);
    }

    /// <summary>Mac <c>speechBubbles</c>: on unless the file says <c>false</c> (only a JSON boolean counts; Windows
    /// writes only booleans).</summary>
    public bool SpeechBubbles
    {
        get => Bool(SpeechBubblesKey) ?? true;
        set => Set(SpeechBubblesKey, JsonValue.Create(value), () => SpeechBubbles == value, notify: true);
    }

    /// <summary>Mac <c>language</c>: the menu's choice, <see cref="AppLanguage.System"/> unless the file says
    /// <c>tr</c> or <c>en</c>. Setting it does not change <see cref="L10n"/>; whoever handles
    /// <see cref="Changed"/> applies it.</summary>
    public AppLanguage Language
    {
        get => AppLanguage.TryParse(String(LanguageKey), out var language) ? language : AppLanguage.System;
        set => Set(LanguageKey, JsonValue.Create(value.RawValue), () => Language == value, notify: true);
    }

    /// <summary>Mac <c>tourSeen</c>: the first-run tour was finished or skipped.</summary>
    public bool TourSeen
    {
        get => Bool(TourSeenKey) ?? false;
        set => Set(TourSeenKey, JsonValue.Create(value), () => TourSeen == value, notify: false);
    }

    /// <summary>Mac <c>samplePetInstalled</c>: Boncuk was installed once and is never installed again at launch.</summary>
    public bool SamplePetInstalled
    {
        get => Bool(SamplePetInstalledKey) ?? false;
        set => Set(SamplePetInstalledKey, JsonValue.Create(value), () => SamplePetInstalled == value, notify: false);
    }

    /// <summary>Mac <c>selectedPetID</c>: the import window's last selected pet; null removes the key.</summary>
    public string? SelectedPetId
    {
        get => String(SelectedPetIdKey);
        set => Set(SelectedPetIdKey, value is null ? null : JsonValue.Create(value),
            () => string.Equals(SelectedPetId, value, StringComparison.Ordinal), notify: false);
    }

    /// <summary>The language strings are built in: <see cref="AppLanguage.Turkish"/> or
    /// <see cref="AppLanguage.English"/>, resolving <see cref="AppLanguage.System"/> from
    /// <paramref name="preferredUiLanguages"/> by the core's rule (<see cref="AppLanguageExtensions"/>).</summary>
    public AppLanguage EffectiveLanguage(IReadOnlyList<string> preferredUiLanguages)
    {
        ArgumentNullException.ThrowIfNull(preferredUiLanguages);
        return Language.Resolve(preferredUiLanguages);
    }

    private bool? Bool(string key) =>
        Current(key) is JsonValue value && value.TryGetValue<bool>(out var result) ? result : null;

    private string? String(string key) =>
        Current(key) is JsonValue value && value.TryGetValue<string>(out var result) ? result : null;

    /// <summary>The value in force: a launch option, else a value not saved yet, else the file's.</summary>
    private JsonNode? Current(string key)
    {
        lock (_lock)
        {
            if (_overrides.TryGetValue(key, out var forced))
            {
                return forced;
            }
            if (_unsaved.TryGetValue(key, out var pending))
            {
                return pending;
            }
            return _file.Bool(key) is { } flag ? JsonValue.Create(flag)
                : _file.String(key) is { } text ? JsonValue.Create(text)
                : null;
        }
    }

    /// <summary>Applies <paramref name="value"/> unless <paramref name="same"/> says the value in force already is
    /// it (compared as the getter reads, so setting a key's default over an absent or wrong-typed value is not a
    /// change).</summary>
    private void Set(string key, JsonNode? value, Func<bool> same, bool notify)
    {
        lock (_lock)
        {
            // Lock is re-entrant: the getter behind same() takes it again on this thread.
            if (same())
            {
                return;
            }
            _overrides.Remove(key);
            _unsaved[key] = value;
            // The key and anything an earlier refused write left behind, in one atomic write.
            if (_file.TrySet(new Dictionary<string, JsonNode?>(_unsaved, StringComparer.Ordinal)))
            {
                _unsaved.Clear();
            }
        }
        if (notify)
        {
            Changed?.Invoke();
        }
    }
}

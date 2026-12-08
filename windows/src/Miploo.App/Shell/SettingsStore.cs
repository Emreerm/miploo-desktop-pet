using System.Text.Json.Nodes;
using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>The user's preferences (Swift <c>Settings</c>, Settings.swift), kept in <c>settings.json</c> through
/// <see cref="AppSettings"/>, the file's one writer. Keys and defaults are the Mac's: <c>petSize</c> (medium),
/// <c>isHidden</c> (false), <c>speechBubbles</c> (true when absent), <c>language</c> (system), <c>tourSeen</c> (false),
/// <c>samplePetInstalled</c> (false), <c>selectedPetID</c> (none).</summary>
/// <remarks>
/// <para>Reading is tolerant, key by key: a missing, damaged or hand-edited file, or one key of the wrong type or
/// spelling, gives that key's default (values are case-sensitive, as on the Mac). Unknown keys are kept. A file is
/// never written over unread: see <see cref="AppSettings"/> (merge with the file as it is now; a damaged file is
/// kept once as <c>settings.json.damaged</c>; an unreadable one is left alone and tried again with the next
/// write).</para>
/// <para>Launch options (<c>--size</c>, <c>--speech-bubbles</c>, <c>--language</c>) win over the file for this run
/// and are never written (the Mac's argument domain). A set on an overridden key is the user's choice: it is written
/// and applies, and the option no longer applies to that key.</para>
/// <para>A setter applies its value and raises <see cref="Changed"/> at once and never waits for the disk: the
/// file is written off the caller's thread, one write at a time, in the order of the sets (a write takes the latest
/// value of every key set since the last one, so the file ends with the last value). Each write is atomic and
/// changes only the keys that were set. <see cref="Flush"/> (also <see cref="Dispose"/>) waits for the pending
/// write; the app calls it at exit. A write the file system refuses (a locked or read-only file) never throws: the
/// new value applies for this run, one warning line is reported per failed write, the old file stays whole, and
/// the value is written again with the write of the next set (not in a loop, not by <see cref="Flush"/>, so a locked
/// file warns once per set). The warning callback may
/// run on the writer thread. A programming error in the writer is rethrown by the next <see cref="Flush"/>.</para>
/// <para><see cref="Changed"/> is raised once per real change of a value the screen shows (size, hidden, bubbles,
/// language), on the setter's thread, after the value is in place; never for a same-value set. As on the Mac
/// (Settings.swift:88-105, PetLibraryModel.swift:231) <c>tourSeen</c>, <c>samplePetInstalled</c> and
/// <c>selectedPetID</c> do not raise it.</para>
/// <para>Thread-safe: values are guarded by a lock that no disk work holds; handlers run outside it.</para>
/// </remarks>
public sealed class SettingsStore : IDisposable
{
    public const string PetSizeKey = "petSize";
    public const string IsHiddenKey = "isHidden";
    public const string SpeechBubblesKey = AppSettings.SpeechBubblesKey;
    public const string LanguageKey = "language";
    public const string TourSeenKey = "tourSeen";
    public const string SamplePetInstalledKey = AppSettings.SamplePetInstalledKey;
    public const string SelectedPetIdKey = "selectedPetID";

    private static readonly string[] Keys =
        [PetSizeKey, IsHiddenKey, SpeechBubblesKey, LanguageKey, TourSeenKey, SamplePetInstalledKey, SelectedPetIdKey];

    /// <summary>Guards the values below; never held during disk work.</summary>
    private readonly Lock _lock = new();
    /// <summary>Serializes the file writes (the writer task and <see cref="Flush"/>); only the writer touches
    /// <see cref="_file"/> after construction.</summary>
    private readonly Lock _writeLock = new();
    private readonly AppSettings _file;
    private readonly Action<string>? _warn;
    /// <summary>The known keys as the file held them at launch (absent keys are not listed).</summary>
    private readonly Dictionary<string, JsonNode> _loaded = new(StringComparer.Ordinal);
    /// <summary>Launch-option values still in force, by key.</summary>
    private readonly Dictionary<string, JsonNode> _overrides = new(StringComparer.Ordinal);
    /// <summary>Values set in this run, by key; null removes. They are what the getters read from then on.</summary>
    private readonly Dictionary<string, JsonNode?> _set = new(StringComparer.Ordinal);
    /// <summary>Values set since the last write took the pending ones.</summary>
    private readonly Dictionary<string, JsonNode?> _dirty = new(StringComparer.Ordinal);
    /// <summary>Values a write could not save; written again with the next write a set starts.</summary>
    private readonly Dictionary<string, JsonNode?> _refused = new(StringComparer.Ordinal);
    /// <summary>The running writer; completed when idle.</summary>
    private Task _writer = Task.CompletedTask;
    private bool _writerRunning;
    private Exception? _writerFault;
    /// <summary>Set under <see cref="_writeLock"/> while Flush retries only refused values: that retry does not warn
    /// again (each failed write of a choice warns once).</summary>
    private bool _quietRetry;
    /// <summary>Hands the language in force to <c>L10n</c> (review p4-3 I1); null in tests that do not look.</summary>
    private readonly Action<AppLanguage>? _applyLanguage;

    /// <param name="path">The settings file (<c>settings.json</c> in the data root).</param>
    /// <param name="overrides">This run's launch options; only the ones that name a setting are used.</param>
    /// <param name="warn">Hears, one line each, why a file present was not used and why a value was not saved.</param>
    /// <param name="applyLanguage">Receives the language in force: once here (the launch option, else the stored
    /// choice, else <see cref="AppLanguage.System"/>) and on every real change of <see cref="Language"/>, before
    /// <see cref="Changed"/> is raised, so every subscriber builds its text in the new language whatever the order of
    /// subscription (the Mac sets it in the setter). The app passes <c>L10n.SetLanguage</c>.</param>
    public SettingsStore(string path, LaunchOptions overrides, Action<string>? warn,
                         Action<AppLanguage>? applyLanguage = null)
        : this(path, overrides, warn, move: null, applyLanguage: applyLanguage)
    {
    }

    /// <param name="move">Tests: replaces the final move of the temp file over the settings file.</param>
    /// <param name="read">Tests: replaces the reading of the file (at launch and before each write).</param>
    internal SettingsStore(string path, LaunchOptions overrides, Action<string>? warn, Action<string, string>? move,
                           Func<string, byte[]>? read = null, Action<AppLanguage>? applyLanguage = null)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        _warn = warn;
        _applyLanguage = applyLanguage;
        _file = AppSettings.LoadFile(path, line =>
        {
            if (!_quietRetry)
            {
                warn?.Invoke(line);
            }
        }, move, read);
        foreach (var key in Keys)
        {
            if (_file.Bool(key) is { } flag)
            {
                _loaded[key] = JsonValue.Create(flag);
            }
            else if (_file.String(key) is { } text)
            {
                _loaded[key] = JsonValue.Create(text);
            }
        }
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
        ApplyLanguage(Language);
    }

    /// <summary>The store for <c>settings.json</c> in <paramref name="dataRoot"/>.</summary>
    /// <param name="applyLanguage">See the constructor: <c>L10n.SetLanguage</c> in the app.</param>
    public static SettingsStore Open(string dataRoot, LaunchOptions overrides, Action<string>? warn,
                                     Action<AppLanguage>? applyLanguage = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataRoot);
        return new SettingsStore(Path.Combine(dataRoot, AppSettings.FileName), overrides, warn, applyLanguage);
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
        set => Set(LanguageKey, JsonValue.Create(value.RawValue), () => Language == value, notify: true,
            beforeNotify: () => ApplyLanguage(value));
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

    /// <summary>The value in force: a launch option, else a value set in this run, else the file's at launch.</summary>
    private JsonNode? Current(string key)
    {
        lock (_lock)
        {
            if (_overrides.TryGetValue(key, out var forced))
            {
                return forced;
            }
            if (_set.TryGetValue(key, out var value))
            {
                return value;
            }
            return _loaded.GetValueOrDefault(key);
        }
    }

    /// <summary>Applies <paramref name="value"/> unless <paramref name="same"/> says the value in force already is
    /// it (compared as the getter reads, so setting a key's default over an absent or wrong-typed value is not a
    /// change).</summary>
    /// <param name="beforeNotify">Runs after a real change, before <see cref="Changed"/>.</param>
    private void Set(string key, JsonNode? value, Func<bool> same, bool notify, Action? beforeNotify = null)
    {
        lock (_lock)
        {
            // Lock is re-entrant: the getter behind same() takes it again on this thread.
            if (same())
            {
                return;
            }
            _overrides.Remove(key);
            _set[key] = value;
            _dirty[key] = value;
            if (!_writerRunning)
            {
                _writerRunning = true;
                _writer = Task.Run(WriteLoop);
            }
        }
        beforeNotify?.Invoke();
        if (notify)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Hands <paramref name="language"/> to <see cref="_applyLanguage"/>; a failure is logged and never stops
    /// the store or the notification.</summary>
    private void ApplyLanguage(AppLanguage language)
    {
        try
        {
            _applyLanguage?.Invoke(language);
        }
#pragma warning disable CA1031 // The choice is still kept and notified; the text stays in the language before.
        catch (Exception error)
#pragma warning restore CA1031
        {
            _warn?.Invoke($"settings: the language could not be applied ({error.GetType().Name}: {error.Message})");
        }
    }

    /// <summary>Waits until every value set so far has been written or refused, then tries the values a write
    /// refused once more (one bounded retry, so a choice made while the file was locked is not lost at exit; a value
    /// still refused goes with the next set). Rethrows a programming error the writer met.</summary>
    public void Flush()
    {
        Task writer;
        lock (_lock)
        {
            writer = _writer;
        }
        writer.Wait();
        lock (_lock)
        {
            if (_writerFault is { } fault)
            {
                _writerFault = null;
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(fault);
            }
        }
        // A set that raced the end of the writer (its own writer may still be starting), and the refused values once.
        WriteOnce(includeRefused: true);
    }

    /// <summary>Flushes. The store keeps working afterwards (a later set is written as before).</summary>
    public void Dispose() => Flush();

    /// <summary>The app's stop path (Quit, and the lifetime's exit): <see cref="Flush"/>, so a choice made just
    /// before is on disk when the process ends (review p4-2 I-3), with its one retry of refused values (review p4-1
    /// M-9, p4-2 M-6). Never throws: a writer's programming error is logged and the values still pending are
    /// written.</summary>
    public void FlushAtExit()
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                Flush();
                break;
            }
#pragma warning disable CA1031 // The app is quitting: log and go on.
            catch (Exception error)
#pragma warning restore CA1031
            {
                _warn?.Invoke($"settings: the writer failed ({error.GetType().Name}: {error.Message})");
            }
        }
    }

    /// <summary>The writer: writes until nothing new was set. A refused write is not retried in a loop.</summary>
    private void WriteLoop()
    {
        while (true)
        {
            try
            {
                WriteOnce();
            }
            catch (Exception error)
            {
                lock (_lock)
                {
                    _writerFault = error;
                    _writerRunning = false;
                }
                return;
            }
            lock (_lock)
            {
                if (_dirty.Count == 0)
                {
                    _writerRunning = false;
                    return;
                }
            }
        }
    }

    /// <summary>One atomic write of the values set since the last one, with any refused before (newer win). Does
    /// nothing when nothing new was set. A refused write keeps its values for the next one.</summary>
    /// <param name="includeRefused">Also write when only refused values are pending (at exit).</param>
    private void WriteOnce(bool includeRefused = false)
    {
        lock (_writeLock)
        {
            Dictionary<string, JsonNode?> changes;
            Dictionary<string, JsonNode?> runValues;
            lock (_lock)
            {
                if (_dirty.Count == 0 && !(includeRefused && _refused.Count > 0))
                {
                    return;
                }
                _quietRetry = _dirty.Count == 0;
                changes = new Dictionary<string, JsonNode?>(_refused, StringComparer.Ordinal);
                foreach (var (key, value) in _dirty)
                {
                    changes[key] = value;
                }
                _dirty.Clear();
                _refused.Clear();
                // What this run uses (never the launch options): written in full only over a damaged file.
                runValues = _loaded.ToDictionary(pair => pair.Key, pair => (JsonNode?)pair.Value, StringComparer.Ordinal);
                foreach (var (key, value) in _set)
                {
                    runValues[key] = value;
                }
            }
            var saved = false;
            try
            {
                saved = _file.TrySet(changes, runValues);
            }
            finally
            {
                _quietRetry = false;
                if (!saved)
                {
                    lock (_lock)
                    {
                        foreach (var (key, value) in changes)
                        {
                            // A newer value set meanwhile is pending in _dirty and wins.
                            if (!_dirty.ContainsKey(key))
                            {
                                _refused[key] = value;
                            }
                        }
                    }
                }
            }
        }
    }
}

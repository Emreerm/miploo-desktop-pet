using System.Text.Json;
using System.Text.Json.Nodes;

namespace Miploo.App.Shell;

/// <summary>The app's settings file, <c>settings.json</c> in the data root (the Mac keeps these in UserDefaults; key
/// names are the Mac's): the file layer under <see cref="SettingsStore"/>, the one writer of the file.</summary>
/// <remarks>
/// <para>Reading is tolerant: a missing, unreadable or damaged file (not JSON, not an object, a repeated key), or a key
/// of the wrong type, reads as the default (and is reported through the warning callback). Keys this version does not
/// know are kept when the file is rewritten.</para>
/// <para>A write never destroys a file it could not read: the file is read again first and the change is merged
/// into what it holds now (so a hand edit made while the app runs is kept). A damaged file is first copied once to
/// <c>settings.json.damaged</c> (an existing backup is not overwritten) and then replaced by a fresh file holding
/// this run's values. When that copy fails (and no earlier backup exists) the damaged file is NOT replaced: the write
/// returns false with one warning, the file stays exactly as it was, and the caller tries again with its next write.
/// A file that cannot be read at all (locked, access denied) is not written either: the read before a write is tried
/// <see cref="ReadAttempts"/> times a few milliseconds apart (a scanner or a sync program holds a file briefly); if it
/// still fails, the write returns false with one warning, and the caller tries again with its next write.</para>
/// <para>Writing is atomic: a temp file in the same folder, flushed, then moved over <c>settings.json</c>; a reader
/// sees the old file or the new one, never half of one. Setters never throw for a file-system failure
/// (<see cref="FileErrors.IsFileSystem"/>: <see cref="IOException"/>, <see cref="UnauthorizedAccessException"/>,
/// <see cref="System.Security.SecurityException"/>, <see cref="NotSupportedException"/>, whichever the OS picks): they
/// return false, report one line through the warning callback, and leave the old file and the in-memory value as they
/// were.</para>
/// <para>Not thread-safe: the only instance is the one inside <see cref="SettingsStore"/>, which serializes its writes;
/// never open a second one on the same file. The data root is claimed by this process (single instance), so no other
/// writer is expected.</para>
/// </remarks>
internal sealed class AppSettings
{
    public const string FileName = "settings.json";

    /// <summary>Mac key: the sample pet Boncuk was installed once; it is never installed again at launch.</summary>
    public const string SamplePetInstalledKey = "samplePetInstalled";

    /// <summary>Mac key: speech bubbles on or off (Settings.swift:27).</summary>
    public const string SpeechBubblesKey = "speechBubbles";

    /// <summary>Where a damaged file is kept before it is replaced (next to it).</summary>
    public const string DamagedSuffix = ".damaged";

    /// <summary>How many times the read before a write is tried when the file cannot be read.</summary>
    internal const int ReadAttempts = 3;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Comments and trailing commas are accepted (a hand edit); a repeated key is damage, at any depth (a
    /// lazily filled <see cref="JsonObject"/> would otherwise throw <see cref="ArgumentException"/> on first use).</summary>
    private static readonly JsonDocumentOptions Lenient = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
        AllowDuplicateProperties = false,
    };

    private readonly string _path;
    private readonly Action<string>? _warn;
    private readonly Action<string, string> _move;
    private readonly Func<string, byte[]> _readBytes;
    private JsonObject _values;

    private AppSettings(string path, Action<string>? warn, Action<string, string>? move, Func<string, byte[]>? read)
    {
        _path = path;
        _warn = warn;
        _move = move ?? ((from, to) => File.Move(from, to, overwrite: true));
        _readBytes = read ?? File.ReadAllBytes;
        var contents = ReadContents();
        switch (contents.State)
        {
            case FileState.Damaged:
                warn?.Invoke($"settings: {FileName} is damaged ({contents.Reason}); using defaults");
                break;
            case FileState.Unreadable:
                warn?.Invoke($"settings: {FileName} could not be read ({contents.Reason}); using defaults");
                break;
        }
        _values = contents.Values;
    }

    private enum FileState
    {
        Missing,
        Read,
        Damaged,
        Unreadable,
    }

    /// <summary>The file as found: its values (empty unless <see cref="FileState.Read"/>) and why it was not used.</summary>
    private sealed record Contents(FileState State, JsonObject Values, string? Reason);

    /// <summary>Path of the settings file.</summary>
    public string FilePath => _path;

    /// <summary>Reads <c>settings.json</c> in <paramref name="dataRoot"/>; never throws for the file's content or
    /// absence. <paramref name="warn"/> hears why a file present was not used, and later why a value was not
    /// saved (one line each).</summary>
    public static AppSettings Load(string dataRoot, Action<string>? warn = null) => Load(dataRoot, warn, move: null);

    /// <param name="move">Tests: replaces the final <c>File.Move(temp, settings.json, overwrite: true)</c>.</param>
    internal static AppSettings Load(string dataRoot, Action<string>? warn, Action<string, string>? move)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataRoot);
        return LoadFile(Path.Combine(dataRoot, FileName), warn, move);
    }

    /// <summary>As <see cref="Load(string, Action{string}?)"/>, for the settings file at <paramref name="filePath"/>
    /// (<see cref="SettingsStore"/>).</summary>
    /// <param name="read">Tests: replaces <c>File.ReadAllBytes</c> (at launch and before every write).</param>
    internal static AppSettings LoadFile(string filePath, Action<string>? warn, Action<string, string>? move,
                                         Func<string, byte[]>? read = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        return new AppSettings(filePath, warn, move, read);
    }

    /// <param name="attempts">How many times an unreadable file is tried, 20 ms then 40 ms apart.</param>
    private Contents ReadContents(int attempts = 1)
    {
        byte[] bytes;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (!File.Exists(_path))
                {
                    return new Contents(FileState.Missing, [], null);
                }
                bytes = _readBytes(_path);
                break;
            }
            catch (Exception error) when (FileErrors.IsFileSystem(error))
            {
                if (attempt >= attempts)
                {
                    return new Contents(FileState.Unreadable, [], $"{error.GetType().Name}: {error.Message}");
                }
                Thread.Sleep(20 << (attempt - 1));
            }
        }
        try
        {
            if (JsonNode.Parse(bytes, documentOptions: Lenient) is JsonObject values)
            {
                // Filled now, inside the try: nothing about the content can throw later from a getter.
                _ = values.Count;
                return new Contents(FileState.Read, values, null);
            }
            return new Contents(FileState.Damaged, [], "not a JSON object");
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            return new Contents(FileState.Damaged, [], error.GetType().Name);
        }
    }

    /// <summary>Whether Boncuk was installed before (default false; a value that is not a boolean reads as
    /// false).</summary>
    public bool SamplePetInstalled => GetBool(SamplePetInstalledKey);

    /// <summary>Stores <see cref="SamplePetInstalled"/>; writes only when the value changes. Returns true when the
    /// value is stored (or already was); false when the file could not be written for any file-system reason, in which
    /// case one warning line is reported and the file and <see cref="SamplePetInstalled"/> are unchanged. Never throws
    /// for a file-system failure.</summary>
    public bool SetSamplePetInstalled(bool value) => SetBool(SamplePetInstalledKey, value);

    /// <summary>Whether pets speak in pixel bubbles: on unless the file says <c>false</c> (Swift
    /// <c>Settings.speechBubbles</c>, Settings.swift:60-67: true when the key is absent). A value that is not a
    /// boolean, or a file that cannot be read, reads as on. Read from memory (the file is read once at
    /// <see cref="Load(string, Action{string}?)"/>), so pets may read it on every tick as the Mac does with its
    /// cache. Deliberate difference: the Mac's <c>bool(forKey:)</c> reads a number 0 or the string "NO" as off; here only
    /// the JSON boolean <c>false</c> is off (Windows writes only booleans).</summary>
    public bool SpeechBubbles =>
        !(_values[SpeechBubblesKey] is JsonValue value && value.TryGetValue<bool>(out var result)) || result;

    /// <summary>The stored JSON boolean of <paramref name="key"/>; null when absent or not a boolean.</summary>
    internal bool? Bool(string key) =>
        _values[key] is JsonValue value && value.TryGetValue<bool>(out var result) ? result : null;

    /// <summary>The stored JSON string of <paramref name="key"/>; null when absent or not a string.</summary>
    internal string? String(string key) =>
        _values[key] is JsonValue value && value.TryGetValue<string>(out var result) ? result : null;

    private bool GetBool(string key) => Bool(key) ?? false;

    private bool SetBool(string key, bool value) =>
        TrySet(new Dictionary<string, JsonNode?>(StringComparer.Ordinal) { [key] = JsonValue.Create(value) });

    /// <summary>Stores every value of <paramref name="changes"/> in one atomic write (a null value removes its key),
    /// merged into the file as it is now (read again first); writes nothing when the file already holds them all.
    /// A damaged file is backed up once and replaced by <paramref name="runValues"/> (this run's values; null: none)
    /// plus the changes. Returns false, with one warning line naming the keys, when the file could not be read again
    /// or written for a file-system reason; the file and the values read here are then unchanged. Never throws for a
    /// file-system failure.</summary>
    internal bool TrySet(IReadOnlyDictionary<string, JsonNode?> changes,
                         IReadOnlyDictionary<string, JsonNode?>? runValues = null)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var keys = string.Join(", ", changes.Keys.Order(StringComparer.Ordinal));
        var contents = ReadContents(ReadAttempts);
        JsonObject updated;
        switch (contents.State)
        {
            case FileState.Unreadable:
                // Never written over unread: the content may be fine. The caller keeps the values and tries again.
                _warn?.Invoke($"settings: {keys} not saved ({FileName} could not be read: {contents.Reason})");
                return false;
            case FileState.Damaged:
                if (!BackUpDamaged(keys))
                {
                    return false;
                }
                updated = [];
                Apply(updated, runValues);
                break;
            default:
                if (changes.All(change => Holds(contents.Values, change.Key, change.Value)))
                {
                    _values = contents.Values;
                    return true;
                }
                updated = contents.Values;
                break;
        }
        Apply(updated, changes);
        try
        {
            Write(updated);
        }
        catch (Exception error) when (FileErrors.IsFileSystem(error))
        {
            _warn?.Invoke($"settings: {keys} not saved ({error.GetType().Name}: {error.Message})");
            return false;
        }
        _values = updated;
        return true;
    }

    private static void Apply(JsonObject target, IReadOnlyDictionary<string, JsonNode?>? values)
    {
        foreach (var (key, value) in values ?? new Dictionary<string, JsonNode?>())
        {
            if (value is null)
            {
                target.Remove(key);
            }
            else
            {
                target[key] = value.DeepClone();
            }
        }
    }

    /// <summary>Keeps the damaged file's bytes once, next to it; an existing backup is kept as it is. False (one
    /// warning) when the copy failed: the damaged file must then not be replaced.</summary>
    private bool BackUpDamaged(string keys)
    {
        var backup = _path + DamagedSuffix;
        try
        {
            if (File.Exists(backup))
            {
                _warn?.Invoke($"settings: {FileName} is damaged; replaced ({FileName}{DamagedSuffix} kept from before)");
                return true;
            }
            File.Copy(_path, backup, overwrite: false);
            _warn?.Invoke($"settings: {FileName} is damaged; kept as {FileName}{DamagedSuffix} and replaced");
            return true;
        }
        catch (Exception error) when (FileErrors.IsFileSystem(error))
        {
            _warn?.Invoke($"settings: {keys} not saved ({FileName} is damaged and could not be kept as {FileName}{DamagedSuffix}: {error.GetType().Name}); the file is left as it is");
            return false;
        }
    }

    private static bool Holds(JsonObject values, string key, JsonNode? value) =>
        value is null ? !values.ContainsKey(key) : values.ContainsKey(key) && JsonNode.DeepEquals(values[key], value);

    private void Write(JsonObject values)
    {
        var folder = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(folder);
        var temp = Path.Combine(folder, $".{FileName}-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(JsonSerializer.SerializeToUtf8Bytes(values, Indented));
                stream.Flush(flushToDisk: true);
            }
            Replace(temp);
        }
        catch
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception error) when (FileErrors.IsFileSystem(error))
            {
                // Left behind as a dot-file; harmless.
            }
            throw;
        }
    }

    /// <summary>Moves the temp file over the settings file, retrying briefly while another program (an indexer, an
    /// antivirus scanner) holds it open on Windows (sharing violation: IOException; delete pending: access denied).
    /// The last failure is rethrown to <see cref="TrySet"/>.</summary>
    private void Replace(string temp)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                _move(temp, _path);
                return;
            }
            catch (Exception error) when (attempt < 5 && (error is IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(20 << attempt);
            }
        }
    }
}

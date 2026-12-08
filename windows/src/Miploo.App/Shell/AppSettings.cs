using System.Text.Json;
using System.Text.Json.Nodes;

namespace Miploo.App.Shell;

/// <summary>The app's settings file, <c>settings.json</c> in the data root (the Mac keeps these in UserDefaults; key
/// names are the Mac's). For now it holds <c>samplePetInstalled</c> and reads <c>speechBubbles</c>.</summary>
/// <remarks>
/// <para>Reading is tolerant: a missing, unreadable or corrupt file, or a key of the wrong type, reads as the default
/// (and is reported through the warning callback). Keys this version does not know are kept when the file is
/// rewritten.</para>
/// <para>Writing is atomic: a temp file in the same folder, flushed, then moved over <c>settings.json</c>; a reader
/// sees the old file or the new one, never half of one. Setters never throw for a file-system failure
/// (<see cref="FileErrors.IsFileSystem"/>: <see cref="IOException"/>, <see cref="UnauthorizedAccessException"/>,
/// <see cref="System.Security.SecurityException"/>, <see cref="NotSupportedException"/>, whichever the OS picks): they
/// return false, report one line through the warning callback, and leave the old file and the in-memory value as they
/// were.</para>
/// <para>Not thread-safe; one instance per process. The data root is claimed by this process (single instance), so
/// no other writer is expected.</para>
/// </remarks>
public sealed class AppSettings
{
    public const string FileName = "settings.json";

    /// <summary>Mac key: the sample pet Boncuk was installed once; it is never installed again at launch.</summary>
    public const string SamplePetInstalledKey = "samplePetInstalled";

    /// <summary>Mac key: speech bubbles on or off (Settings.swift:27).</summary>
    public const string SpeechBubblesKey = "speechBubbles";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Action<string>? _warn;
    private readonly Action<string, string> _move;
    private JsonObject _values;

    private AppSettings(string path, JsonObject values, Action<string>? warn, Action<string, string>? move)
    {
        _path = path;
        _values = values;
        _warn = warn;
        _move = move ?? ((from, to) => File.Move(from, to, overwrite: true));
    }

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
        var path = Path.Combine(dataRoot, FileName);
        return new AppSettings(path, Read(path, warn), warn, move);
    }

    private static JsonObject Read(string path, Action<string>? warn)
    {
        try
        {
            if (!File.Exists(path))
            {
                return [];
            }
            var node = JsonNode.Parse(File.ReadAllBytes(path),
                documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (node is JsonObject values)
            {
                return values;
            }
            warn?.Invoke($"settings: {FileName} is not a JSON object; using defaults");
        }
        catch (Exception error) when (error is JsonException || FileErrors.IsFileSystem(error))
        {
            warn?.Invoke($"settings: {FileName} could not be read ({error.GetType().Name}); using defaults");
        }
        return [];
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

    private bool GetBool(string key) =>
        _values[key] is JsonValue value && value.TryGetValue<bool>(out var result) && result;

    private bool SetBool(string key, bool value)
    {
        if (_values[key] is JsonValue current && current.TryGetValue<bool>(out var stored) && stored == value)
        {
            return true;
        }
        var updated = (JsonObject)_values.DeepClone();
        updated[key] = value;
        try
        {
            Write(updated);
        }
        catch (Exception error) when (FileErrors.IsFileSystem(error))
        {
            _warn?.Invoke($"settings: {key} not saved ({error.GetType().Name}: {error.Message})");
            return false;
        }
        _values = updated;
        return true;
    }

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
    /// The last failure is rethrown to <see cref="SetBool"/>.</summary>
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

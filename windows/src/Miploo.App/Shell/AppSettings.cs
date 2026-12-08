using System.Text.Json;
using System.Text.Json.Nodes;

namespace Miploo.App.Shell;

/// <summary>The app's settings file, <c>settings.json</c> in the data root (the Mac keeps these in UserDefaults; key
/// names are the Mac's). For now it holds one key, <c>samplePetInstalled</c>.</summary>
/// <remarks>
/// <para>Reading is tolerant: a missing, unreadable or corrupt file, or a key of the wrong type, reads as the default
/// (and is reported through the warning callback). Keys this version does not know are kept when the file is
/// rewritten.</para>
/// <para>Writing is atomic: a temp file in the same folder, flushed, then moved over <c>settings.json</c>; a reader
/// sees the old file or the new one, never half of one. A write that fails leaves the old file and throws.</para>
/// <para>Not thread-safe; one instance per process. The data root is claimed by this process (single instance), so
/// no other writer is expected.</para>
/// </remarks>
public sealed class AppSettings
{
    public const string FileName = "settings.json";

    /// <summary>Mac key: the sample pet Boncuk was installed once; it is never installed again at launch.</summary>
    public const string SamplePetInstalledKey = "samplePetInstalled";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly string _path;
    private JsonObject _values;

    private AppSettings(string path, JsonObject values)
    {
        _path = path;
        _values = values;
    }

    /// <summary>Path of the settings file.</summary>
    public string FilePath => _path;

    /// <summary>Reads <c>settings.json</c> in <paramref name="dataRoot"/>; never throws for the file's content or
    /// absence. <paramref name="warn"/> hears why a file present was not used.</summary>
    public static AppSettings Load(string dataRoot, Action<string>? warn = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataRoot);
        var path = Path.Combine(dataRoot, FileName);
        return new AppSettings(path, Read(path, warn));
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
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            warn?.Invoke($"settings: {FileName} could not be read ({error.GetType().Name}); using defaults");
        }
        return [];
    }

    /// <summary>Whether Boncuk was installed before (default false; a value that is not a boolean reads as
    /// false).</summary>
    public bool SamplePetInstalled => GetBool(SamplePetInstalledKey);

    /// <summary>Stores <see cref="SamplePetInstalled"/>; writes only when the value changes.</summary>
    /// <exception cref="IOException">The file could not be written (the stored value is unchanged).</exception>
    /// <exception cref="UnauthorizedAccessException">The same.</exception>
    public void SetSamplePetInstalled(bool value) => SetBool(SamplePetInstalledKey, value);

    private bool GetBool(string key) =>
        _values[key] is JsonValue value && value.TryGetValue<bool>(out var result) && result;

    private void SetBool(string key, bool value)
    {
        if (_values[key] is JsonValue current && current.TryGetValue<bool>(out var stored) && stored == value)
        {
            return;
        }
        var updated = (JsonObject)_values.DeepClone();
        updated[key] = value;
        Write(updated);
        _values = updated;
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
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Left behind as a dot-file; harmless.
            }
            throw;
        }
    }

    /// <summary>Moves the temp file over the settings file, retrying briefly while another program (an indexer, an
    /// antivirus scanner) holds it open on Windows.</summary>
    private void Replace(string temp)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temp, _path, overwrite: true);
                return;
            }
            catch (Exception error) when (attempt < 5 && error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(20 << attempt);
            }
        }
    }
}

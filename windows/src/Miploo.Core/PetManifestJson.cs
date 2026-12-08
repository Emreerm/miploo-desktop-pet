using System.Text.Encodings.Web;
using System.Text.Json;

namespace Miploo.Core;

/// <summary>Reads and writes <c>pet.json</c> with the Swift <c>Codable</c> keys. Reading accepts what the Mac app
/// writes (<c>JSONEncoder</c> pretty printed, <c>"key" : value</c>, whole doubles without a fraction, literal UTF-8)
/// as well as an optional UTF-8 BOM; writing is indented, keys sorted, UTF-8 without BOM, non-ASCII unescaped.</summary>
internal static class PetManifestJson
{
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        // Keeps non-ASCII action keys literal, as Swift writes them. The file is never embedded in HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonDocumentOptions ReaderOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
    };

    /// <summary>Decodes like Swift's <c>JSONDecoder</c>: <c>version</c> and <c>actions</c> are required, and in each
    /// action <c>frameCount</c>, <c>excludedFrames</c>, <c>scale</c> and <c>fps</c>; <c>frameCountHint</c> may be
    /// missing or null. Unknown properties are ignored.</summary>
    /// <exception cref="PetStoreException"><c>CorruptManifest</c> for anything else.</exception>
    internal static PetManifest Decode(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
        if (data.StartsWith(bom))
        {
            data = data[bom.Length..];
        }
        try
        {
            using var document = JsonDocument.Parse(data.ToArray(), ReaderOptions);
            var root = RequireObject(document.RootElement);
            var version = RequireInt(Property(root, "version"));
            var actions = new Dictionary<string, ActionManifest>(StringComparer.Ordinal);
            foreach (var action in RequireObject(Property(root, "actions")).EnumerateObject())
            {
                actions[action.Name] = DecodeAction(RequireObject(action.Value));
            }
            return new PetManifest(version, actions);
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException
                                          or KeyNotFoundException or ArgumentException)
        {
            throw new PetStoreException(PetStoreError.CorruptManifest, error);
        }
    }

    internal static byte[] Encode(PetManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("actions");
            foreach (var (key, entry) in manifest.Actions.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WriteStartObject(key);
                writer.WriteStartArray("excludedFrames");
                foreach (var index in entry.ExcludedFrames)
                {
                    writer.WriteNumberValue(index);
                }
                writer.WriteEndArray();
                writer.WriteNumber("fps", entry.Fps);
                writer.WriteNumber("frameCount", entry.FrameCount);
                if (entry.FrameCountHint is { } hint)
                {
                    writer.WriteNumber("frameCountHint", hint);
                }
                writer.WriteNumber("scale", entry.Scale);
                writer.WriteEndObject();
            }
            writer.WriteEndObject();
            writer.WriteNumber("version", manifest.Version);
            writer.WriteEndObject();
        }
        return buffer.ToArray();
    }

    private static ActionManifest DecodeAction(JsonElement entry)
    {
        var excluded = Property(entry, "excludedFrames");
        if (excluded.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("excludedFrames is not an array");
        }
        var hint = entry.TryGetProperty("frameCountHint", out var hintValue) && hintValue.ValueKind != JsonValueKind.Null
            ? RequireInt(hintValue)
            : (int?)null;
        return new ActionManifest(
            frameCount: RequireInt(Property(entry, "frameCount")),
            excludedFrames: excluded.EnumerateArray().Select(RequireInt).ToArray(),
            scale: RequireDouble(Property(entry, "scale")),
            fps: RequireDouble(Property(entry, "fps")),
            frameCountHint: hint);
    }

    private static JsonElement Property(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value : throw new FormatException($"missing \"{name}\"");

    private static JsonElement RequireObject(JsonElement element) =>
        element.ValueKind == JsonValueKind.Object ? element : throw new FormatException("expected an object");

    private static double RequireDouble(JsonElement element) =>
        element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out var value) && double.IsFinite(value)
            ? value
            : throw new FormatException("expected a finite number"); // 1e400 parses as infinity; Swift rejects it

    /// <summary>An integer, also when written with a zero fraction (<c>6.0</c>). Lenient on purpose: Swift writes
    /// integers without a fraction, but a hand-edited or third-party file may not.</summary>
    private static int RequireInt(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Number)
        {
            throw new FormatException("expected an integer");
        }
        if (element.TryGetInt32(out var exact))
        {
            return exact;
        }
        if (element.TryGetDouble(out var value) && Math.Floor(value) == value && value is >= int.MinValue and <= int.MaxValue)
        {
            return (int)value;
        }
        throw new FormatException("expected an integer");
    }
}

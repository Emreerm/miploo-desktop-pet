using System.Text;
using System.Text.Json;

namespace Miploo.Core;

/// <summary>Reads and writes the library index <c>pets.json</c> with the Swift <c>Codable</c> keys
/// (<c>pets</c> = [{<c>hidden</c>, <c>id</c>, <c>name</c>}], <c>version</c>). Reading accepts what the Mac app writes
/// (<c>JSONEncoder</c> pretty printed: <c>"key" : value</c>, <c>/</c> escaped as <c>\/</c>, literal UTF-8) and an
/// optional UTF-8 BOM; unknown keys are ignored. Writing is indented with <c>\n</c>, keys sorted, UTF-8 without BOM,
/// every non-ASCII character literal (emoji included).</summary>
internal static class PetIndexJson
{
    private static readonly JsonWriterOptions WriterOptions = new() { Indented = true, NewLine = "\n" };

    private static readonly JsonDocumentOptions ReaderOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
    };

    /// <summary>Swift's <c>VersionProbe</c>: the <c>version</c> of a JSON object that has an integer one, whatever
    /// else the file holds; null when there is none (the full decode then decides).</summary>
    internal static int? ProbeVersion(byte[] data)
    {
        try
        {
            using var document = JsonDocument.Parse(WithoutBom(data), ReaderOptions);
            return document.RootElement.ValueKind == JsonValueKind.Object
                   && document.RootElement.TryGetProperty("version", out var version)
                   && TryGetInt(version, out var value)
                ? value
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The records in file order, or null when the file does not decode as an index: <c>version</c> (an
    /// integer) and <c>pets</c> are required, and in each record <c>id</c>, <c>name</c> (strings) and <c>hidden</c>
    /// (a boolean). Ids are not checked here.</summary>
    internal static List<PetRecord>? DecodeRecords(byte[] data)
    {
        try
        {
            using var document = JsonDocument.Parse(WithoutBom(data), ReaderOptions);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("version", out var version) || !TryGetInt(version, out _)
                || !root.TryGetProperty("pets", out var pets) || pets.ValueKind != JsonValueKind.Array)
            {
                return null;
            }
            var records = new List<PetRecord>();
            foreach (var entry in pets.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object
                    || !entry.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String
                    || !entry.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
                    || !entry.TryGetProperty("hidden", out var hidden)
                    || hidden.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    return null;
                }
                records.Add(new PetRecord(id.GetString()!, name.GetString()!, hidden.GetBoolean()));
            }
            return records;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: a string that is not valid UTF-16 (a lone surrogate escape).
            return null;
        }
    }

    internal static byte[] Encode(IReadOnlyList<PetRecord> records, int version)
    {
        ArgumentNullException.ThrowIfNull(records);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("pets");
            foreach (var record in records)
            {
                writer.WriteStartObject();
                writer.WriteBoolean("hidden", record.Hidden);
                writer.WritePropertyName("id");
                writer.WriteRawValue(Quoted(record.Id), skipInputValidation: true);
                writer.WritePropertyName("name");
                writer.WriteRawValue(Quoted(record.Name), skipInputValidation: true);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteNumber("version", version);
            writer.WriteEndObject();
        }
        return buffer.ToArray();
    }

    /// <summary>A JSON string literal that escapes only what JSON requires (the quote, the backslash and the C0
    /// controls), so every other character stays literal. A lone surrogate, which UTF-8 cannot hold, becomes
    /// U+FFFD. The built-in encoders escape emoji and other characters outside the BMP, which this avoids.</summary>
    internal static string Quoted(string text)
    {
        var builder = new StringBuilder(text.Length + 2);
        builder.Append('"');
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            switch (character)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                case '\b':
                    builder.Append("\\b");
                    break;
                case '\f':
                    builder.Append("\\f");
                    break;
                case < ' ':
                    builder.Append("\\u").Append(((int)character).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                    break;
                default:
                    if (char.IsHighSurrogate(character) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
                    {
                        builder.Append(character).Append(text[index + 1]);
                        index++;
                    }
                    else
                    {
                        builder.Append(char.IsSurrogate(character) ? (char)0xFFFD : character);
                    }
                    break;
            }
        }
        return builder.Append('"').ToString();
    }

    private static ReadOnlyMemory<byte> WithoutBom(byte[] data) =>
        data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? data.AsMemory(3) : data;

    /// <summary>An integer, also when written with a zero fraction (<c>1.0</c>), like <c>pet.json</c>'s reader.</summary>
    private static bool TryGetInt(JsonElement element, out int value)
    {
        value = 0;
        if (element.ValueKind != JsonValueKind.Number)
        {
            return false;
        }
        if (element.TryGetInt32(out value))
        {
            return true;
        }
        if (element.TryGetDouble(out var number) && Math.Floor(number) == number && number is >= int.MinValue and <= int.MaxValue)
        {
            value = (int)number;
            return true;
        }
        return false;
    }
}

using System.Text.Json;
using Miploo.App.Bubbles;
using Miploo.Core;

namespace Miploo.App.Tests;

/// <summary>The bubbles rendered on macOS by the Mac app's own code (Fixtures/bubbles/README.md) and their metrics.</summary>
internal static class BubbleFixtures
{
    public static string Directory => Path.Combine(AppContext.BaseDirectory, "Fixtures", "bubbles");

    private static readonly Lazy<JsonDocument> Document = new(() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(Directory, "cases.json"))));

    public static JsonElement Art => Document.Value.RootElement.GetProperty("art");

    public static IEnumerable<JsonElement> Cases => Document.Value.RootElement.GetProperty("cases").EnumerateArray();

    public static JsonElement Case(string name) => Cases.Single(c => c.GetProperty("name").GetString() == name);

    public static RgbaImage Image(string file) => RgbaImage.Load(Path.Combine(Directory, file));

    /// <summary>The Mac font's character set (<c>CTFontCopyCharacterSet</c>), as written by the generator.</summary>
    public static IReadOnlySet<int> MacCharacters() =>
        File.ReadAllLines(Path.Combine(Directory, "charset.txt"))
            .Where(line => line.Length > 0)
            .Select(line => Convert.ToInt32(line, 16))
            .ToHashSet();

    /// <summary>Null when equal; otherwise what differs (size, or the number of differing pixels and the first few).</summary>
    public static string? Difference(RgbaImage expected, RgbaImage actual)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
        {
            return $"size {actual.Width}x{actual.Height}, expected {expected.Width}x{expected.Height}";
        }
        var differing = new List<string>();
        var count = 0;
        for (var y = 0; y < expected.Height; y++)
        {
            for (var x = 0; x < expected.Width; x++)
            {
                if (expected.Pixel(x, y) != actual.Pixel(x, y))
                {
                    count++;
                    if (differing.Count < 8)
                    {
                        differing.Add($"({x},{y}) {actual.Pixel(x, y)} expected {expected.Pixel(x, y)}");
                    }
                }
            }
        }
        return count == 0 ? null : $"{count} pixels differ: {string.Join("; ", differing)}";
    }

    /// <summary>A raster made from the embedded sprite and font, one per caller (the font is not thread-safe and test
    /// classes run in parallel).</summary>
    public static BubbleRaster NewRaster() => BubbleRaster.LoadBundled();
}

using Miploo.App.Bubbles;

namespace Miploo.Core.Tests;

/// <summary>The code points the bundled pixel font (Pixelify Sans) can draw: every scalar its character map
/// gives a glyph for. The Swift tests use <c>CTFontCopyCharacterSet</c> on the same file; the
/// app tests check that both give the same 582 scalars. Shared by every test
/// that checks a visible line against the font (tour, speech, greetings).</summary>
internal static class FontCharacters
{
    private static readonly Lazy<IReadOnlySet<int>> Characters = new(LoadFromFile);

    /// <summary>The font file, linked from <c>Sources/ScreenPet/Resources</c> into the test output.</summary>
    public static string FontPath => Path.Combine(AppContext.BaseDirectory, "Resources", "PixelifySans.ttf");

    public static IReadOnlySet<int> Load() => Characters.Value;

    /// <summary>True when every Unicode scalar of <paramref name="text"/> is in <paramref name="font"/>.</summary>
    public static bool CanDraw(this IReadOnlySet<int> font, string text) =>
        text.EnumerateRunes().All(rune => font.Contains(rune.Value));

    /// <summary>Read with the app's own cmap reader (<c>FontCmap</c>, linked source), the same table the app's
    /// <c>PixelFont.CanDraw</c> uses, so the set is the same on every platform (Skia's DirectWrite backend leaves out
    /// U+0009, U+000A and U+000D).</summary>
    private static IReadOnlySet<int> LoadFromFile()
    {
        if (!File.Exists(FontPath))
        {
            throw new FileNotFoundException("The pixel font is not in the test output.", FontPath);
        }
        var characters = FontCmap.Parse(File.ReadAllBytes(FontPath)).Characters;
        if (characters.Count == 0)
        {
            throw new InvalidDataException($"The font at {FontPath} maps no characters.");
        }
        return characters;
    }
}

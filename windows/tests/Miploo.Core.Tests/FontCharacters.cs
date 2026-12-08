using SkiaSharp;

namespace Miploo.Core.Tests;

/// <summary>The code points the bundled pixel font (Pixelify Sans) can draw: every scalar its character map
/// gives a glyph for. The Swift tests use <c>CTFontCopyCharacterSet</c> on the same file. Shared by every test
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

    private static IReadOnlySet<int> LoadFromFile()
    {
        if (!File.Exists(FontPath))
        {
            throw new FileNotFoundException("The pixel font is not in the test output.", FontPath);
        }
        using var typeface = SKTypeface.FromFile(FontPath)
            ?? throw new InvalidDataException($"SkiaSharp cannot read the font at {FontPath}.");
        using var font = new SKFont(typeface);
        var characters = new HashSet<int>();
        for (var codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (codePoint is >= 0xD800 and <= 0xDFFF)
            {
                continue; // surrogates are not scalars
            }
            if (font.GetGlyph(codePoint) != 0)
            {
                characters.Add(codePoint);
            }
        }
        if (characters.Count == 0)
        {
            throw new InvalidDataException($"The font at {FontPath} maps no characters.");
        }
        return characters;
    }
}

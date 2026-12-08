namespace Miploo.Core.Tests;

/// <summary>Checks the test helper itself, so a font that fails to load cannot make every glyph check pass or
/// fail for the wrong reason.</summary>
public sealed class FontCharactersTests
{
    [Fact]
    public void FontMapsLatinTurkishAndTheEllipsisButNotCjk()
    {
        var font = FontCharacters.Load();
        Assert.True(font.CanDraw("ABCXYZabcxyz0123456789 .,!?"));
        Assert.True(font.CanDraw("çÇğĞıİöÖşŞüÜ…’“”"));
        Assert.False(font.Contains(0x4E00)); // a CJK ideograph
        Assert.False(font.CanDraw("A\U0001F600")); // an emoji outside the font
    }
}

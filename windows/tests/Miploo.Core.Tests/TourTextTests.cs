using System.Globalization;

namespace Miploo.Core.Tests;

public sealed class TourTextTests
{
    private static readonly CultureInfo Turkish = new("tr");

    [Fact]
    public void EveryKeyHasEnglishAndTurkish()
    {
        foreach (var key in Enum.GetValues<L10n.TourKey>())
        {
            var english = L10n.String(key, "en-US");
            var turkish = L10n.String(key, "tr-TR");
            Assert.False(string.IsNullOrEmpty(english), $"{key} has no English string");
            Assert.False(string.IsNullOrEmpty(turkish), $"{key} has no Turkish string");
            Assert.True(english != turkish, $"{key} is not translated");
            Assert.False(english.Contains('%') || turkish.Contains('%') || english.Contains('{') || turkish.Contains('{'),
                $"{key} has a placeholder");
        }
    }

    [Fact]
    public void MenuItemsAndButtonsMatchTheSpec()
    {
        (L10n.TourKey Key, string English, string Turkish)[] expected =
        [
            (L10n.TourKey.ShowTour, "Show Tour", "Tanıtım Turu"),
            (L10n.TourKey.SkipTour, "Skip Tour", "Turu Atla"),
            (L10n.TourKey.CopyPrompt, "Copy Prompt", "Prompt Kopyala"),
            (L10n.TourKey.StepCopy, "Copy the prompt", "Prompt’u kopyala"),
            (L10n.TourKey.StepCopyDetail, "It asks for all eight actions in one image.", "Sekiz hareketin hepsini tek görselde ister."),
            (L10n.TourKey.Copied, "Copied", "Kopyalandı"),
            (L10n.TourKey.ImportImage, "Import…", "İçe Aktar…"),
            (L10n.TourKey.Done, "Done", "Bitir"),
        ];
        foreach (var (key, english, turkish) in expected)
        {
            Assert.Equal(english, L10n.String(key, "en"));
            Assert.Equal(turkish, L10n.String(key, "tr"));
        }
    }

    [Fact]
    public void StepTwoSaysPhotoPasteAndFullSize()
    {
        var english = L10n.String(L10n.TourKey.StepMakeDetail, "en").ToLowerInvariant();
        var stepMake = L10n.String(L10n.TourKey.StepMake, "en").ToLowerInvariant();
        foreach (var word in new[] { "chatgpt", "photo", "paste", "full size" })
        {
            Assert.True(english.Contains(word, StringComparison.Ordinal) || stepMake.Contains(word, StringComparison.Ordinal),
                $"step 2 (English) does not mention {word}");
        }
        var turkish = L10n.String(L10n.TourKey.StepMakeDetail, "tr").ToLower(Turkish);
        foreach (var word in new[] { "fotoğraf", "prompt’u yapıştır", "tam boyut" })
        {
            Assert.True(turkish.Contains(word, StringComparison.Ordinal), $"step 2 (Turkish) does not mention {word}");
        }
    }

    /// <summary>The title and the step numbers are drawn in the bundled pixel font.</summary>
    [Fact]
    public void TitleIsDrawableInThePixelFont()
    {
        var font = FontCharacters.Load();
        foreach (var language in new[] { "en", "tr" })
        {
            var title = L10n.String(L10n.TourKey.CardTitle, language);
            Assert.True(font.CanDraw(title), $"{language} title: {title}");
        }
        Assert.True(font.CanDraw("123"));
    }

    /// <summary>The card says "prompt" like the menu's Prompt Kopyala, with the same apostrophe as the other
    /// strings.</summary>
    [Fact]
    public void TurkishCardUsesTheMenusTermAndApostrophe()
    {
        Assert.Equal("Prompt Kopyala", L10n.String(L10n.TourKey.CopyPrompt, "tr"));
        foreach (var key in Enum.GetValues<L10n.TourKey>())
        {
            var text = L10n.String(key, "tr");
            Assert.False(text.Contains('\''), $"{key} uses a straight apostrophe");
            Assert.False(text.ToLower(Turkish).Contains("istem", StringComparison.Ordinal), $"{key} says istem");
        }
    }

    [Fact]
    public void TurkishLocaleSelectsTurkish()
    {
        Assert.Equal("Tanıtım Turu", L10n.String(L10n.TourKey.ShowTour, "tr-TR"));
        Assert.Equal("Show Tour", L10n.String(L10n.TourKey.ShowTour, "de-DE"));
    }

    /// <summary>Windows only: the tour table keeps the Swift key set.</summary>
    [Fact]
    public void TourKeyCountMatchesTheSwiftTable()
    {
        Assert.Equal(16, Enum.GetValues<L10n.TourKey>().Length);
    }
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace Miploo.Core.Tests;

public sealed partial class L10nTests
{
    private static readonly L10n.Key[] AllKeys = Enum.GetValues<L10n.Key>();

    [Fact]
    public void EveryKeyHasEnglishAndTurkish()
    {
        foreach (var key in AllKeys)
        {
            Assert.False(string.IsNullOrEmpty(L10n.String(key, "en-US")), $"{key} has no English string");
            Assert.False(string.IsNullOrEmpty(L10n.String(key, "tr-TR")), $"{key} has no Turkish string");
        }
    }

    /// <summary>Windows only: the Swift table has 126 keys; the port keeps every one of them and adds one, the name of
    /// the open dialog's file filter (the Mac panel shows no filter name).</summary>
    [Fact]
    public void KeyCountMatchesTheSwiftTable()
    {
        Assert.Equal(127, AllKeys.Length);
        Assert.Equal(AllKeys.Length, AllKeys.Distinct().Count());
    }

    [Fact]
    public void FallAndPettedHaveBothLanguages()
    {
        Assert.Equal("Fall", L10n.String(L10n.Key.ActionFall, "en-US"));
        Assert.Equal("Düşme", L10n.String(L10n.Key.ActionFall, "tr-TR"));
        Assert.Equal("Petted", L10n.String(L10n.Key.ActionPetted, "en-US"));
        Assert.Equal("Sevilme", L10n.String(L10n.Key.ActionPetted, "tr-TR"));
    }

    [Fact]
    public void TurkishLocaleSelectsTurkish()
    {
        Assert.NotEqual(
            L10n.String(L10n.Key.ImportSpriteSheet, "tr-TR"),
            L10n.String(L10n.Key.ImportSpriteSheet, "en-US"));
    }

    /// <summary>Swift compares the sorted <c>%d</c>/<c>%@</c> lists; the port compares the sorted <c>{n}</c>
    /// lists, and also checks that no printf placeholder and no stray brace is left in either language.</summary>
    [Fact]
    public void FormatStringsHaveSamePlaceholdersInBothLanguages()
    {
        foreach (var key in AllKeys)
        {
            var english = L10n.String(key, "en-US");
            var turkish = L10n.String(key, "tr-TR");
            Assert.True(Placeholders(english).SequenceEqual(Placeholders(turkish)), $"{key} placeholders differ");
            foreach (var text in new[] { english, turkish })
            {
                Assert.False(PrintfPlaceholder().IsMatch(text), $"{key} keeps a printf placeholder: {text}");
                var withoutPlaceholders = FormatPlaceholder().Replace(text, "");
                Assert.False(withoutPlaceholders.Contains('{') || withoutPlaceholders.Contains('}'),
                    $"{key} has a brace that is not a placeholder: {text}");
            }
        }
    }

    [Fact]
    public void GridImportStringsInBothLanguages()
    {
        Assert.Equal("All Actions (One Image)", L10n.String(L10n.Key.CopyPromptGrid, "en-US"));
        Assert.Equal("Tüm Hareketler (Tek Görsel)", L10n.String(L10n.Key.CopyPromptGrid, "tr-TR"));
        Assert.StartsWith("Found 7 rows. A sheet with all actions has 8 rows; a single-action sheet has 1.",
            L10n.Format(L10n.Key.ImportErrorRowCount, "en-US", 7, 8), StringComparison.Ordinal);
        Assert.StartsWith("7 satır bulundu. Tüm hareketleri içeren bir sayfada 8 satır",
            L10n.Format(L10n.Key.ImportErrorRowCount, "tr-TR", 7, 8), StringComparison.Ordinal);
        Assert.Equal("Satır 1 / 8", L10n.Format(L10n.Key.ImportGridRowPosition, "tr-TR", 1, 8));
        L10n.Key[] gridKeys =
        [
            L10n.Key.ImportGridFoundRows, L10n.Key.ImportGridRowPosition, L10n.Key.ImportGridEqualSplitHint,
            L10n.Key.ImportGridRowFailed, L10n.Key.ImportGridRowSkippedHint, L10n.Key.ImportStepReview,
            L10n.Key.ImportGridReviewHint, L10n.Key.ImportGridKept, L10n.Key.ImportGridWontSave,
            L10n.Key.ImportGridSaved, L10n.Key.ImportGridSkipped, L10n.Key.ImportGridReasonNoBackground,
            L10n.Key.ImportGridReasonNoFrames, L10n.Key.ImportGridReasonUnreadable,
            L10n.Key.ImportGridReasonTooFew, L10n.Key.ImportGridReasonSaveFailed, L10n.Key.ImportGridKeptFromBefore,
        ];
        foreach (var key in gridKeys)
        {
            Assert.True(L10n.String(key, "en-US") != L10n.String(key, "tr-TR"), key.ToString());
        }
    }

    [Fact]
    public void OneImageControlInBothLanguages()
    {
        Assert.Equal("Every action in one image", L10n.String(L10n.Key.ImportOneImageTitle, "en-US"));
        Assert.Equal("Tek görselde tüm hareketler", L10n.String(L10n.Key.ImportOneImageTitle, "tr-TR"));
        Assert.Equal("One ChatGPT image with all eight actions, one per row.",
            L10n.String(L10n.Key.ImportOneImageDetail, "en-US"));
        Assert.Equal("Sekiz hareketin hepsi tek bir ChatGPT görselinde, her satırda bir hareket.",
            L10n.String(L10n.Key.ImportOneImageDetail, "tr-TR"));
        Assert.Equal("Import All Actions…", L10n.String(L10n.Key.ImportOneImageButton, "en-US"));
        Assert.Equal("Tüm Hareketleri İçe Aktar…", L10n.String(L10n.Key.ImportOneImageButton, "tr-TR"));
        // The control uses the empty state's wording for the one-image sheet.
        Assert.Contains("every action in one image", L10n.String(L10n.Key.ImportDropSubtitle, "en-US"),
            StringComparison.Ordinal);
        Assert.Contains("tek görselde tüm hareketler", L10n.String(L10n.Key.ImportDropSubtitle, "tr-TR"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void KeptFromBeforeInBothLanguages()
    {
        Assert.Equal("Kept from before: Sleep", L10n.Format(L10n.Key.ImportGridKeptFromBefore, "en-US", "Sleep"));
        Assert.Equal("Önceden kalan: Uyku", L10n.Format(L10n.Key.ImportGridKeptFromBefore, "tr-TR", "Uyku"));
    }

    [Fact]
    public void MismatchNoticeShowsBothCounts()
    {
        Assert.Equal("8 found, 6 expected", L10n.Format(L10n.Key.ImportMismatch, "en-US", 8, 6));
        Assert.Equal("8 bulundu, 6 bekleniyordu", L10n.Format(L10n.Key.ImportMismatch, "tr-TR", 8, 6));
    }

    [Fact]
    public void NoBackgroundErrorNamesMagentaAndTransparent()
    {
        var english = L10n.String(L10n.Key.ImportErrorNoBackground, "en-US");
        Assert.Contains("magenta", english, StringComparison.Ordinal);
        Assert.Contains("transparent", english, StringComparison.Ordinal);
        var turkish = L10n.String(L10n.Key.ImportErrorNoBackground, "tr-TR");
        Assert.Contains("macenta", turkish, StringComparison.Ordinal);
        Assert.Contains("saydam", turkish, StringComparison.Ordinal);
    }

    /// <summary>Windows wording: the login item is "Windows ile Başlat" (Mac: "Girişte Başlat").</summary>
    [Fact]
    public void TurkishUsesPetLoanword()
    {
        Assert.Equal("Pet Boyutu", L10n.String(L10n.Key.PetSize, "tr-TR"));
        Assert.Equal("Peti Gizle", L10n.String(L10n.Key.HidePet, "tr-TR"));
        Assert.Equal("Peti Göster", L10n.String(L10n.Key.ShowPet, "tr-TR"));
        Assert.Equal("Windows ile Başlat", L10n.String(L10n.Key.LaunchAtLogin, "tr-TR"));
        foreach (var key in AllKeys)
        {
            Assert.DoesNotContain("hayvan", L10n.String(key, "tr-TR").ToLowerInvariant(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SpeechBubblesMenuStringInBothLanguages()
    {
        Assert.Equal("Speech Bubbles", L10n.String(L10n.Key.SpeechBubbles, "en-US"));
        Assert.Equal("Konuşma Balonları", L10n.String(L10n.Key.SpeechBubbles, "tr-TR"));
    }

    [Fact]
    public void MultiPetMenuStringsInBothLanguages()
    {
        Assert.Equal("Pets", L10n.String(L10n.Key.MenuPets, "en-US"));
        Assert.Equal("Petler", L10n.String(L10n.Key.MenuPets, "tr-TR"));
        Assert.Equal("Hide All Pets", L10n.String(L10n.Key.HideAllPets, "en-US"));
        Assert.Equal("Tüm Petleri Gizle", L10n.String(L10n.Key.HideAllPets, "tr-TR"));
        Assert.Equal("Show All Pets", L10n.String(L10n.Key.ShowAllPets, "en-US"));
        Assert.Equal("Tüm Petleri Göster", L10n.String(L10n.Key.ShowAllPets, "tr-TR"));
        Assert.Equal("Can’t read the pet list", L10n.String(L10n.Key.PetLibraryUnreadable, "en-US"));
        Assert.Equal("Pet listesi okunamıyor", L10n.String(L10n.Key.PetLibraryUnreadable, "tr-TR"));
        foreach (var key in new[] { L10n.Key.MenuPets, L10n.Key.HideAllPets, L10n.Key.ShowAllPets, L10n.Key.PetLibraryUnreadable })
        {
            var text = L10n.String(key, "en-US");
            Assert.False(text.Contains('%') || text.Contains('{'), $"{key} must not be a format");
        }
    }

    [Fact]
    public void PetStripStringsInBothLanguages()
    {
        Assert.Equal("New Pet", L10n.String(L10n.Key.PetNew, "en-US"));
        Assert.Equal("Yeni Pet", L10n.String(L10n.Key.PetNew, "tr-TR"));
        Assert.Equal("Rename", L10n.String(L10n.Key.PetRename, "en-US"));
        Assert.Equal("Yeniden Adlandır", L10n.String(L10n.Key.PetRename, "tr-TR"));
        Assert.Equal("Delete Pet…", L10n.String(L10n.Key.PetDelete, "en-US"));
        Assert.Equal("Peti Sil…", L10n.String(L10n.Key.PetDelete, "tr-TR"));
        Assert.Equal("You can have up to 5 pets. Delete one to add another.",
            L10n.Format(L10n.Key.PetNewLimit, "en-US", 5));
        Assert.Equal("En fazla 5 pet olabilir. Yenisini eklemek için birini silin.",
            L10n.Format(L10n.Key.PetNewLimit, "tr-TR", 5));
        // Followed by the pet's name, which is truncated on its own so the words stay readable.
        Assert.Equal("Saves to", L10n.String(L10n.Key.ImportSaveTarget, "en-US"));
        Assert.Equal("Kaydedilecek pet:", L10n.String(L10n.Key.ImportSaveTarget, "tr-TR"));
        // Name problems each have their own message.
        L10n.Key[] nameKeys = [L10n.Key.PetNameEmpty, L10n.Key.PetNameTooLong, L10n.Key.PetNameDuplicate];
        Assert.Equal(3, nameKeys.Select(key => L10n.String(key, "en-US")).Distinct().Count());
        Assert.Equal(3, nameKeys.Select(key => L10n.String(key, "tr-TR")).Distinct().Count());
    }

    /// <summary>Windows wording: the pet goes to the Recycle Bin (Mac: Trash / Çöp Sepeti).</summary>
    [Fact]
    public void DeleteConfirmationNamesThePetAndTheTrash()
    {
        Assert.Equal("Delete “Şirin”?", L10n.Format(L10n.Key.PetDeleteTitle, "en-US", "Şirin"));
        Assert.Equal("“Şirin” silinsin mi?", L10n.Format(L10n.Key.PetDeleteTitle, "tr-TR", "Şirin"));
        Assert.Contains("Recycle Bin", L10n.String(L10n.Key.PetDeleteDetail, "en-US"), StringComparison.Ordinal);
        Assert.Contains("put", L10n.String(L10n.Key.PetDeleteDetail, "en-US"), StringComparison.Ordinal);
        Assert.Contains("Geri Dönüşüm Kutusu", L10n.String(L10n.Key.PetDeleteDetail, "tr-TR"), StringComparison.Ordinal);
        Assert.Contains("geri", L10n.String(L10n.Key.PetDeleteDetail, "tr-TR"), StringComparison.Ordinal);
        Assert.Contains("Rex", L10n.Format(L10n.Key.PetDeleteFailed, "en-US", "Rex"), StringComparison.Ordinal);
    }

    [Fact]
    public void DiscardConfirmationSaysWhatIsLost()
    {
        Assert.Equal("Discard Changes", L10n.String(L10n.Key.DiscardConfirm, "en-US"));
        Assert.Equal("Vazgeç", L10n.String(L10n.Key.DiscardCancel, "tr-TR"));
        Assert.Contains("sprite sheet", L10n.Format(L10n.Key.DiscardImageDetail, "en-US", "Rex"), StringComparison.Ordinal);
        Assert.Contains("frames", L10n.Format(L10n.Key.DiscardMarksDetail, "en-US", "Rex"), StringComparison.Ordinal);
        Assert.Contains("kare", L10n.Format(L10n.Key.DiscardMarksDetail, "tr-TR", "Rex"), StringComparison.Ordinal);
    }

    [Fact]
    public void PetStripKeysDifferBetweenLanguages()
    {
        L10n.Key[] keys =
        [
            L10n.Key.PetNew, L10n.Key.PetNewLimit, L10n.Key.PetRename, L10n.Key.PetNameField, L10n.Key.PetDelete,
            L10n.Key.PetDeleteTitle, L10n.Key.PetDeleteDetail, L10n.Key.PetDeleteConfirm, L10n.Key.PetDeleteFailed,
            L10n.Key.PetHidden, L10n.Key.PetHiddenHelp, L10n.Key.PetRenameCancel, L10n.Key.PetsEmpty,
            L10n.Key.DiscardScaleDetail, L10n.Key.PetNoWalkHelp, L10n.Key.PetNameEmpty, L10n.Key.PetNameTooLong,
            L10n.Key.PetNameDuplicate, L10n.Key.PetAddFailed, L10n.Key.PetRenameFailed, L10n.Key.PetRemovedElsewhere,
            L10n.Key.PetRemovedChangesDropped, L10n.Key.PetLibraryNewer, L10n.Key.PetLibraryLocked,
            L10n.Key.PetLibraryPaused, L10n.Key.ImportSaveTarget, L10n.Key.ImportPetGone, L10n.Key.DiscardTitle,
            L10n.Key.DiscardImageDetail, L10n.Key.DiscardMarksDetail, L10n.Key.DiscardConfirm, L10n.Key.DiscardCancel,
        ];
        foreach (var key in keys)
        {
            Assert.True(L10n.String(key, "en-US") != L10n.String(key, "tr-TR"), key.ToString());
        }
    }

    [Fact]
    public void UnknownLanguageFallsBackToEnglish()
    {
        foreach (var key in AllKeys)
        {
            Assert.Equal(L10n.String(key, "en-US"), L10n.String(key, "de-DE"));
        }
    }

    [Fact]
    public void HiddenSaveBusyAndNameCharacterStringsInBothLanguages()
    {
        Assert.Equal("Saved. “Kedi” is hidden; show it from the menu.",
            L10n.Format(L10n.Key.ImportSavedHidden, "en-US", "Kedi"));
        Assert.Equal("Kaydedildi. “Kedi” gizli; menüden gösterebilirsiniz.",
            L10n.Format(L10n.Key.ImportSavedHidden, "tr-TR", "Kedi"));
        Assert.Equal("“Kedi” is hidden; show it from the menu.", L10n.Format(L10n.Key.ImportPetHidden, "en-US", "Kedi"));
        Assert.Equal("“Kedi” gizli; menüden gösterebilirsiniz.", L10n.Format(L10n.Key.ImportPetHidden, "tr-TR", "Kedi"));
        Assert.Equal("The pet list is busy, so nothing was saved. Try again.",
            L10n.String(L10n.Key.ImportLibraryBusy, "en-US"));
        Assert.Equal("Pet listesi meşgul, bu yüzden hiçbir şey kaydedilmedi. Yeniden deneyin.",
            L10n.String(L10n.Key.ImportLibraryBusy, "tr-TR"));
        foreach (var key in new[] { L10n.Key.ImportSavedHidden, L10n.Key.ImportPetHidden, L10n.Key.ImportLibraryBusy, L10n.Key.PetNameInvalidCharacters })
        {
            Assert.True(L10n.String(key, "en-US") != L10n.String(key, "tr-TR"), key.ToString());
        }
    }

    // Windows only

    /// <summary>The three Windows wordings: Recycle Bin instead of Trash, no Option-key hint (the tray menu lists
    /// the full prompts), and "Start with Windows" for the login item. No Mac-only word is left.</summary>
    [Fact]
    public void WindowsWordingReplacesMacTerms()
    {
        Assert.Equal("Move to Recycle Bin", L10n.String(L10n.Key.PetDeleteConfirm, "en-US"));
        Assert.Equal("Geri Dönüşüm Kutusu’na Taşı", L10n.String(L10n.Key.PetDeleteConfirm, "tr-TR"));
        Assert.Equal("“Rex” couldn’t be moved to the Recycle Bin. Nothing was deleted.",
            L10n.Format(L10n.Key.PetDeleteFailed, "en-US", "Rex"));
        Assert.Equal("“Rex” Geri Dönüşüm Kutusu’na taşınamadı. Hiçbir şey silinmedi.",
            L10n.Format(L10n.Key.PetDeleteFailed, "tr-TR", "Rex"));
        Assert.Equal("Full prompts are listed below", L10n.String(L10n.Key.CopyPromptHint, "en-US"));
        Assert.Equal("Tam prompt’lar aşağıda listelenir", L10n.String(L10n.Key.CopyPromptHint, "tr-TR"));
        Assert.Equal("Start with Windows", L10n.String(L10n.Key.LaunchAtLogin, "en-US"));
        string[] macTerms = ["Trash", "Option", "Login", "Çöp", "Girişte", "macOS", "Finder", "Dock"];
        foreach (var key in AllKeys)
        {
            foreach (var language in new[] { "en-US", "tr-TR" })
            {
                var text = L10n.String(key, language);
                foreach (var term in macTerms)
                {
                    Assert.False(text.Contains(term, StringComparison.Ordinal), $"{key} in {language}: {text}");
                }
            }
        }
    }

    /// <summary>Windows only: the open dialog's filter is named in words, without the patterns (Windows lists them
    /// itself after the name).</summary>
    [Fact]
    public void ImageFileFilterHasAPlainName()
    {
        Assert.Equal("Images", L10n.String(L10n.Key.ImportFileFilterName, "en-US"));
        Assert.Equal("Görseller", L10n.String(L10n.Key.ImportFileFilterName, "tr-TR"));
        foreach (var language in new[] { "en-US", "tr-TR" })
        {
            Assert.DoesNotContain("*", L10n.String(L10n.Key.ImportFileFilterName, language), StringComparison.Ordinal);
        }
    }

    /// <summary><c>Format</c> uses the invariant culture whatever the process culture is.</summary>
    [Fact]
    public void FormatIgnoresTheProcessCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.Equal("1234 found, 6 expected", L10n.Format(L10n.Key.ImportMismatch, "en-US", 1234, 6));
            Assert.Equal("Saved: 1.5", L10n.Format(L10n.Key.ImportGridSaved, "en-US", 1.5));
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("Saved: 1.5", L10n.Format(L10n.Key.ImportGridSaved, "en-US", 1.5));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    /// <summary>The Turkish dotless-i trap: the language rule must not depend on the process culture.</summary>
    [Theory]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    public void IsTurkishIsTheSameUnderEveryProcessCulture(string cultureName)
    {
        var saved = CultureInfo.CurrentCulture;
        var savedUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);
            CultureInfo.CurrentUICulture = new CultureInfo(cultureName);
            Assert.True(L10n.IsTurkish("tr"));
            Assert.True(L10n.IsTurkish("tr-TR"));
            Assert.True(L10n.IsTurkish("TR-tr"));
            Assert.True(L10n.IsTurkish("Tr"));
            Assert.True(L10n.IsTurkish("tr_TR"));
            Assert.False(L10n.IsTurkish("en-US"));
            Assert.False(L10n.IsTurkish("de-DE"));
            Assert.False(L10n.IsTurkish("it-IT"));
            Assert.False(L10n.IsTurkish("TIR"));
            Assert.False(L10n.IsTurkish(""));
            Assert.Equal("Konuşma Balonları", L10n.String(L10n.Key.SpeechBubbles, "TR"));
            Assert.Equal("Speech Bubbles", L10n.String(L10n.Key.SpeechBubbles, "IT"));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
            CultureInfo.CurrentUICulture = savedUi;
        }
    }

    private static List<string> Placeholders(string text) =>
        FormatPlaceholder().Matches(text).Select(match => match.Value).Order(StringComparer.Ordinal).ToList();

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex FormatPlaceholder();

    [GeneratedRegex(@"%(\d\$)?[@dlf]+")]
    private static partial Regex PrintfPlaceholder();
}

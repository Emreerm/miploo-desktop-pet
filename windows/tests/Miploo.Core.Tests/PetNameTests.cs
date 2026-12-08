namespace Miploo.Core.Tests;

/// <summary>Swift <c>PetNameTests</c>. Every test runs under a Turkish and an English process culture: the name
/// rules must not depend on it.</summary>
[Collection(ProcessLanguageCollection.Name)]
public sealed class PetNameTests
{
    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void NormalizedTrimsWhitespaceAndNewlines(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal("Kedi", PetName.Normalized("  Kedi \n"));
    }

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void EmptyNameIsAProblem(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal(PetNameProblem.Empty, PetName.Problem("", []));
        Assert.Equal(PetNameProblem.Empty, PetName.Problem("   \n", []));
    }

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void NameLongerThanMaximumIsTooLong(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal(30, PetName.MaxLength);
        Assert.Equal(PetNameProblem.TooLong(30), PetName.Problem(new string('a', 31), []));
        Assert.Null(PetName.Problem(new string('a', 30), []));
    }

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void DuplicateIgnoresCase(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal(PetNameProblem.Duplicate, PetName.Problem("kedi", ["Kedi"]));
        Assert.Equal(PetNameProblem.Duplicate, PetName.Problem(" KEDI ", ["Kedi"]));
        Assert.Null(PetName.Problem("Köpek", ["Kedi"]));
    }

    /// <summary>Turkish dotted and dotless I: a name matches under root or Turkish case folding.</summary>
    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void TurkishCaseVariantsAreTheSameName(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.True(PetName.Same("kedi", "KEDİ"));
        Assert.True(PetName.Same("kedi", "KEDI"));
        Assert.True(PetName.Same("ışık", "IŞIK"));
        Assert.True(PetName.Same("isik", "ISIK"));
        Assert.Equal(PetNameProblem.Duplicate, PetName.Problem("KEDİ", ["kedi"]));
        Assert.Equal(PetNameProblem.Duplicate, PetName.Problem("ışık", ["IŞIK"]));
    }

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void ComposedAndDecomposedFormsAreTheSameName(string culture)
    {
        using var scope = new CultureScope(culture);
        const string composed = "Kaş";
        const string decomposed = "Kas\u0327";
        Assert.True(PetName.Same(composed, decomposed));
        Assert.Equal(PetNameProblem.Duplicate, PetName.Problem(decomposed, [composed]));
    }

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void DifferentNamesStayDifferent(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.False(PetName.Same("Kedi", "Köpek"));
        Assert.False(PetName.Same("Kaş", "Kas"));
        Assert.Null(PetName.Problem("Kas", ["Kaş"]));
    }

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void FirstFreeSkipsTakenNamesIgnoringCase(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal("Pet 2", PetName.FirstFree(["Pet 1", "pet 3"]));
        Assert.Equal("Pet 1", PetName.FirstFree([]));
        Assert.Equal("Pet 3", PetName.FirstFree(["PET 1", "Pet 2"]));
    }

    // Characters

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void NormalizedCollapsesRunsOfWhitespaceIntoOneSpace(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal("Ke di", PetName.Normalized("Ke\ndi"));
        Assert.Equal("Kedi Şans", PetName.Normalized(" Kedi \t\t  Şans "));
    }

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void ControlAndBidiCharactersAreRejected(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal(PetNameProblem.InvalidCharacters, PetName.Problem("Ke\u0000di", []));
        Assert.Equal(PetNameProblem.InvalidCharacters, PetName.Problem("Ke\u007Fdi", []));
        Assert.Equal(PetNameProblem.InvalidCharacters, PetName.Problem("\u202EKedi", []));
        Assert.Equal(PetNameProblem.InvalidCharacters, PetName.Problem("Ke\u200Fdi", []));
        Assert.Equal(PetNameProblem.InvalidCharacters, PetName.Problem("Ke\u2066di\u2069", []));
        Assert.Null(PetName.Problem("Ke\ndi", [])); // a newline becomes a space
        Assert.Null(PetName.Problem("Kedi'm Şans", []));
    }

    // Matching

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void ExactNameWinsOverCaseFoldedMatches(string culture)
    {
        using var scope = new CultureScope(culture);
        string[] names = ["isik", "ısık"];
        Assert.Equal(PetNameMatch.One(0), PetName.Match("isik", names));
        Assert.Equal(PetNameMatch.One(1), PetName.Match(" ısık ", names));
        Assert.Equal(PetNameMatch.Ambiguous([0, 1]), PetName.Match("ISIK", names));
        Assert.Equal(PetNameMatch.None, PetName.Match("Kedi", names));
    }

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void CaseFoldedMatchFindsTheOnlyCandidate(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal(PetNameMatch.One(1), PetName.Match("kedi", ["Tom", "KEDİ"]));
        Assert.Equal(PetNameMatch.One(0), PetName.Match("Kas\u0327", ["Kaş"])); // canonical equivalents match exactly
    }

    // Port-only: the details Swift gets from Foundation

    /// <summary>Swift's <c>count</c> is grapheme clusters: a letter with a combining mark, a family emoji and a flag
    /// count as one character each.</summary>
    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void LengthCountsGraphemesNotUtf16Units(string culture)
    {
        using var scope = new CultureScope(culture);
        var family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";
        Assert.Null(PetName.Problem(string.Concat(Enumerable.Repeat(family, 30)), []));
        Assert.Equal(PetNameProblem.TooLong(30), PetName.Problem(string.Concat(Enumerable.Repeat(family, 31)), []));
        Assert.Null(PetName.Problem(string.Concat(Enumerable.Repeat("e\u0301", 30)), []));
        Assert.Null(PetName.Problem(string.Concat(Enumerable.Repeat("\U0001F1F9\U0001F1F7", 30)), []));
        Assert.Equal(PetNameProblem.TooLong(30),
                     PetName.Problem(string.Concat(Enumerable.Repeat("\U0001F1F9\U0001F1F7", 31)), []));
    }

    /// <summary>Foundation's <c>whitespacesAndNewlines</c> is Unicode White_Space: no-break space, NEL, the line and
    /// paragraph separators and the ideographic space all become one space; so does a zero-width space, which
    /// Foundation's set also holds (fix round 1 of Task 9; this test said the opposite before).</summary>
    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void EveryUnicodeWhiteSpaceBecomesOneSpace(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal("Ke di", PetName.Normalized("\u00A0Ke\u0085\u2028\u2029\u3000\u1680\u202F\u205Fdi\u000B\u000C\r"));
        Assert.Equal("Ke di", PetName.Normalized("Ke\u200Bdi"));
        Assert.Null(PetName.Problem("Ke\u0085di", [])); // NEL is a C1 control, but whitespace first becomes a space
    }

    /// <summary>The whole C1 range is refused, and the bidi marks Swift lists; other format characters are allowed.</summary>
    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void EveryForbiddenCharacterIsRefusedAndNothingElse(string culture)
    {
        using var scope = new CultureScope(culture);
        int[] forbidden = [0x01, 0x1F, 0x80, 0x9F, 0x061C, 0x200E, 0x202A, 0x202B, 0x202C, 0x202D, 0x2066, 0x2067, 0x2068];
        foreach (var value in forbidden)
        {
            Assert.Equal(PetNameProblem.InvalidCharacters, PetName.Problem($"Ke{(char)value}di", []));
        }
        int[] allowed = [0x200B, 0x200C, 0x200D, 0x2060, 0x206A, 0x00AD, 0xFEFF];
        foreach (var value in allowed)
        {
            Assert.Null(PetName.Problem($"Ke{(char)value}di", []));
        }
    }

    /// <summary>A stored name is NFC, so it compares the same on every platform and is written once per letter.</summary>
    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void NormalizedNamesAreComposed(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal("Kaş", PetName.Normalized(" Kas\u0327 "));
    }

    /// <summary>Case folding is per letter under both foldings, never the process culture: the Turkish dotless i
    /// does not equal a plain I under English folding alone, yet "KEDİ" still matches under Turkish folding.</summary>
    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void FoldingDoesNotFollowTheProcessCulture(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.False(PetName.Same("ı", "i"));
        Assert.False(PetName.Same("İ", "ı"));
        Assert.True(PetName.Same("I", "ı"));
        Assert.True(PetName.Same("I", "i"));
        Assert.True(PetName.Same("İ", "i"));
        Assert.Equal(PetNameMatch.Ambiguous([0, 1]), PetName.Match("I", ["i", "ı"]));
    }

    /// <summary>A name is never a path: Windows file-name characters and device names are ordinary names.</summary>
    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void WindowsFileNameCharactersAreAllowedInNames(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Null(PetName.Problem("a/b:c*?\"<>|", []));
        Assert.Null(PetName.Problem("CON", []));
        Assert.Null(PetName.Problem("..", []));
        Assert.Null(PetName.Problem("name.", []));
    }

    [Fact]
    public void ProblemsAndMatchesCompareByValue()
    {
        Assert.Equal(PetNameProblem.TooLong(30), PetNameProblem.TooLong(30));
        Assert.NotEqual(PetNameProblem.TooLong(30), PetNameProblem.TooLong(29));
        Assert.NotEqual(PetNameProblem.Empty, PetNameProblem.Duplicate);
        Assert.Equal(PetNameMatch.Ambiguous([0, 2]), PetNameMatch.Ambiguous([0, 2]));
        Assert.NotEqual(PetNameMatch.Ambiguous([0, 2]), PetNameMatch.Ambiguous([2, 0]));
        Assert.Equal(PetNameMatch.Ambiguous([0, 2]).GetHashCode(), PetNameMatch.Ambiguous([0, 2]).GetHashCode());
        Assert.NotEqual(PetNameMatch.One(0), PetNameMatch.None);
    }
}

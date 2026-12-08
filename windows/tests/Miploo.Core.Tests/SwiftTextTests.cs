namespace Miploo.Core.Tests;

/// <summary>Fix round 1, I2: Foundation's <c>whitespacesAndNewlines</c> includes U+200B ZERO WIDTH SPACE and
/// <see cref="char.IsWhiteSpace(char)"/> does not. Every expected value below was printed by <c>swiftc</c> running the
/// unmodified Swift <c>PetName</c> (and <c>GreetingExchange</c>/<c>TourLines</c>, whose trimming is the same call).
/// The name rules run under a Turkish and an English process culture.</summary>
[Collection(ProcessLanguageCollection.Name)]
public sealed class SwiftTextTests
{
    /// <summary>The 26 scalars of Foundation's set, probed with <c>swiftc</c> over every scalar.</summary>
    private static readonly int[] FoundationWhitespaceAndNewlines =
    [
        0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x20, 0x85, 0xA0, 0x1680,
        0x2000, 0x2001, 0x2002, 0x2003, 0x2004, 0x2005, 0x2006, 0x2007, 0x2008, 0x2009, 0x200A, 0x200B,
        0x2028, 0x2029, 0x202F, 0x205F, 0x3000,
    ];

    [Fact]
    public void IsWhitespaceOrNewlineIsFoundationsSet()
    {
        var expected = FoundationWhitespaceAndNewlines.ToHashSet();
        for (var c = 0; c <= 0xFFFF; c++)
        {
            Assert.True(expected.Contains(c) == SwiftText.IsWhitespaceOrNewline((char)c), $"U+{c:X4}");
        }
    }

    [Fact]
    public void TrimRemovesOnlyTheEnds()
    {
        Assert.Equal("Bo \u200B Bo", SwiftText.TrimWhitespaceAndNewlines("\u200B\t Bo \u200B Bo\u3000\u200B\n"));
        Assert.Equal("", SwiftText.TrimWhitespaceAndNewlines("\u200B \u200B"));
        Assert.Equal("Bo\uFEFF", SwiftText.TrimWhitespaceAndNewlines("Bo\uFEFF")); // a BOM is not whitespace
    }

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void ANameOfOnlyZeroWidthSpacesIsEmpty(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal(PetNameProblem.Empty, PetName.Problem("\u200B", []));
        Assert.Equal(PetNameProblem.Empty, PetName.Problem(" \u200B\t", []));
        Assert.Equal("", PetName.Normalized("\u200B\u200B"));
    }

    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void AZeroWidthSpaceAtAnEndDoesNotMakeANewName(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal("Kira", PetName.Normalized("Kira\u200B"));
        Assert.Equal(PetNameProblem.Duplicate, PetName.Problem("Kira\u200B", ["Kira"]));
        Assert.Equal(PetNameProblem.Duplicate, PetName.Problem("\u200BKIRA", ["kira"]));
        Assert.True(PetName.Same("Kira\u200B", "kira"));
    }

    /// <summary>Swift splits on the same set (<c>components(separatedBy: .whitespacesAndNewlines)</c>), so U+200B
    /// inside a name, alone or in a run with other whitespace, becomes one ordinary space.</summary>
    [Theory]
    [MemberData(nameof(CultureScope.ProcessCultures), MemberType = typeof(CultureScope))]
    public void AZeroWidthSpaceInsideCollapsesLikeAnyWhitespace(string culture)
    {
        using var scope = new CultureScope(culture);
        Assert.Equal("Ki ra", PetName.Normalized("Ki\u200Bra"));
        Assert.Equal("Ki ra", PetName.Normalized("Ki \u200B\tra"));
        Assert.Equal("Ki ra", PetName.Normalized("\u200BKi\u200B\u200Bra\u200B"));
        Assert.Equal(PetNameProblem.Duplicate, PetName.Problem("Ki\u200Bra", ["Ki ra"]));
    }

    [Fact]
    public void GreetingNamesAreTrimmedLikeFoundation()
    {
        var line = new GreetingExchange.Line("Hi!", "Hi {name}!");
        Assert.Equal("Hi Bo!", line.Text("\u200BBo\u200B", _ => true));
        Assert.Equal("Hi!", line.Text("\u200B", _ => true)); // blank after trimming: unnamed
        Assert.Equal("Hi!", line.Text("Bo\uFEFF", text => !text.Contains('\uFEFF', StringComparison.Ordinal)));
    }

    [Fact]
    public void TourHelloIsTrimmedLikeFoundation()
    {
        Assert.Equal("Hi! I'm Bo.", TourLines.Line(TourStep.Hello, "\u200BBo\u200B", "en", _ => true));
        Assert.Equal("Merhaba!", TourLines.Line(TourStep.Hello, "\u200B", "tr", _ => true));
    }
}

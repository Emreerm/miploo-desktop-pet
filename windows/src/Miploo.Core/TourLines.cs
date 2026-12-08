using System.Globalization;
using System.Text;

namespace Miploo.Core;

/// <summary>What the guide pet says during the first-run tour: each step's sticky bubble and the cheers for the three
/// action steps, in Turkish and English. Every line is one line of at most <see cref="SpeechLines.MaxLength"/>
/// characters the bundled pixel font can draw, and no cheer is a line the pet says outside the tour.
/// <para>Port of TourLines.swift, copied verbatim except the <see cref="TourStep.LookUp"/> line: on Windows the paw is
/// the notification-area icon by the clock, not a menu bar icon up top (Mac: "Look at the paw up top!" /
/// "Yukarıdaki patiye bak!").</para></summary>
public static class TourLines
{
    /// <summary>The step's bubble; <see cref="TourStep.Hello"/> names the guide when the result fits 26 characters
    /// (grapheme clusters) and <paramref name="canDraw"/> accepts the name. The name is trimmed; a blank, undrawable
    /// or too long name, or one with a control character such as a newline, gives the unnamed hello.</summary>
    public static string Line(TourStep step, string guideName, string language, Func<string, bool> canDraw)
    {
        ArgumentNullException.ThrowIfNull(guideName);
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(canDraw);
        var turkish = L10n.IsTurkish(language);
        if (step != TourStep.Hello)
        {
            return turkish ? TurkishLine(step) : EnglishLine(step);
        }
        var name = TrimmedLikeFoundation(guideName);
        var unnamed = turkish ? "Merhaba!" : "Hi there!";
        if (name.Length == 0 || HasBreakingCharacter(name))
        {
            return unnamed;
        }
        var named = turkish ? $"Merhaba! Ben {name}." : $"Hi! I'm {name}.";
        if (new StringInfo(named).LengthInTextElements > SpeechLines.MaxLength || !canDraw(name))
        {
            return unnamed;
        }
        return named;
    }

    /// <summary>Cheer lines for the three action steps (at least 3 each per language); empty for the others.</summary>
    public static IReadOnlyList<string> Cheers(TourStep step, string language)
    {
        ArgumentNullException.ThrowIfNull(language);
        return L10n.IsTurkish(language) ? TurkishCheers(step) : EnglishCheers(step);
    }

    /// <summary>Swift <c>trimmingCharacters(in: .whitespacesAndNewlines)</c>. Foundation's set is Unicode White_Space
    /// (what <see cref="char.IsWhiteSpace(char)"/> tests) plus U+200B ZERO WIDTH SPACE, checked against
    /// <c>CharacterSet</c> over every scalar; all of it is in the BMP, so trimming UTF-16 units is exact.</summary>
    private static string TrimmedLikeFoundation(string text)
    {
        static bool IsSpace(char c) => char.IsWhiteSpace(c) || c == '\u200B';
        var start = 0;
        var end = text.Length;
        while (start < end && IsSpace(text[start]))
        {
            start++;
        }
        while (end > start && IsSpace(text[end - 1]))
        {
            end--;
        }
        return text[start..end];
    }

    /// <summary>Swift <c>CharacterSet.controlCharacters ∪ .newlines</c>: general categories Cc and Cf, plus
    /// U+000A...U+000D, U+0085, U+2028 and U+2029. Checked against <c>CharacterSet</c> over every scalar: the same
    /// 237 scalars.</summary>
    private static bool HasBreakingCharacter(string text) =>
        text.EnumerateRunes().Any(rune =>
            Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
            || rune.Value is >= 0x0A and <= 0x0D or 0x85 or 0x2028 or 0x2029);

    private static string EnglishLine(TourStep step) => step switch
    {
        TourStep.Hello => "Hi there!",
        TourStep.PetMe => "Hover over me to pet me!",
        TourStep.LiftMe => "Now grab me and lift!",
        TourStep.DropMe => "Let go, I'll drop!",
        TourStep.LookUp => "See the paw by the clock!",
        TourStep.MakeYourOwn => "Go on, make your own pet!",
        _ => throw new ArgumentOutOfRangeException(nameof(step), step, "Unknown tour step."),
    };

    private static string TurkishLine(TourStep step) => step switch
    {
        TourStep.Hello => "Merhaba!",
        TourStep.PetMe => "Üstüme gel, sev beni!",
        TourStep.LiftMe => "Şimdi tut ve kaldır!",
        TourStep.DropMe => "Bırak, düşeyim!",
        TourStep.LookUp => "Saat yanındaki patiye bak!",
        TourStep.MakeYourOwn => "Hadi, kendi petini yap!",
        _ => throw new ArgumentOutOfRangeException(nameof(step), step, "Unknown tour step."),
    };

    private static IReadOnlyList<string> EnglishCheers(TourStep step) => step switch
    {
        TourStep.PetMe => ["Purr… Perfect!", "Ooh, you're good at this!", "Aah, so cozy!"],
        TourStep.LiftMe => ["Whee! Up I go!", "Up we go! Nice!", "Look how tall I am!"],
        TourStep.DropMe => ["Oof! Nice landing!", "Boing! Safe and sound!", "Perfect touchdown!"],
        _ => [],
    };

    private static IReadOnlyList<string> TurkishCheers(TourStep step) => step switch
    {
        TourStep.PetMe => ["Mırr… Harika!", "Ellerine sağlık!", "Mırr… çok iyi geldi!"],
        TourStep.LiftMe => ["Hop! İşte böyle!", "Yukarıdayım, yaşasın!", "Vay, ne güçlüsün!"],
        TourStep.DropMe => ["Of! İyi iniş!", "Pat! Sapasağlam indim!", "Kusursuz bir iniş!"],
        _ => [],
    };
}

using System.Globalization;
using System.Text;

namespace Miploo.Core;

public enum PetNameProblemKind
{
    Empty,
    TooLong,

    /// <summary>Another pet already has this name, ignoring case.</summary>
    Duplicate,

    /// <summary>A control character (other than whitespace, which becomes a space) or a bidirectional control.</summary>
    InvalidCharacters,
}

/// <summary>Swift <c>PetNameProblem</c>: why a pet name cannot be used. <see cref="Max"/> is the <c>tooLong(max:)</c>
/// payload, 0 otherwise. Value equality, like the Swift enum.</summary>
public sealed record PetNameProblem
{
    private PetNameProblem(PetNameProblemKind kind, int max)
    {
        Kind = kind;
        Max = max;
    }

    public PetNameProblemKind Kind { get; }

    public int Max { get; }

    public static PetNameProblem Empty { get; } = new(PetNameProblemKind.Empty, 0);

    public static PetNameProblem Duplicate { get; } = new(PetNameProblemKind.Duplicate, 0);

    public static PetNameProblem InvalidCharacters { get; } = new(PetNameProblemKind.InvalidCharacters, 0);

    public static PetNameProblem TooLong(int max) => new(PetNameProblemKind.TooLong, max);

    public L10n.Key MessageKey => Kind switch
    {
        PetNameProblemKind.Empty => L10n.Key.PetNameEmpty,
        PetNameProblemKind.TooLong => L10n.Key.PetNameTooLong,
        PetNameProblemKind.Duplicate => L10n.Key.PetNameDuplicate,
        _ => L10n.Key.PetNameInvalidCharacters,
    };

    /// <summary>One short line saying why the name cannot be used, in <paramref name="language"/> (default: the
    /// app's current language).</summary>
    public string Message(string? language = null) =>
        Kind == PetNameProblemKind.TooLong ? L10n.Format(MessageKey, language, Max) : L10n.String(MessageKey, language);

    public override string ToString() => Kind == PetNameProblemKind.TooLong ? $"tooLong(max: {Max})" : Kind.ToString();
}

public enum PetNameMatchKind
{
    None,
    One,

    /// <summary>More than one pet matches ignoring case and none exactly; the caller must not pick one.</summary>
    Ambiguous,
}

/// <summary>Swift <c>PetNameMatch</c>: which pets a typed name refers to, by index into the names it was matched
/// against. Value equality (the indices compared in order).</summary>
public sealed class PetNameMatch : IEquatable<PetNameMatch>
{
    private PetNameMatch(PetNameMatchKind kind, IReadOnlyList<int> indices)
    {
        Kind = kind;
        Indices = indices;
    }

    public static PetNameMatch None { get; } = new(PetNameMatchKind.None, []);

    public PetNameMatchKind Kind { get; }

    /// <summary>The matching indices: one for <see cref="PetNameMatchKind.One"/>, several for
    /// <see cref="PetNameMatchKind.Ambiguous"/>, none for <see cref="PetNameMatchKind.None"/>.</summary>
    public IReadOnlyList<int> Indices { get; }

    /// <summary>The <c>one(Int)</c> payload; -1 unless <see cref="Kind"/> is <see cref="PetNameMatchKind.One"/>.</summary>
    public int Index => Kind == PetNameMatchKind.One ? Indices[0] : -1;

    public static PetNameMatch One(int index) => new(PetNameMatchKind.One, [index]);

    public static PetNameMatch Ambiguous(IReadOnlyList<int> indices)
    {
        ArgumentNullException.ThrowIfNull(indices);
        return new(PetNameMatchKind.Ambiguous, indices.ToArray());
    }

    public bool Equals(PetNameMatch? other) =>
        other is not null && Kind == other.Kind && Indices.SequenceEqual(other.Indices);

    public override bool Equals(object? obj) => Equals(obj as PetNameMatch);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        foreach (var index in Indices)
        {
            hash.Add(index);
        }
        return hash.ToHashCode();
    }

    public override string ToString() => Kind switch
    {
        PetNameMatchKind.None => "none",
        PetNameMatchKind.One => $"one({Index})",
        _ => $"ambiguous([{string.Join(", ", Indices)}])",
    };
}

/// <summary>Rules for pet names: trimmed, inner whitespace runs made one space, 1...<see cref="MaxLength"/>
/// characters, no control or bidirectional control characters, unique ignoring case. A name lives only in the index;
/// it never becomes a path component (ids name the folders), so characters Windows forbids in file names and device
/// names such as "CON" are ordinary names. Names stored before a rule existed stay usable: only new names and renames
/// are checked.</summary>
/// <remarks>Swift gets these rules from Foundation; the port keeps them independent of the process culture:
/// <list type="bullet">
/// <item>Length is grapheme clusters (<see cref="StringInfo"/>), as Swift's <c>count</c>.</item>
/// <item>Whitespace is Foundation's <c>whitespacesAndNewlines</c> (<see cref="SwiftText.IsWhitespaceOrNewline"/>):
/// Unicode White_Space plus U+200B ZERO WIDTH SPACE, so "Kira" followed by U+200B is the name "Kira".</item>
/// <item>Swift's <c>==</c> is canonical equivalence; here every normalized name is NFC and compared ordinally.</item>
/// <item>Swift folds case with <c>folding(.caseInsensitive, locale:)</c> for the root and the Turkish locale. Here a
/// name is folded per locale by upper- then lower-casing with the invariant and the tr-TR <see cref="TextInfo"/>
/// (simple case mappings), never the current culture. Full case foldings Foundation also applies (for example
/// "ß" = "ss") are not reproduced.</item>
/// </list></remarks>
public static class PetName
{
    public const int MaxLength = 30;

    private static readonly TextInfo[] FoldingCases =
        [CultureInfo.InvariantCulture.TextInfo, CultureInfo.GetCultureInfo("tr-TR").TextInfo];

    /// <summary>Trimmed, with every run of whitespace or line breaks (tabs, newlines included) made one space, in
    /// Unicode normalization form C.</summary>
    public static string Normalized(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var builder = new StringBuilder(raw.Length);
        var pendingSpace = false;
        foreach (var character in raw)
        {
            if (SwiftText.IsWhitespaceOrNewline(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }
            builder.Append(character);
        }
        return Composed(builder.ToString());
    }

    /// <summary><paramref name="existing"/> must not contain the pet being renamed, so a pet may keep its own name in
    /// any case.</summary>
    public static PetNameProblem? Problem(string raw, IEnumerable<string> existing)
    {
        ArgumentNullException.ThrowIfNull(existing);
        var name = Normalized(raw);
        if (name.Length == 0)
        {
            return PetNameProblem.Empty;
        }
        if (new StringInfo(name).LengthInTextElements > MaxLength)
        {
            return PetNameProblem.TooLong(MaxLength);
        }
        if (HasForbiddenCharacter(name))
        {
            return PetNameProblem.InvalidCharacters;
        }
        return existing.Any(other => Same(other, name)) ? PetNameProblem.Duplicate : null;
    }

    /// <summary>Whether two names are the same pet name: normalized, then equal under root-locale or Turkish case
    /// folding (so "kedi" matches "KEDI" and "KEDİ", "ışık" matches "IŞIK"). Composed and decomposed forms of a
    /// letter are the same.</summary>
    public static bool Same(string first, string second)
    {
        var a = Normalized(first);
        var b = Normalized(second);
        return FoldingCases.Any(casing => string.Equals(Fold(a, casing), Fold(b, casing), StringComparison.Ordinal));
    }

    /// <summary>The pet <paramref name="name"/> refers to among <paramref name="names"/>: an exact match (after
    /// normalizing; composed and decomposed forms are equal) wins; otherwise the one name that is <see cref="Same"/>.
    /// Several case-folded matches are ambiguous, because <see cref="Same"/> is not transitive ("ISIK" is both "isik"
    /// and "ısık").</summary>
    public static PetNameMatch Match(string name, IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var wanted = Normalized(name);
        var exact = Enumerable.Range(0, names.Count)
            .Where(index => string.Equals(Normalized(names[index]), wanted, StringComparison.Ordinal)).ToList();
        if (exact.Count == 1)
        {
            return PetNameMatch.One(exact[0]);
        }
        var folded = exact.Count == 0
            ? Enumerable.Range(0, names.Count).Where(index => Same(names[index], wanted)).ToList()
            : exact;
        return folded.Count switch
        {
            0 => PetNameMatch.None,
            1 => PetNameMatch.One(folded[0]),
            _ => PetNameMatch.Ambiguous(folded),
        };
    }

    /// <summary>The first "Pet N" (N from 1) that no existing name takes, ignoring case.</summary>
    public static string FirstFree(IReadOnlyCollection<string> existing)
    {
        ArgumentNullException.ThrowIfNull(existing);
        for (var number = 1; ; number++)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"Pet {number}");
            if (Problem(name, existing) is null)
            {
                return name;
            }
        }
    }

    /// <summary>C0 and C1 controls, DEL, and the bidirectional marks, embeddings, overrides and isolates. A lone
    /// surrogate (which a Swift string cannot hold) counts as invalid too.</summary>
    private static bool HasForbiddenCharacter(string name)
    {
        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            if (char.IsHighSurrogate(character) && index + 1 < name.Length && char.IsLowSurrogate(name[index + 1]))
            {
                index++;
                continue;
            }
            if (char.IsSurrogate(character) || IsForbidden(character))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsForbidden(char character) => character switch
    {
        <= (char)0x1F => true,
        >= (char)0x7F and <= (char)0x9F => true,
        (char)0x061C or (char)0x200E or (char)0x200F => true,
        >= (char)0x202A and <= (char)0x202E => true,
        >= (char)0x2066 and <= (char)0x2069 => true,
        _ => false,
    };

    private static string Fold(string name, TextInfo casing) => Composed(casing.ToLower(casing.ToUpper(name)));

    /// <summary>NFC; a string that cannot be normalized (a lone surrogate) is kept as it is.</summary>
    private static string Composed(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return text;
        }
    }
}

using System.Collections.Frozen;
using System.Globalization;

namespace Miploo.Core;

/// <summary>A tiny two-line conversation between two pets that met: the left pet's opener and the right pet's reply,
/// which answers that opener and needs no third line. Each line has an unnamed form and may have a form that names the
/// pet it is said to. Exchanges are written per language (<see cref="All"/>); the tables live in
/// <c>GreetingExchanges.English.cs</c> and <c>GreetingExchanges.Turkish.cs</c>, generated from the Swift sources.
/// </summary>
/// <param name="Id">Unique within its language and stable across launches: the deck tracks exchanges by it.</param>
/// <param name="DayParts">The day parts the exchange may be said in; null means any time. Compared by content.</param>
public sealed partial record GreetingExchange(
    string Id,
    GreetingExchange.Line Opener,
    GreetingExchange.Line Reply,
    IReadOnlySet<DayPart>? DayParts = null)
{
    /// <summary>Stands for the other pet's name in a named form.</summary>
    public const string NamePlaceholder = "{name}";

    /// <summary>One side of the exchange.</summary>
    /// <param name="Named">Contains <see cref="NamePlaceholder"/> exactly once; null when this side never names the
    /// other pet.</param>
    public sealed record Line(string Unnamed, string? Named = null)
    {
        /// <summary>The named form for <paramref name="name"/> when the trimmed name is not blank,
        /// <paramref name="canDraw"/> accepts it and the result is at most <see cref="SpeechLines.MaxLength"/>
        /// characters (grapheme clusters); else the unnamed form. A name is never cut short.</summary>
        /// <remarks>Trimming uses Foundation's <c>whitespacesAndNewlines</c>
        /// (<see cref="SwiftText.TrimWhitespaceAndNewlines"/>), which includes U+200B.</remarks>
        public string Text(string? name, Func<string, bool> canDraw)
        {
            ArgumentNullException.ThrowIfNull(canDraw);
            var trimmed = name is null ? "" : SwiftText.TrimWhitespaceAndNewlines(name);
            if (Named is null || trimmed.Length == 0)
            {
                return Unnamed;
            }
            var text = Named.Replace(NamePlaceholder, trimmed, StringComparison.Ordinal);
            if (new StringInfo(text).LengthInTextElements > SpeechLines.MaxLength || !canDraw(trimmed))
            {
                return Unnamed;
            }
            return text;
        }
    }

    /// <summary>Whether the exchange may be said at <paramref name="hour"/> (0...23, wraps).</summary>
    public bool IsEligible(long hour) => DayParts?.Contains(DayPart.FromHour(hour)) ?? true;

    /// <summary>The opener said to the pet named <paramref name="openerAddressee"/> and the reply said to
    /// <paramref name="replyAddressee"/>, each named when that name fits and can be drawn (see
    /// <see cref="Line.Text"/>).</summary>
    public (string Opener, string Reply) Texts(string? openerAddressee, string? replyAddressee, Func<string, bool> canDraw) =>
        (Opener.Text(openerAddressee, canDraw), Reply.Text(replyAddressee, canDraw));

    /// <summary>Every exchange for <paramref name="language"/>: Turkish when it starts with "tr", otherwise English.
    /// Table order is kept (the deck draws by index over it).</summary>
    public static IReadOnlyList<GreetingExchange> All(string language)
    {
        ArgumentNullException.ThrowIfNull(language);
        return L10n.IsTurkish(language) ? Turkish : English;
    }

    public bool Equals(GreetingExchange? other) =>
        other is not null
        && Id == other.Id
        && Opener == other.Opener
        && Reply == other.Reply
        && (DayParts is null ? other.DayParts is null : other.DayParts is not null && DayParts.SetEquals(other.DayParts));

    public override int GetHashCode()
    {
        var parts = 0;
        foreach (var part in DayParts ?? FrozenSet<DayPart>.Empty)
        {
            parts |= 1 << (int)part;
        }
        return HashCode.Combine(Id, Opener, Reply, DayParts is null ? -1 : parts);
    }

    /// <summary>Table shorthand for an exchange tied to <paramref name="part"/>: <paramref name="opener"/> and
    /// <paramref name="reply"/> are the unnamed forms, the named ones carry <see cref="NamePlaceholder"/>.</summary>
    private static GreetingExchange Make(string id, DayPart part, string opener, string reply, string? named = null,
        string? namedReply = null) =>
        new(id, new Line(opener, named), new Line(reply, namedReply), new[] { part }.ToFrozenSet());

    /// <summary>Table shorthand for an exchange said at any time.</summary>
    private static GreetingExchange Make(string id, string opener, string reply, string? named = null,
        string? namedReply = null) =>
        new(id, new Line(opener, named), new Line(reply, namedReply));
}

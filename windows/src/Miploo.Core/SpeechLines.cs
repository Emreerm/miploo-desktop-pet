namespace Miploo.Core;

/// <summary>The lines a pet says in its bubbles, in its own voice, per event and language. Every line is one line of
/// at most <see cref="MaxLength"/> characters (grapheme clusters) the bundled pixel font can draw. The pools live in
/// <c>SpeechLines.Pools.cs</c>, generated from the Swift sources.</summary>
public static partial class SpeechLines
{
    /// <summary>Longest line in characters; the bubble is one line wide.</summary>
    public const int MaxLength = 26;

    /// <summary>Every line for <paramref name="speechEvent"/> whatever the time of day; Turkish when
    /// <paramref name="language"/> starts with "tr", otherwise English. Greetings are the unnamed openers and replies of
    /// the exchanges said at any time. The overload with an hour adds the time-of-day lines.</summary>
    public static IReadOnlyList<string> Lines(SpeechEvent speechEvent, string language)
    {
        ArgumentNullException.ThrowIfNull(language);
        var turkish = L10n.IsTurkish(language);
        return speechEvent switch
        {
            SpeechEvent.Petted => Pool(turkish ? TurkishPetted : EnglishPetted),
            SpeechEvent.PickedUp => Pool(turkish ? TurkishPickedUp : EnglishPickedUp),
            SpeechEvent.Landed => Pool(turkish ? TurkishLanded : EnglishLanded),
            SpeechEvent.FellAsleep => Pool(turkish ? TurkishFellAsleep : EnglishFellAsleep),
            SpeechEvent.Woke => Pool(turkish ? TurkishWoke : EnglishWoke),
            SpeechEvent.Ambient => Pool(turkish ? TurkishAmbient : EnglishAmbient),
            SpeechEvent.WelcomedBack => Pool(turkish ? TurkishWelcomedBack : EnglishWelcomedBack),
            SpeechEvent.Greeting or SpeechEvent.GreetingReply =>
                ExchangeLines(speechEvent == SpeechEvent.GreetingReply, turkish ? "tr" : "en"),
            _ => throw new ArgumentOutOfRangeException(nameof(speechEvent), speechEvent, "Unknown speech event."),
        };
    }

    /// <summary>Lines for <paramref name="speechEvent"/> at <paramref name="hour"/> (0...23, wraps): woke, fellAsleep
    /// and ambient depend on the day part and lunch; welcomedBack uses the morning lines when
    /// <paramref name="isFirstReturnToday"/> and the part is morning (they replace the general lines).</summary>
    public static IReadOnlyList<string> Lines(SpeechEvent speechEvent, string language, long hour, bool isFirstReturnToday)
    {
        var general = Lines(speechEvent, language);
        var part = DayPart.FromHour(hour);
        return speechEvent switch
        {
            SpeechEvent.Woke => part == DayPart.Morning ? [.. general, .. MorningWoke(language)] : general,
            SpeechEvent.FellAsleep =>
                part is DayPart.Evening or DayPart.Night ? [.. general, .. NightSleep(language)] : general,
            SpeechEvent.Ambient =>
                [.. general, .. PartAmbient(part, language), .. DayPart.IsLunch(hour) ? LunchLines(language) : []],
            SpeechEvent.WelcomedBack =>
                isFirstReturnToday && part == DayPart.Morning ? MorningWelcome(language) : general,
            _ => general,
        };
    }

    /// <summary>Idle lines said only in <paramref name="part"/>: starting the day, the day itself, winding down, a
    /// user still up at night.</summary>
    internal static IReadOnlyList<string> PartAmbient(DayPart part, string language)
    {
        var turkish = L10n.IsTurkish(language);
        return Pool(part switch
        {
            DayPart.Morning => turkish ? TurkishAmbientMorning : EnglishAmbientMorning,
            DayPart.Day => turkish ? TurkishAmbientDay : EnglishAmbientDay,
            DayPart.Evening => turkish ? TurkishAmbientEvening : EnglishAmbientEvening,
            DayPart.Night => turkish ? TurkishAmbientNight : EnglishAmbientNight,
            _ => throw new ArgumentOutOfRangeException(nameof(part), part, "Unknown day part."),
        });
    }

    /// <summary>Idle lines said only from 12:00 to 14:00.</summary>
    internal static IReadOnlyList<string> LunchLines(string language) =>
        Pool(L10n.IsTurkish(language) ? TurkishLunch : EnglishLunch);

    /// <summary>Good-morning lines added to the woke pool in the morning only.</summary>
    internal static IReadOnlyList<string> MorningWoke(string language) =>
        Pool(L10n.IsTurkish(language) ? TurkishMorningWoke : EnglishMorningWoke);

    /// <summary>Good-night lines added to the falling-asleep pool in the evening and at night only.</summary>
    internal static IReadOnlyList<string> NightSleep(string language) =>
        Pool(L10n.IsTurkish(language) ? TurkishNightSleep : EnglishNightSleep);

    /// <summary>The welcome for the first return of the day when it falls in the morning.</summary>
    internal static IReadOnlyList<string> MorningWelcome(string language) =>
        Pool(L10n.IsTurkish(language) ? TurkishMorningWelcome : EnglishMorningWelcome);

    /// <summary>The general pool for <c>Greeting</c> (or <c>GreetingReply</c> when <paramref name="reply"/>): the
    /// unnamed openers (or replies) of the exchanges said at any time. Encounters say a whole exchange from
    /// <see cref="GreetingDeck"/> instead; this pool only keeps <see cref="Lines(SpeechEvent, string)"/> total.</summary>
    internal static IReadOnlyList<string> ExchangeLines(bool reply, string language) =>
        [.. GreetingExchange.All(language)
            .Where(exchange => exchange.DayParts is null)
            .Select(exchange => reply ? exchange.Reply.Unnamed : exchange.Opener.Unnamed)];

    /// <summary>A read-only view, so a caller cannot change the shared table.</summary>
    private static IReadOnlyList<string> Pool(string[] lines) => Array.AsReadOnly(lines);
}

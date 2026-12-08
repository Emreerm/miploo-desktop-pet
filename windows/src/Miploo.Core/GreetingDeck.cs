namespace Miploo.Core;

/// <summary>Deals greeting exchanges so pets that meet say something new each time. One deck serves every pet.
/// <para>Per language, it deals the exchanges eligible at the hour from a shuffled deck: none comes again until every
/// eligible one has been dealt (a round). When the hour's exchanges run out, only those are put back and reshuffled;
/// the others keep their state, so a change of day part or language never brings one back early. At a reshuffle the
/// most recent half deck goes to the back of the new round, so the first card after a reshuffle is never the last one
/// dealt and no exchange comes back within half a deck.</para>
/// A mutable Swift struct, so a class here. One draw per deal (<see cref="IRandomSource.NextIndex"/> over the
/// candidates in table order), as Swift's <c>randomElement(using:)</c>.
/// <para>Not thread-safe: mutable state and no locking (the Swift value type was never shared). Create, step and
/// read it on one thread, the UI thread in the app; the one deck every pet draws from is used on that thread
/// only.</para></summary>
public sealed class GreetingDeck
{
    /// <summary>One language's state, by exchange id.</summary>
    private sealed class Pile
    {
        /// <summary>Dealt in the current round.</summary>
        public HashSet<string> Used { get; } = new(StringComparer.Ordinal);

        /// <summary>The latest deals, newest last; at most as long as the language's table.</summary>
        public List<string> Recent { get; } = [];
    }

    private readonly IRandomSource _rng;

    /// <summary>Keyed by "is Turkish", as the Swift <c>[Bool: Pile]</c>.</summary>
    private readonly Dictionary<bool, Pile> _piles = [];

    public GreetingDeck(IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        _rng = rng;
    }

    /// <summary>The next exchange for <paramref name="language"/> at local <paramref name="hour"/> (0...23, wraps).
    /// </summary>
    public GreetingExchange Draw(string language, long hour)
    {
        ArgumentNullException.ThrowIfNull(language);
        var turkish = L10n.IsTurkish(language);
        var all = GreetingExchange.All(language);
        var eligible = all.Where(exchange => exchange.IsEligible(hour)).ToList();
        if (!_piles.TryGetValue(turkish, out var pile))
        {
            pile = new Pile();
            _piles[turkish] = pile;
        }
        var fresh = eligible.Where(exchange => !pile.Used.Contains(exchange.Id)).ToList();
        if (fresh.Count == 0)
        {
            pile.Used.ExceptWith(eligible.Select(exchange => exchange.Id));
            fresh = eligible;
        }
        var recentCount = Math.Min(eligible.Count / 2, pile.Recent.Count);
        var recent = new HashSet<string>(pile.Recent.Skip(pile.Recent.Count - recentCount), StringComparer.Ordinal);
        var preferred = fresh.Where(exchange => !recent.Contains(exchange.Id)).ToList();
        var candidates = preferred.Count == 0 ? fresh : preferred;
        // Eligible is never empty (every hour has 40 or more); the fallback only keeps this total.
        var exchange = candidates.Count > 0
            ? candidates[_rng.NextIndex(candidates.Count)]
            : all.Count > 0 ? all[0] : throw new InvalidOperationException($"no greeting exchanges for {language}");
        pile.Used.Add(exchange.Id);
        pile.Recent.Add(exchange.Id);
        if (pile.Recent.Count > all.Count)
        {
            pile.Recent.RemoveRange(0, pile.Recent.Count - all.Count);
        }
        return exchange;
    }
}

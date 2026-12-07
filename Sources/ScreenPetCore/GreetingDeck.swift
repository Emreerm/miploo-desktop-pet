import Foundation

/// Deals greeting exchanges so pets that meet say something new each time. One deck serves every pet.
///
/// Per language, it deals the exchanges eligible at the hour from a shuffled deck: none comes again until every
/// eligible one has been dealt (a round). When the hour's exchanges run out, only those are put back and
/// reshuffled; the others keep their state, so a change of day part or language never brings one back early.
/// At a reshuffle the most recent half deck goes to the back of the new round, so the first card after a
/// reshuffle is never the last one dealt and no exchange comes back within half a deck.
public struct GreetingDeck<RNG: RandomNumberGenerator> {
    /// One language's state, by exchange id.
    private struct Pile {
        /// Dealt in the current round.
        var used: Set<String> = []
        /// The latest deals, newest last; at most as long as the language's table.
        var recent: [String] = []
    }

    private var rng: RNG
    private var piles: [Bool: Pile] = [:]

    public init(rng: RNG) {
        self.rng = rng
    }

    /// The next exchange for `language` at local `hour` (0...23, wraps).
    public mutating func draw(language: String, hour: Int) -> GreetingExchange {
        let turkish = L10n.isTurkish(language)
        let all = GreetingExchange.all(language: language)
        let eligible = all.filter { $0.isEligible(hour: hour) }
        var pile = piles[turkish] ?? Pile()
        var fresh = eligible.filter { !pile.used.contains($0.id) }
        if fresh.isEmpty {
            pile.used.subtract(eligible.map(\.id))
            fresh = eligible
        }
        let recent = Set(pile.recent.suffix(eligible.count / 2))
        let preferred = fresh.filter { !recent.contains($0.id) }
        // Eligible is never empty (every hour has 40 or more); the fallback only keeps this total.
        guard let exchange = (preferred.isEmpty ? fresh : preferred).randomElement(using: &rng) ?? all.first else {
            preconditionFailure("no greeting exchanges for \(language)")
        }
        pile.used.insert(exchange.id)
        pile.recent.append(exchange.id)
        pile.recent = Array(pile.recent.suffix(all.count))
        piles[turkish] = pile
        return exchange
    }
}

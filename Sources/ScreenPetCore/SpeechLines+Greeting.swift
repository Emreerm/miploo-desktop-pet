import Foundation

extension SpeechLines {
    /// The general pool for `greeting` (or `greetingReply` when `reply`): the unnamed openers (or replies) of
    /// the exchanges said at any time. Encounters say a whole exchange from `GreetingDeck` instead; this pool
    /// only keeps `lines(for:language:)` total.
    static func exchangeLines(reply: Bool, language: String) -> [String] {
        GreetingExchange.all(language: language)
            .filter { $0.dayParts == nil }
            .map { reply ? $0.reply.unnamed : $0.opener.unnamed }
    }
}

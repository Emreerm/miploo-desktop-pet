import Foundation

public extension SpeechLines {
    /// Greeting or reply naming `otherName` when the named line fits `maxLength` and `canDraw(name)`; else unnamed.
    /// The name is trimmed first; a blank name gives the unnamed lines. Only the named lines that fit are kept,
    /// so a long name narrows the choice; when fewer than two fit, the unnamed lines join them, so the
    /// no-repeat rule always has a line left. A name is never cut short.
    static func greetingLines(reply: Bool, otherName: String?, language: String,
                              canDraw: (String) -> Bool) -> [String] {
        let turkish = L10n.isTurkish(language)
        let unnamed = unnamedGreetings(reply: reply, turkish: turkish)
        let name = otherName?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        guard !name.isEmpty else { return unnamed }
        let named = namedGreetings(reply: reply, turkish: turkish)
            .map { $0.before + name + $0.after }
            .filter { $0.count <= maxLength }
        guard !named.isEmpty, canDraw(name) else { return unnamed }
        return named.count < 2 ? named + unnamed : named
    }
}

extension SpeechLines {
    /// A line with the other pet's name between `before` and `after`. Every one adds at least 7 characters,
    /// so a name of 20 characters or more never fits.
    struct NamedLine {
        let before: String
        let after: String
    }

    static func unnamedGreetings(reply: Bool, turkish: Bool) -> [String] {
        switch (turkish, reply) {
        case (false, false):
            return ["Oh, hi there!", "Hey, neighbor!", "Fancy meeting you here!",
                    "Hello, friend!", "Look who's here!", "Out for a stroll too?"]
        case (false, true):
            return ["Well, hello!", "Hey hey!", "Good to see you!",
                    "Oh, hello there!", "Was looking for you!", "Always nice to see you!"]
        case (true, false):
            return ["Selam komşu!", "Aa, merhaba!", "Naber, nasılsın?",
                    "Selam! Nereye böyle?", "Ooo, kimleri görüyorum!", "Vay, sen de mi buradasın?"]
        case (true, true):
            return ["Selam, selam!", "Seni görmek ne güzel!", "Sana da merhaba!",
                    "Tam seni arıyordum!", "Ooo, sen misin?", "Ne tesadüf!"]
        }
    }

    static func namedGreetings(reply: Bool, turkish: Bool) -> [NamedLine] {
        let pairs: [(String, String)]
        switch (turkish, reply) {
        case (false, false):
            pairs = [("Hi there, ", "!"), ("Hello, ", "!"), ("Oh! Hey, ", "!"),
                     ("", "! Fancy seeing you!"), ("Hiya, ", "!"), ("Well, if it isn't ", "!")]
        case (false, true):
            pairs = [("Oh, hello, ", "!"), ("Well, hello, ", "!"), ("Hello back, ", "!"),
                     ("Hey hey, ", "!"), ("", "! Missed you!"), ("Good to see you, ", "!")]
        case (true, false):
            pairs = [("Selam ", "!"), ("Merhaba ", "!"), ("Aa, ", "! Selam!"),
                     ("", "! Naber?"), ("Hey ", ", selam!"), ("", "! Nereye böyle?")]
        case (true, true):
            pairs = [("Sana da selam, ", "!"), ("Oo, ", " gelmiş!"), ("", "! Ne tesadüf!"),
                     ("Selamlar ", "!"), ("Hey ", ", ne haber?"), ("", "! Seni arıyordum!")]
        }
        return pairs.map { NamedLine(before: $0.0, after: $0.1) }
    }

    /// How many named lines a short name gets.
    static func namedGreetingCount(reply: Bool, language: String) -> Int {
        namedGreetings(reply: reply, turkish: L10n.isTurkish(language)).count
    }
}

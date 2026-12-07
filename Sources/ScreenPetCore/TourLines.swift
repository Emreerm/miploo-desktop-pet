import Foundation

/// What the guide pet says during the first-run tour: each step's sticky bubble and the cheers for the three
/// action steps, in Turkish and English. Every line is one line of at most `SpeechLines.maxLength` characters
/// the bundled pixel font can draw, and no cheer is a line the pet says outside the tour.
public enum TourLines {
    /// The step's bubble; `.hello` names the guide when the result fits 26 characters and `canDraw(name)`.
    /// The name is trimmed; a blank, undrawable or too long name, or one with a control character such as a
    /// newline, gives the unnamed hello.
    public static func line(for step: TourStep, guideName: String, language: String,
                            canDraw: (String) -> Bool) -> String {
        let turkish = L10n.isTurkish(language)
        guard step == .hello else { return turkish ? turkishLine(step) : englishLine(step) }
        let name = guideName.trimmingCharacters(in: .whitespacesAndNewlines)
        let unnamed = turkish ? "Merhaba!" : "Hi there!"
        let breaking = CharacterSet.controlCharacters.union(.newlines)
        let hasControl = name.unicodeScalars.contains { breaking.contains($0) }
        guard !name.isEmpty, !hasControl else { return unnamed }
        let named = turkish ? "Merhaba! Ben \(name)." : "Hi! I'm \(name)."
        guard named.count <= SpeechLines.maxLength, canDraw(name) else { return unnamed }
        return named
    }

    /// Cheer lines for the three action steps (at least 3 each per language); empty for the others.
    public static func cheers(for step: TourStep, language: String) -> [String] {
        L10n.isTurkish(language) ? turkishCheers(step) : englishCheers(step)
    }

    private static func englishLine(_ step: TourStep) -> String {
        switch step {
        case .hello: return "Hi there!"
        case .petMe: return "Hover over me to pet me!"
        case .liftMe: return "Now grab me and lift!"
        case .dropMe: return "Let go, I'll drop!"
        case .lookUp: return "Look at the paw up top!"
        case .makeYourOwn: return "Go on, make your own pet!"
        }
    }

    private static func turkishLine(_ step: TourStep) -> String {
        switch step {
        case .hello: return "Merhaba!"
        case .petMe: return "Üstüme gel, sev beni!"
        case .liftMe: return "Şimdi tut ve kaldır!"
        case .dropMe: return "Bırak, düşeyim!"
        case .lookUp: return "Yukarıdaki patiye bak!"
        case .makeYourOwn: return "Hadi, kendi petini yap!"
        }
    }

    private static func englishCheers(_ step: TourStep) -> [String] {
        switch step {
        case .petMe: return ["Purr… Perfect!", "Ooh, you're good at this!", "Aah, so cozy!"]
        case .liftMe: return ["Whee! Up I go!", "Up we go! Nice!", "Look how tall I am!"]
        case .dropMe: return ["Oof! Nice landing!", "Boing! Safe and sound!", "Perfect touchdown!"]
        case .hello, .lookUp, .makeYourOwn: return []
        }
    }

    private static func turkishCheers(_ step: TourStep) -> [String] {
        switch step {
        case .petMe: return ["Mırr… Harika!", "Ellerine sağlık!", "Mırr… çok iyi geldi!"]
        case .liftMe: return ["Hop! İşte böyle!", "Yukarıdayım, yaşasın!", "Vay, ne güçlüsün!"]
        case .dropMe: return ["Of! İyi iniş!", "Pat! Sapasağlam indim!", "Kusursuz bir iniş!"]
        case .hello, .lookUp, .makeYourOwn: return []
        }
    }
}

import Foundation

/// The lines a pet says in its bubbles, in its own voice, per event and language.
/// Every line is one line of at most `maxLength` characters the bundled pixel font can draw.
public enum SpeechLines {
    /// Longest line in characters; the bubble is one line wide.
    public static let maxLength = 26

    /// Every line for `event` whatever the time of day; Turkish when `language` starts with "tr", otherwise
    /// English. Greetings are the unnamed openers and replies of the exchanges said at any time.
    /// `lines(for:language:hour:isFirstReturnToday:)` adds the time-of-day lines.
    public static func lines(for event: SpeechEvent, language: String) -> [String] {
        L10n.isTurkish(language) ? turkish(event) : english(event)
    }

    private static func english(_ event: SpeechEvent) -> [String] {
        switch event {
        case .petted:
            return ["Purr… don't stop", "Right there!", "A little more, please…", "Best day ever!",
                    "Behind the ears too…", "You're my favorite.", "Mmm, so nice…", "I could get used to this."]
        case .pickedUp:
            return ["Whoa! Where to?", "I'm flying!", "Easy, easy!", "Wheee!",
                    "Where did my feet go?", "Careful, I'm precious!", "Nice view up here.", "Put me down! …Or don't."]
        case .landed:
            return ["Oof. Landed.", "Ta-da!", "Stuck the landing!", "Again! Again!",
                    "The room is spinning…", "Totally meant to do that.", "Ten out of ten.", "Not scared. Not at all."]
        case .fellAsleep:
            return ["Zzz…", "Just a little nap…", "Eyes… closing…", "Wake me for snacks.",
                    "Nap time…", "Dreaming of treats…"]
        case .woke:
            return ["How long was I out?", "What a great nap.", "I wasn't sleeping!", "Did I miss anything?",
                    "I dreamed about you.", "Okay, I'm up… mostly.", "Stretch time!", "Fully recharged!"]
        case .ambient:
            return ["Snack time?", "What are you up to?", "I'm a little bored.", "Can I help?",
                    "You work too hard.", "Break time?", "This is my spot now.", "Drink some water!",
                    "Still here, still cute."]
        case .welcomedBack:
            return ["Welcome back!", "There you are!", "Missed you!", "You're back!",
                    "Where did you go?", "I kept your seat warm."]
        case .greeting, .greetingReply:
            return exchangeLines(reply: event == .greetingReply, language: "en")
        }
    }

    private static func turkish(_ event: SpeechEvent) -> [String] {
        switch event {
        case .petted:
            return ["Mırr… devam et", "Tam orası!", "Biraz daha, lütfen…", "Oh, ne güzel!",
                    "Kulağımın arkasını da…", "Bugün şanslı günüm!", "Durma, durma!", "Mutluluktan eridim…"]
        case .pickedUp:
            return ["Hop! Nereye?", "Uçuyorum!", "Aman, yavaş!", "Beni nereye götürüyorsun?",
                    "Yükseklik korkum var!", "Yukarısı ne güzel!", "Ayaklarım yerden kesildi!", "Dikkat, ben kıymetliyim!"]
        case .landed:
            return ["Of! İndim.", "Ta-da!", "Tam on puan!", "Bir daha yapalım!",
                    "Başım dönüyor…", "Sağ salim indim.", "Hiç de korkmadım!", "Yerdeyim, her şey yolunda."]
        case .fellAsleep:
            return ["Zzz…", "Biraz kestireyim…", "Gözlerim kapanıyor…", "Beş dakika daha… Zzz",
                    "Rüyamda mama var…"]
        case .woke:
            return ["Bir şey kaçırdım mı?", "Ne kadar uyudum?", "Oh be, mis gibi uyudum!", "Biraz gerineyim…",
                    "Ben uyumuyordum ki!", "Rüyamda seni gördüm.", "Tamam, uyandım… sayılır.", "Yeniden doğmuş gibiyim!"]
        case .ambient:
            return ["Karnım acıktı…", "Biraz sıkıldım.", "Ne yapıyorsun?", "Bana da göster!",
                    "Çok çalışıyorsun.", "Mola verelim mi?", "Burası artık benim yerim.", "Bir şeyler atıştırsak mı?",
                    "Su içmeyi unutma!", "Buradayım, merak etme."]
        case .welcomedBack:
            return ["Hoş geldin!", "Neredeydin?", "Seni özledim!", "Geri döndün!",
                    "Sonunda geldin!", "Seni bekliyordum!"]
        case .greeting, .greetingReply:
            return exchangeLines(reply: event == .greetingReply, language: "tr")
        }
    }
}

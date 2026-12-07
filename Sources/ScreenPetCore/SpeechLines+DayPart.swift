import Foundation

public extension SpeechLines {
    /// Lines for `event` at `hour` (0...23): woke, fellAsleep and ambient depend on the day part and lunch;
    /// welcomedBack uses morning lines when `isFirstReturnToday` and the part is morning.
    static func lines(for event: SpeechEvent, language: String, hour: Int, isFirstReturnToday: Bool) -> [String] {
        let general = lines(for: event, language: language)
        let part = DayPart(hour: hour)
        switch event {
        case .woke:
            return part == .morning ? general + morningWoke(language: language) : general
        case .fellAsleep:
            return part == .evening || part == .night ? general + nightSleep(language: language) : general
        case .ambient:
            let lunch = DayPart.isLunch(hour: hour) ? lunchLines(language: language) : []
            return general + partAmbient(part, language: language) + lunch
        case .welcomedBack:
            return isFirstReturnToday && part == .morning ? morningWelcome(language: language) : general
        case .petted, .pickedUp, .landed, .greeting, .greetingReply:
            return general
        }
    }
}

extension SpeechLines {
    /// Idle lines said only in `part`: starting the day, the day itself, winding down, a user still up at night.
    static func partAmbient(_ part: DayPart, language: String) -> [String] {
        L10n.isTurkish(language) ? turkishAmbient(part) : englishAmbient(part)
    }

    /// Idle lines said only from 12:00 to 14:00.
    static func lunchLines(language: String) -> [String] {
        L10n.isTurkish(language)
            ? ["Öğle yemeği vakti!", "Öğlen ne yiyoruz?", "Bana da bir lokma?", "Sakın yemeği atlama!"]
            : ["Lunch time!", "What's for lunch?", "Save me a bite?", "Don't skip lunch!"]
    }

    /// Good-morning lines added to the woke pool in the morning only.
    static func morningWoke(language: String) -> [String] {
        L10n.isTurkish(language)
            ? ["Günaydın!", "Günaydın dünya!", "Sabah olmuş… Günaydın!", "Günaydın, güneşim!"]
            : ["Morning!", "Good morning!", "Morning already?", "Morning, sunshine!"]
    }

    /// Good-night lines added to the falling-asleep pool in the evening and at night only.
    static func nightSleep(language: String) -> [String] {
        L10n.isTurkish(language)
            ? ["İyi geceler…", "Uyku vakti geldi…", "Bana tatlı rüyalar…"]
            : ["Good night…", "Night-night…", "Sweet dreams to me…"]
    }

    /// The welcome for the first return of the day when it falls in the morning.
    static func morningWelcome(language: String) -> [String] {
        L10n.isTurkish(language)
            ? ["Günaydın, hoş geldin!", "Günaydın, uykucu!", "Günaydın, seni özledim!", "Günaydın! Kahve hazır mı?"]
            : ["Good morning!", "Morning! You're back!", "Morning, sleepyhead!", "Good morning, you!"]
    }

    private static func englishAmbient(_ part: DayPart) -> [String] {
        switch part {
        case .morning:
            return ["Did you have breakfast?", "Coffee first, then work?", "What's the plan today?",
                    "Not a morning pet…", "Fresh day, fresh paws!"]
        case .day:
            return ["How's the day going?", "How about some tea?", "Busy day, huh?",
                    "Walk with me a bit?", "What's it like outside?"]
        case .evening:
            return ["Long day, wasn't it?", "Almost done for today?", "What's for dinner?",
                    "Time to slow down…", "Cozy evening, right?"]
        case .night:
            return ["Still awake?", "Shouldn't you be in bed?", "One more tab, huh?",
                    "I'll keep you company.", "Night owl, are we?"]
        }
    }

    private static func turkishAmbient(_ part: DayPart) -> [String] {
        switch part {
        case .morning:
            return ["Bugün planımız ne?", "Önce kahve, sonra iş?", "Kahvaltı yaptın mı?",
                    "Sabahları pek konuşmam…", "Güne güzel başlayalım!"]
        case .day:
            return ["Gün nasıl geçiyor?", "Çay demlesek mi?", "Bugün çok yoğunsun.",
                    "Biraz yürüyelim mi?", "Dışarıda hava nasıl?"]
        case .evening:
            return ["Uzun bir gündü, değil mi?", "Bugünlük bu kadar mı?", "Akşam yemeğinde ne var?",
                    "Yavaş yavaş toparlanalım.", "Ne güzel bir akşam…"]
        case .night:
            return ["Hâlâ uyumadın mı?", "Yatma vakti geçmedi mi?", "Gece kuşu musun sen?",
                    "Sana eşlik ederim.", "Bir bölüm daha, değil mi?"]
        }
    }
}

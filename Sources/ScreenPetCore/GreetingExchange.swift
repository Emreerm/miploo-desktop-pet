import Foundation

/// A tiny two-line conversation between two pets that met: the left pet's opener and the right pet's reply,
/// which answers that opener and needs no third line. Each line has an unnamed form and may have a form that
/// names the pet it is said to. Exchanges are written per language (`GreetingExchange.all(language:)`).
public struct GreetingExchange: Equatable, Sendable {
    /// Stands for the other pet's name in a named form.
    public static let namePlaceholder = "{name}"

    /// One side of the exchange.
    public struct Line: Equatable, Sendable {
        public let unnamed: String
        /// Contains `namePlaceholder` exactly once; nil when this side never names the other pet.
        public let named: String?

        public init(_ unnamed: String, named: String? = nil) {
            self.unnamed = unnamed
            self.named = named
        }

        /// The named form for `name` when the trimmed name is not blank, `canDraw` accepts it and the result
        /// is at most `SpeechLines.maxLength` characters; else the unnamed form. A name is never cut short.
        public func text(addressing name: String?, canDraw: (String) -> Bool) -> String {
            let trimmed = name?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            guard let named, !trimmed.isEmpty else { return unnamed }
            let text = named.replacingOccurrences(of: GreetingExchange.namePlaceholder, with: trimmed)
            guard text.count <= SpeechLines.maxLength, canDraw(trimmed) else { return unnamed }
            return text
        }
    }

    /// Unique within its language and stable across launches: the deck tracks exchanges by it.
    public let id: String
    public let opener: Line
    public let reply: Line
    /// The day parts the exchange may be said in; nil means any time.
    public let dayParts: Set<DayPart>?

    public init(id: String, opener: Line, reply: Line, dayParts: Set<DayPart>? = nil) {
        self.id = id
        self.opener = opener
        self.reply = reply
        self.dayParts = dayParts
    }

    /// Whether the exchange may be said at `hour` (0...23, wraps).
    public func isEligible(hour: Int) -> Bool {
        dayParts.map { $0.contains(DayPart(hour: hour)) } ?? true
    }

    /// The opener said to the pet named `openerAddressee` and the reply said to `replyAddressee`, each named
    /// when that name fits and can be drawn (see `Line.text(addressing:canDraw:)`).
    public func texts(openerAddressee: String?, replyAddressee: String?,
                      canDraw: (String) -> Bool) -> (opener: String, reply: String) {
        (opener.text(addressing: openerAddressee, canDraw: canDraw),
         reply.text(addressing: replyAddressee, canDraw: canDraw))
    }

    /// Every exchange for `language`: Turkish when it starts with "tr", otherwise English.
    public static func all(language: String) -> [GreetingExchange] {
        L10n.isTurkish(language) ? turkish : english
    }
}

extension GreetingExchange {
    /// Table shorthand for an exchange tied to `parts`: `opener`/`reply` are the unnamed forms, the `named`
    /// ones carry `namePlaceholder`.
    static func make(_ id: String, _ parts: Set<DayPart>, _ opener: String, named namedOpener: String? = nil,
                     reply: String, namedReply: String? = nil) -> GreetingExchange {
        GreetingExchange(id: id, opener: Line(opener, named: namedOpener),
                         reply: Line(reply, named: namedReply), dayParts: parts)
    }

    /// Table shorthand for an exchange said at any time.
    static func make(_ id: String, _ opener: String, named namedOpener: String? = nil,
                     reply: String, namedReply: String? = nil) -> GreetingExchange {
        GreetingExchange(id: id, opener: Line(opener, named: namedOpener),
                         reply: Line(reply, named: namedReply), dayParts: nil)
    }
}

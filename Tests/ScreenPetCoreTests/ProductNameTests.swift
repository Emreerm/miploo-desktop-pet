import XCTest
@testable import ScreenPetCore

/// The product a user sees is called Miploo; "Screen Pet" survives only in internal identifiers and in the few
/// texts that say on purpose that Miploo was called Screen Pet before.
final class ProductNameTests: XCTestCase {
    private let languages = ["en-US", "tr-TR"]
    private let oldName = "Screen Pet"

    /// Intended mentions of the old name: the tombstone text written next to the pet library (PetLibrary.swift).
    private let allowedMentions = ["(formerly Screen Pet)", "(called Screen Pet)", "including Screen Pet or Miploo"]

    private static let repoRoot = URL(fileURLWithPath: #filePath)
        .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()

    func testNoL10nStringInEitherLanguageNamesTheOldProduct() {
        for language in languages {
            for key in L10n.Key.allCases {
                XCTAssertFalse(L10n.string(key, language: language).contains(oldName), "\(key) in \(language)")
            }
            for key in L10n.TourKey.allCases {
                XCTAssertFalse(L10n.string(key, language: language).contains(oldName), "\(key) in \(language)")
            }
        }
    }

    func testL10nStringsThatNameTheProductSayMiploo() {
        XCTAssertEqual(L10n.string(.quit, language: "en-US"), "Quit Miploo")
        XCTAssertEqual(L10n.string(.quit, language: "tr-TR"), "Miploo’dan Çık")
        XCTAssertEqual(L10n.string(.petLibraryNewer, language: "en-US"),
                       "The pet list was saved by a newer version of Miploo")
        XCTAssertEqual(L10n.string(.petLibraryNewer, language: "tr-TR"),
                       "Pet listesi Miploo’nun daha yeni bir sürümüyle kaydedilmiş")
        XCTAssertEqual(L10n.string(.stepImportDetail, language: "en-US"), "Miploo cuts it into frames for you.")
        XCTAssertEqual(L10n.string(.stepImportDetail, language: "tr-TR"), "Miploo onu senin için karelere ayırır.")
    }

    /// Every string literal in the app, core and CLI sources: speech, greeting and tour lines, prompts, the CLI's
    /// usage and messages, accessibility labels and the tombstone (comments are not scanned).
    func testNoSourceStringLiteralNamesTheOldProductOutsideTheAllowList() throws {
        let sources = Self.repoRoot.appendingPathComponent("Sources")
        let enumerator = try XCTUnwrap(FileManager.default.enumerator(at: sources, includingPropertiesForKeys: nil))
        var scanned = 0
        for case let file as URL in enumerator where file.pathExtension == "swift" {
            scanned += 1
            let text = try String(contentsOf: file, encoding: .utf8)
            for literal in Self.stringLiterals(in: text) where literal.contains(oldName) {
                XCTAssertTrue(allowedMentions.contains { literal.contains($0) },
                              "\(file.lastPathComponent): \(literal)")
            }
        }
        XCTAssertGreaterThan(scanned, 50, "the source scan found too few files under \(sources.path)")
    }

    func testTombstoneSaysMiplooWasScreenPetBefore() {
        XCTAssertTrue(PetLibrary.tombstonePrefix.hasPrefix("Miploo (formerly Screen Pet)"))
        XCTAssertTrue(PetLibrary.tombstoneText.contains("Written by Miploo")
                      || PetLibrary.tombstoneText.contains("Written by a development build of Miploo"))
    }

    func testInfoPlistNamesMiplooAndKeepsTheIdentifiers() throws {
        let url = Self.repoRoot.appendingPathComponent("scripts/Info.plist")
        let data = try Data(contentsOf: url)
        let plist = try XCTUnwrap(
            PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any]
        )
        for case let (key, value as String) in plist {
            XCTAssertFalse(value.contains(oldName), "Info.plist \(key): \(value)")
        }
        XCTAssertEqual(plist["CFBundleName"] as? String, "Miploo")
        XCTAssertEqual(plist["CFBundleDisplayName"] as? String, "Miploo")
        XCTAssertEqual(plist["CFBundleIdentifier"] as? String, "com.emreerim.ScreenPet")
        XCTAssertEqual(plist["CFBundleExecutable"] as? String, "ScreenPet")
    }

    /// The double-quoted literals on every line that is not a comment line, plus every line inside a `"""`
    /// multi-line literal (as in `Prompts.swift`).
    private static func stringLiterals(in source: String) -> [String] {
        let pattern = try? NSRegularExpression(pattern: #""(?:[^"\\]|\\.)*""#)
        var literals: [String] = []
        var insideMultiline = false
        for line in source.components(separatedBy: .newlines) {
            let trimmed = line.trimmingCharacters(in: .whitespaces)
            if trimmed.components(separatedBy: "\"\"\"").count % 2 == 0 {
                insideMultiline.toggle()
                continue
            }
            if insideMultiline {
                literals.append(trimmed)
                continue
            }
            guard !trimmed.hasPrefix("//"), let pattern else { continue }
            let range = NSRange(trimmed.startIndex..., in: trimmed)
            for match in pattern.matches(in: trimmed, range: range) {
                if let swiftRange = Range(match.range, in: trimmed) { literals.append(String(trimmed[swiftRange])) }
            }
        }
        return literals
    }
}

import Foundation
import ScreenPetCore

/// The subcommands (`import-sheet` lives in GridCommands.swift). Each validates its arguments before touching the pet
/// folder, does its slow work (decoding, slicing, encoding) next, and writes last through `Arguments.write`.
enum CLI {
    /// `import`: one single-row sheet saved as one action.
    static func importAction(_ raw: [String]) throws {
        let args = try Arguments(raw, options: ["action", "frames", "exclude", "scale", "preview",
                                                "root", "pet", "library"])
        let imagePath = try args.positionals("image")[0]
        let action = try Parse.action(args.required("action"))
        let hint = try args.value("frames").map { try Parse.positiveInt($0, option: "--frames") }
        let scaleOverride = try args.value("scale").map(Parse.scale)
        if scaleOverride != nil && action == .walk {
            throw CLIError("--scale cannot be used with walk: walk is always 1.0; "
                + "change the overall size with Pet Size in the menu")
        }
        try args.requireNamedPetExists()

        let source = try readImage(imagePath)
        let sheet = try process(source, hint: hint, path: imagePath)
        let excluded = try args.value("exclude").map {
            try Parse.frameList($0, frameCount: sheet.frames.count, option: "--exclude")
        } ?? []
        try Parse.requireEnoughFrames(frameCount: sheet.frames.count, excluded: excluded)

        guard let target = try args.target(forWriting: true) else { throw CLIError("no pet to import into") }
        let store = target.store
        let visible = sheet.frames.enumerated().filter { !excluded.contains($0.offset) }.map(\.element)
        let scale = scaleOverride ?? ScaleEstimator.suggestedScale(
            for: action, frames: visible, walkFrames: action == .walk ? nil : try? store.loadFrames(.walk)
        )

        try writePreview(args.value("preview"), frames: sheet.frames, excluded: excluded)
        let encoded = try PetStore.encode(source: source, frames: sheet.frames)
        try args.write(to: target) { store in
            try store.saveAction(action, encoded: encoded, excluded: excluded, scale: scale, frameCountHint: hint)
        }
        store.postChanged()

        print("{\"action\":\"\(action.rawValue)\",\"frames\":\(sheet.frames.count),"
            + "\"detected\":\(sheet.detectedCount),\"expected\":\(action.expectedFrameCount),"
            + "\"usedEqualSplit\":\(sheet.usedEqualSplit),\"scale\":\(scale)}")
    }

    /// Re-selects excluded frames of an imported action, keeping its frames, scale and hint: only `pet.json` is
    /// rewritten. Under the lock it checks the action still has the frames the list was checked against.
    static func exclude(_ raw: [String]) throws {
        let args = try Arguments(raw, options: ["action", "frames", "preview", "root", "pet", "library"])
        _ = try args.positionals()
        let action = try Parse.action(args.required("action"))
        let list = try args.required("frames")
        let notImported = CLIError("action '\(action.rawValue)' has not been imported yet")

        guard let target = try args.target(forWriting: false),
              let entry = try target.store.loadManifest().actions[action.rawValue] else { throw notImported }
        let excluded = try Parse.frameList(list, frameCount: entry.frameCount, option: "--frames")
        if let preview = args.value("preview") {
            try writePreview(preview, frames: try target.store.loadAllFrames(action), excluded: excluded)
        }

        try args.write(to: target) { store in
            guard let current = try store.loadManifest().actions[action.rawValue] else { throw notImported }
            guard current.frameCount == entry.frameCount else {
                throw CLIError("action '\(action.rawValue)' was replaced while this ran; nothing was saved, try again")
            }
            try store.setExcludedFrames(excluded, for: action)
        }
        target.store.postChanged()
    }

    static func prompt(_ raw: [String]) throws {
        let args = try Arguments(raw, options: ["root"], flags: ["follow-up", "sheet"])
        if args.flag("sheet") {
            _ = try args.positionals()
            guard !args.flag("follow-up") else { throw CLIError("--sheet cannot be combined with --follow-up") }
            print(Prompts.grid)
            return
        }
        let action = try Parse.action(args.positionals("name")[0])
        print(args.flag("follow-up") ? Prompts.followUp(for: action) : Prompts.full(for: action))
    }

    /// One JSON line; `excluded` is 1-based. Manifest keys that are not known actions are skipped.
    /// A library with no pets prints nothing.
    static func status(_ raw: [String]) throws {
        let args = try Arguments(raw, options: ["root", "pet", "library"])
        _ = try args.positionals()
        guard let store = try args.target(forWriting: false)?.store else { return }
        let manifest = try store.loadManifest()
        let entries = PetAction.allCases.compactMap { action -> String? in
            guard let entry = manifest.actions[action.rawValue] else { return nil }
            let excluded = entry.excludedFrames.map { String($0 + 1) }.joined(separator: ",")
            return "\"\(action.rawValue)\":{\"frames\":\(entry.frameCount),"
                + "\"excluded\":[\(excluded)],\"scale\":\(entry.scale)}"
        }
        print("{\"actions\":{\(entries.joined(separator: ","))}}")
    }

    static func remove(_ raw: [String]) throws {
        let args = try Arguments(raw, options: ["action", "root", "pet", "library"])
        _ = try args.positionals()
        let action = try Parse.action(args.required("action"))
        // A library with no pets has nothing to remove.
        guard let target = try args.target(forWriting: false) else { return }
        try args.write(to: target) { try $0.removeAction(action) }
        target.store.postChanged()
    }

    // MARK: - Shared with import-sheet

    static func readImage(_ path: String) throws -> RGBAImage {
        do {
            return try RGBAImage(contentsOf: URL(fileURLWithPath: path))
        } catch {
            throw CLIError("cannot read image '\(path)'")
        }
    }

    static func noBackgroundMessage(_ path: String) -> String {
        "'\(path)' has too little magenta (#FF00FF) background; is it a sprite sheet?"
    }

    static func writePreview(_ path: String?, frames: [RGBAImage], excluded: Set<Int>) throws {
        guard let path else { return }
        let url = URL(fileURLWithPath: (path as NSString).expandingTildeInPath)
        do {
            try ContactSheet.render(frames, excluded: excluded).writePNG(to: url)
        } catch {
            throw CLIError("cannot write preview to '\(path)'")
        }
    }

    // MARK: - Private

    /// Not a sprite sheet is reported first; then an image with several row bands (a grid sheet) is refused,
    /// so it is never saved as one action. Which images are one action is `ImportedSheet`'s rule.
    private static func process(_ source: RGBAImage, hint: Int?, path: String) throws -> ProcessedSheet {
        do {
            switch try ImportedSheet.process(source, frameCountHint: hint) {
            case .single(let sheet):
                return sheet
            case .grid(let rows):
                throw multiRowError(path, rows: rows.count)
            }
        } catch SpriteSheetError.rowCountMismatch(let found, _) {
            throw multiRowError(path, rows: found)
        } catch SpriteSheetError.noBackground {
            throw CLIError(noBackgroundMessage(path))
        } catch SpriteSheetError.noFrames {
            throw CLIError("no frames found in '\(path)'")
        }
    }

    private static func multiRowError(_ path: String, rows: Int) -> CLIError {
        CLIError("'\(path)' has \(rows) rows; use import-sheet for a sheet with all actions")
    }
}

/// JSON string literals for output lines whose keys are written in a fixed order.
enum JSONText {
    /// `text` as a JSON string literal, encoded by `JSONSerialization` (quotes, backslashes and control
    /// characters escaped; other characters kept as UTF-8).
    static func string(_ text: String) -> String {
        let options: JSONSerialization.WritingOptions = [.fragmentsAllowed, .withoutEscapingSlashes]
        // A Swift String always serializes; the fallback only satisfies the throwing signature.
        guard let data = try? JSONSerialization.data(withJSONObject: text, options: options) else { return "\"\"" }
        return String(decoding: data, as: UTF8.self)
    }
}

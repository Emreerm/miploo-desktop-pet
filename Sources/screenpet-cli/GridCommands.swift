import Foundation
import ScreenPetCore

/// `import-sheet`: imports every action of a grid sprite sheet, one action per row.
extension CLI {
    /// Validates all arguments and processes the whole sheet before writing anything, then saves through
    /// `GridImporter.save`: one line per row (an action that cannot be saved is `saved:false` and the others
    /// still are), then one `{"action":…,"kept":true}` line per action stored before and not replaced.
    static func importSheet(_ raw: [String]) throws {
        let args = try Arguments(raw, options: ["rows", "preview-dir", "root"], repeatable: ["exclude"])
        let imagePath = try args.positionals("image")[0]
        let rows = try args.value("rows").map(Parse.rowList) ?? PetAction.gridOrder
        let exclusions = try Parse.gridExclusions(args.allValues("exclude"), rows: rows)
        let previewDir = args.value("preview-dir")
        if let previewDir, previewDir.trimmingCharacters(in: .whitespaces).isEmpty {
            throw CLIError("--preview-dir must not be empty")
        }

        let gridRows = try processGrid(try readImage(imagePath), rows: rows, path: imagePath)
        let plans = try gridRows.map { try GridRowPlan($0, excludeText: exclusions[$0.action]) }
        try writeGridPreviews(previewDir, plans: plans)

        let store = PetStore(root: args.root)
        let excluded = Dictionary(plans.map { ($0.row.action, $0.excluded) }, uniquingKeysWith: { first, _ in first })
        var writeErrors: [PetAction: String] = [:]
        let outcome = GridImporter.save(gridRows, excluded: excluded, to: store) { action, error in
            writeErrors[action] = message(for: error)
        }
        for plan in plans {
            print(plan.line(saved: outcome.saved.contains(plan.row.action), writeError: writeErrors[plan.row.action]))
        }
        for action in outcome.kept {
            print("{\"action\":\"\(action.rawValue)\",\"kept\":true}")
        }
        guard !outcome.saved.isEmpty else { throw CLIError("no action was saved") }
        store.postChanged()
    }

    // MARK: - Private

    private static func processGrid(_ source: RGBAImage, rows: [PetAction], path: String) throws -> [GridRow] {
        do {
            return try GridSheetProcessor.process(source, rows: rows)
        } catch SpriteSheetError.rowCountMismatch(let found, let expected) {
            throw CLIError("found \(found) rows, expected \(expected); pass --rows to name them")
        } catch SpriteSheetError.noBackground {
            throw CLIError(noBackgroundMessage(path))
        } catch SpriteSheetError.noFrames {
            throw CLIError("no frames found in '\(path)'")
        }
    }

    private static func writeGridPreviews(_ directory: String?, plans: [GridRowPlan]) throws {
        guard let directory else { return }
        let url = URL(fileURLWithPath: (directory as NSString).expandingTildeInPath, isDirectory: true)
        do {
            try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        } catch {
            throw CLIError("cannot create preview directory '\(directory)'")
        }
        for plan in plans {
            guard let sheet = plan.sheet else { continue }
            let path = url.appendingPathComponent("\(plan.row.action.rawValue).png").path
            try writePreview(path, frames: sheet.frames, excluded: plan.excluded)
        }
    }
}

/// One row of a grid sheet, checked and ready to save: its frames and exclusions, or why it cannot be saved.
private struct GridRowPlan {
    let row: GridRow
    let sheet: ProcessedSheet?
    let excluded: Set<Int>
    /// Why the row will not be saved; nil when it can be.
    let skipReason: String?

    /// Throws when `excludeText` names a frame outside the row: a bad argument, reported before any save.
    init(_ row: GridRow, excludeText: String?) throws {
        self.row = row
        if case .success(let processed) = row.result {
            sheet = processed
            excluded = try excludeText.map {
                try Parse.frameIndices($0, frameCount: processed.frames.count,
                                       option: "--exclude \(row.action.rawValue)")
            } ?? []
        } else {
            sheet = nil
            excluded = []
        }
        // Whether the row is saved is Core's rule (`GridImporter`); only the message text is the CLI's.
        switch GridImporter.skipReason(for: row, excluded: excluded) {
        case nil:
            skipReason = nil
        case .unreadableRow(let error):
            skipReason = Self.reason(for: error)
        case .tooFewFrames:
            skipReason = Parse.tooFewFramesMessage(frameCount: sheet?.frames.count ?? 0, excluded: excluded)
        case .saveFailed:
            // Never returned by `skipReason`; listed because the switch must be exhaustive.
            skipReason = "could not be saved"
        }
    }

    /// The row's JSON line once `GridImporter.save` ran: what was kept, or why it was not saved.
    func line(saved: Bool, writeError: String?) -> String {
        let action = row.action
        guard saved, let sheet else {
            return Self.failureLine(action, skipReason ?? writeError ?? "could not be saved")
        }
        let kept = sheet.frames.count - excluded.count
        return "{\"action\":\"\(action.rawValue)\",\"saved\":true,\"frames\":\(kept),"
            + "\"detected\":\(sheet.detectedCount),\"usedEqualSplit\":\(sheet.usedEqualSplit)}"
    }

    private static func failureLine(_ action: PetAction, _ reason: String) -> String {
        "{\"action\":\"\(action.rawValue)\",\"saved\":false,\"reason\":\(jsonString(reason))}"
    }

    private static func reason(for error: SpriteSheetError) -> String {
        switch error {
        case .noBackground: return "row has too little magenta (#FF00FF) background"
        case .noFrames: return "no frames found in row"
        // Never produced for a single row; listed because the switch must be exhaustive, and a `default`
        // would silently absorb any case added to SpriteSheetError later.
        case .rowCountMismatch(let found, let expected): return "found \(found) rows, expected \(expected)"
        }
    }

    /// A JSON string literal: quotes, backslashes and control characters escaped.
    private static func jsonString(_ text: String) -> String {
        var out = "\""
        for scalar in text.unicodeScalars {
            switch scalar {
            case "\"": out += "\\\""
            case "\\": out += "\\\\"
            case "\n": out += "\\n"
            case "\r": out += "\\r"
            case "\t": out += "\\t"
            case _ where scalar.value < 0x20: out += String(format: "\\u%04x", scalar.value)
            default: out.unicodeScalars.append(scalar)
            }
        }
        return out + "\""
    }
}

extension Parse {
    /// `--rows walk,idle`: known action names, at least one, no duplicates.
    static func rowList(_ text: String) throws -> [PetAction] {
        let names = text.components(separatedBy: ",").map { $0.trimmingCharacters(in: .whitespaces) }
        let rows = try names.map(action)
        guard Set(rows).count == rows.count else {
            throw CLIError("--rows must not name an action twice, got '\(text)'")
        }
        return rows
    }

    /// `--exclude walk:5,6`, repeatable, one action each: the unparsed 1-based frame list per action.
    /// Each action must be known and one of `rows`; frame numbers are checked once the row is processed.
    static func gridExclusions(_ values: [String], rows: [PetAction]) throws -> [PetAction: String] {
        var lists: [PetAction: String] = [:]
        for value in values {
            guard let colon = value.firstIndex(of: ":") else {
                throw CLIError("--exclude must look like <action>:<n,n,...>, got '\(value)'")
            }
            let action = try action(String(value[..<colon]).trimmingCharacters(in: .whitespaces))
            guard rows.contains(action) else {
                let names = rows.map(\.rawValue).joined(separator: ", ")
                throw CLIError("--exclude: '\(action.rawValue)' is not a row of this sheet (rows: \(names))")
            }
            guard lists[action] == nil else {
                throw CLIError("--exclude given more than once for '\(action.rawValue)'")
            }
            lists[action] = String(value[value.index(after: colon)...])
        }
        return lists
    }
}

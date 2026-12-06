import Foundation
import ScreenPetCore

/// A user-facing failure; `message` is printed as one line on stderr.
struct CLIError: Error {
    let message: String

    init(_ message: String) {
        self.message = message
    }
}

/// Hand-written parser for `positional... --option value --flag`. Unknown options are errors.
/// Options in `repeatable` may be given more than once; every other option at most once.
struct Arguments {
    private(set) var positionals: [String] = []
    private var values: [String: [String]] = [:]
    private var flags: Set<String> = []

    init(_ raw: [String], options: Set<String>, repeatable: Set<String> = [],
         flags allowedFlags: Set<String> = []) throws {
        var index = 0
        while index < raw.count {
            let arg = raw[index]
            index += 1
            guard arg.hasPrefix("--") else {
                positionals.append(arg)
                continue
            }
            let name = String(arg.dropFirst(2))
            if allowedFlags.contains(name) {
                flags.insert(name)
            } else if options.contains(name) || repeatable.contains(name) {
                guard index < raw.count, !raw[index].hasPrefix("--") else {
                    throw CLIError("missing value for --\(name)")
                }
                guard values[name] == nil || repeatable.contains(name) else {
                    throw CLIError("--\(name) given more than once")
                }
                values[name, default: []].append(raw[index])
                index += 1
            } else {
                throw CLIError("unknown option \(arg)")
            }
        }
        if values["root"] != nil {
            if values["pet"] != nil { throw CLIError("--root and --pet cannot be combined") }
            if values["library"] != nil { throw CLIError("--root and --library cannot be combined") }
        }
    }

    func value(_ name: String) -> String? {
        values[name]?.first
    }

    /// Every value of a repeatable option, in the order given.
    func allValues(_ name: String) -> [String] {
        values[name] ?? []
    }

    func required(_ name: String) throws -> String {
        guard let value = value(name) else { throw CLIError("missing required option --\(name)") }
        return value
    }

    func flag(_ name: String) -> Bool {
        flags.contains(name)
    }

    /// Exactly `count` positional arguments, described by `names` in the error message.
    func positionals(_ names: String...) throws -> [String] {
        guard positionals.count == names.count else {
            let expected = names.isEmpty ? "no arguments" : names.map { "<\($0)>" }.joined(separator: " ")
            throw CLIError("expected \(expected), got \(positionals.count) argument(s)")
        }
        return positionals
    }

    /// The library at `--library`, otherwise the app's.
    var library: PetLibrary {
        PetLibrary(root: value("library").map(Self.directory) ?? PetLibrary.defaultRoot)
    }

    /// The pet a command works on: the folder at `--root`; otherwise, in `library`, the pet named by `--pet`
    /// (`PetName.match`: the exact name, else the one pet matching ignoring case) or else the default pet, which
    /// `forWriting` creates when the library has none. `nil` only when reading a library with no pets; nothing is
    /// created on disk then.
    func target(forWriting: Bool) throws -> PetTarget? {
        if let path = value("root") { return .folder(PetStore(root: Self.directory(path))) }
        let library = self.library
        return try LibraryCall.run {
            guard let name = value("pet") else {
                return try PetTarget.resolve(in: library, named: nil, createIfNone: forWriting)
            }
            return .pet(library, try Self.pet(named: name, in: library))
        }
    }

    /// Fails at once when `--pet` names no pet; reads only. Import commands call it before reading the image.
    func requireNamedPetExists() throws {
        guard value("root") == nil, let name = value("pet") else { return }
        let library = self.library
        _ = try LibraryCall.run { try Self.pet(named: name, in: library) }
    }

    /// Runs `body` through `target.write`: in a library under the lock, and only while the index still lists the
    /// pet. A pet removed since it was resolved fails with one line, and nothing is written or re-created.
    /// `--root` writes without a library or its lock. Errors of `body` itself pass through unchanged.
    func write<T>(to target: PetTarget, _ body: (PetStore) throws -> T) throws -> T {
        do {
            return try target.write(body)
        } catch PetLibraryError.unknownPet {
            throw CLIError("the pet '\(target.record?.name ?? "")' was removed; nothing was saved")
        } catch let error as PetLibraryError {
            throw CLIError(LibraryCall.message(for: error))
        } catch let error as FileLockError {
            throw CLIError(LibraryCall.message(for: error))
        }
    }

    private static func pet(named name: String, in library: PetLibrary) throws -> PetRecord {
        let found: PetRecord?
        do {
            found = try library.pet(named: name)
        } catch PetLibraryError.ambiguousName(let names) {
            throw CLIError("the name '\(name)' matches more than one pet: \(names.joined(separator: ", ")); "
                + "type the name exactly")
        }
        if let found { return found }
        let names = try library.pets().map(\.name)
        throw CLIError(names.isEmpty
            ? "no pet named '\(name)'; there are no pets yet"
            : "no pet named '\(name)'; pets: \(names.joined(separator: ", "))")
    }

    private static func directory(_ path: String) -> URL {
        URL(fileURLWithPath: (path as NSString).expandingTildeInPath, isDirectory: true)
    }
}

/// Validation of option values at the CLI boundary.
enum Parse {
    static func action(_ text: String) throws -> PetAction {
        guard let action = PetAction(rawValue: text) else {
            let known = PetAction.allCases.map(\.rawValue).joined(separator: ", ")
            throw CLIError("unknown action '\(text)' (expected one of: \(known))")
        }
        return action
    }

    static func positiveInt(_ text: String, option: String) throws -> Int {
        guard let value = Int(text), value >= 1 else {
            throw CLIError("\(option) must be an integer >= 1, got '\(text)'")
        }
        return value
    }

    static func scale(_ text: String) throws -> Double {
        guard let value = Double(text), value.isFinite, value > 0 else {
            throw CLIError("--scale must be a number > 0, got '\(text)'")
        }
        return value
    }

    /// The single CLI check of the Core minimum, used by `import` and `exclude`.
    static func requireEnoughFrames(frameCount: Int, excluded: Set<Int>) throws {
        guard PetStore.keepsEnoughFrames(frameCount: frameCount, excluded: excluded) else {
            throw CLIError(tooFewFramesMessage(frameCount: frameCount, excluded: excluded))
        }
    }

    static func tooFewFramesMessage(frameCount: Int, excluded: Set<Int>) -> String {
        "at least \(PetStore.minimumKeptFrames) frames must stay visible; \(frameCount) found, "
            + "\(excluded.count) excluded"
    }

    /// Parses a 1-based list like "2,7" into 0-based indices. An empty string selects nothing.
    /// Every index must lie in 1...frameCount, and at least `PetStore.minimumKeptFrames` must stay visible.
    static func frameList(_ text: String, frameCount: Int, option: String) throws -> Set<Int> {
        let indices = try frameIndices(text, frameCount: frameCount, option: option)
        try requireEnoughFrames(frameCount: frameCount, excluded: indices)
        return indices
    }

    /// `frameList` without the minimum-kept check: every index must lie in 1...frameCount.
    static func frameIndices(_ text: String, frameCount: Int, option: String) throws -> Set<Int> {
        let trimmed = text.trimmingCharacters(in: .whitespaces)
        guard !trimmed.isEmpty else { return [] }
        var indices = Set<Int>()
        for part in trimmed.components(separatedBy: ",") {
            let item = part.trimmingCharacters(in: .whitespaces)
            guard let number = Int(item), (1...frameCount).contains(number) else {
                throw CLIError("\(option): '\(item)' is not a frame number between 1 and \(frameCount)")
            }
            indices.insert(number - 1)
        }
        return indices
    }
}

import Foundation
import ScreenPetCore

/// `pets` and `add-pet`: the pets of the library at `--library` (or the app's).
extension CLI {
    /// One line per pet, in library order: its name, whether it is hidden and its imported actions in grid
    /// order. A pet whose manifest cannot be read gets `"actions":[],"error":"unreadable"`; the others follow.
    static func pets(_ raw: [String]) throws {
        let args = try Arguments(raw, options: ["library"])
        _ = try args.positionals()
        let library = args.library
        let records = try LibraryCall.run { try library.pets() }
        for record in records {
            print(petLine(record, store: library.store(for: record.id)))
        }
    }

    /// Adds an empty pet named exactly as given (trimmed) and prints the stored name.
    static func addPet(_ raw: [String]) throws {
        let args = try Arguments(raw, options: ["library"])
        let name = try args.positionals("name")[0]
        let library = args.library
        let record: PetRecord
        do {
            record = try library.addPet(named: name)
        } catch PetLibraryError.invalidName(.duplicate) {
            throw CLIError("a pet named '\(PetName.normalized(name))' already exists")
        } catch {
            throw CLIError(LibraryCall.message(for: error))
        }
        print("{\"name\":\(JSONText.string(record.name)),\"added\":true}")
    }

    // MARK: - Private

    private static func petLine(_ record: PetRecord, store: PetStore) -> String {
        let head = "{\"name\":\(JSONText.string(record.name)),\"hidden\":\(record.hidden),\"actions\":"
        guard let manifest = try? store.loadManifest() else {
            return head + "[],\"error\":\"unreadable\"}"
        }
        let actions = PetAction.gridOrder
            .filter { manifest.actions[$0.rawValue] != nil }
            .map { JSONText.string($0.rawValue) }
        return head + "[\(actions.joined(separator: ","))]}"
    }
}

/// Runs library calls and turns whatever they throw into one user-facing line.
enum LibraryCall {
    /// `CLIError`s thrown by `body` pass through unchanged.
    static func run<T>(_ body: () throws -> T) throws -> T {
        do {
            return try body()
        } catch let error as CLIError {
            throw error
        } catch {
            throw CLIError(message(for: error))
        }
    }

    static func message(for error: Error) -> String {
        switch error {
        case let error as PetLibraryError:
            return message(for: error)
        case FileLockError.timedOut:
            return "the pet library is busy; try again"
        case FileLockError.openFailed(let code), FileLockError.lockFailed(let code):
            return "the pet library is busy or cannot be locked: \(describe(errno: code))"
        case let error as CocoaError where isReadError(error):
            return "the pet library could not be read: \(systemReason(error))"
        default:
            return "the pet library could not be written: \(systemReason(error))"
        }
    }

    // MARK: - Private

    private static func message(for error: PetLibraryError) -> String {
        switch error {
        case .invalidName(.empty), .invalidName(.tooLong):
            return "the name must be 1-\(PetName.maxLength) characters"
        case .invalidName(.duplicate):
            return "a pet with that name already exists"
        case .invalidName(.invalidCharacters):
            return "the name contains characters that cannot be used"
        case .limitReached(let maximum):
            return "at most \(maximum) pets"
        // Commands that write map this to a line naming the pet (`Arguments.write`); kept as a fallback.
        case .unknownPet:
            return "that pet no longer exists"
        // `Arguments` names the typed name in its own line; kept as a fallback.
        case .ambiguousName(let names):
            return "the name matches more than one pet: \(names.joined(separator: ", ")); type the name exactly"
        case .trashFailed:
            return "the pet could not be moved to the Trash"
        case .unsupportedVersion(let version):
            return "the pet library was written by a newer version of Screen Pet (version \(version)); "
                + "update Screen Pet"
        }
    }

    private static func isReadError(_ error: CocoaError) -> Bool {
        (CocoaError.Code.fileReadUnknown.rawValue..<CocoaError.Code.fileWriteUnknown.rawValue)
            .contains(error.code.rawValue)
    }

    /// The POSIX reason when there is one ("Permission denied"), otherwise the error's own description.
    private static func systemReason(_ error: Error) -> String {
        let nsError = error as NSError
        if nsError.domain == NSPOSIXErrorDomain {
            return describe(errno: Int32(nsError.code))
        }
        if let underlying = nsError.userInfo[NSUnderlyingErrorKey] as? NSError, underlying.domain == NSPOSIXErrorDomain {
            return describe(errno: Int32(underlying.code))
        }
        return nsError.localizedDescription
    }

    private static func describe(errno code: Int32) -> String {
        String(cString: strerror(code))
    }
}

import Foundation
import ScreenPetCore

let usage = "usage: screenpet-cli <import|import-sheet|exclude|prompt|status|remove|pets|add-pet> [options] "
    + "[--root <dir>] [--pet <name>] [--library <dir>]"

/// One line on stderr, prefixed with the tool name.
func fail(_ message: String) -> Never {
    let line = message.replacingOccurrences(of: "\n", with: " ")
    FileHandle.standardError.write(Data("screenpet-cli: \(line)\n".utf8))
    exit(1)
}

func message(for error: Error) -> String {
    switch error {
    case let error as CLIError:
        return error.message
    case PetStoreError.corruptManifest:
        return "pet.json is corrupt; re-import an action to repair it"
    case PetStoreError.tooFewFrames:
        return "at least \(PetStore.minimumKeptFrames) frames must stay visible"
    case PetStoreError.missingFrame(let name):
        return "pet folder is missing \(name); re-import the action"
    case ImageError.unreadable(let path):
        return "cannot read image '\(path)'"
    case ImageError.unwritable(let path):
        return "cannot write '\(path)'"
    default:
        return error.localizedDescription
    }
}

let arguments = Array(CommandLine.arguments.dropFirst())
guard let command = arguments.first else { fail(usage) }
let rest = Array(arguments.dropFirst())

do {
    switch command {
    case "import": try CLI.importAction(rest)
    case "import-sheet": try CLI.importSheet(rest)
    case "exclude": try CLI.exclude(rest)
    case "prompt": try CLI.prompt(rest)
    case "status": try CLI.status(rest)
    case "remove": try CLI.remove(rest)
    case "pets": try CLI.pets(rest)
    case "add-pet": try CLI.addPet(rest)
    default: fail("unknown command '\(command)'; \(usage)")
    }
} catch {
    fail(message(for: error))
}

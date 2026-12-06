import AppKit
import ScreenPetCore
import UniformTypeIdentifiers

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private let store = PetStore(root: PetStore.defaultRoot)
    private var petController: PetController?
    private var statusMenu: StatusMenu?

    func applicationDidFinishLaunching(_ notification: Notification) {
        let controller = PetController(store: store)
        petController = controller
        controller.start()
        statusMenu = StatusMenu(store: store) { [weak self] in self?.importSpriteSheet() }
    }

    func applicationWillTerminate(_ notification: Notification) {
        petController?.stop()
    }
}

// MARK: - Import (temporary: Task 10 replaces this with the import window)

extension AppDelegate {
    private enum ImportFailure: Error {
        case unreadable, noBackground, noFrames, saveFailed

        var messageKey: L10n.Key {
            switch self {
            case .unreadable: return .importErrorUnreadable
            case .noBackground: return .importErrorNoBackground
            case .noFrames: return .importErrorNoFrames
            case .saveFailed: return .importErrorSaveFailed
            }
        }
    }

    /// Asks for an image and imports it as the walk action.
    func importSpriteSheet() {
        NSApp.activate()
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.image]
        panel.allowsMultipleSelection = false
        panel.canChooseDirectories = false
        panel.message = L10n.string(.importPanelMessage)
        panel.prompt = L10n.string(.importPanelButton)
        guard panel.runModal() == .OK, let url = panel.url else { return }

        do {
            try importWalk(from: url)
            store.postChanged()
        } catch let failure as ImportFailure {
            showImportAlert(failure)
        } catch {
            showImportAlert(.saveFailed)
        }
    }

    private func importWalk(from url: URL) throws {
        guard let source = try? RGBAImage(contentsOf: url) else { throw ImportFailure.unreadable }
        let sheet: ProcessedSheet
        do {
            sheet = try SpriteSheetProcessor.process(source)
        } catch SpriteSheetError.noBackground {
            throw ImportFailure.noBackground
        } catch {
            throw ImportFailure.noFrames
        }
        do {
            try store.saveAction(.walk, source: source, frames: sheet.frames,
                                 excluded: [], scale: 1, frameCountHint: nil)
        } catch {
            throw ImportFailure.saveFailed
        }
    }

    private func showImportAlert(_ failure: ImportFailure) {
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = L10n.string(.importFailedTitle)
        alert.informativeText = L10n.string(failure.messageKey)
        alert.addButton(withTitle: L10n.string(.ok))
        alert.runModal()
    }
}

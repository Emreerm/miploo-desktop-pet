import AppKit
import ScreenPetCore

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private let store = PetStore(root: PetStore.defaultRoot)
    private let launchOptions = LaunchOptions(arguments: CommandLine.arguments)
    private var petController: PetController?
    private var statusMenu: StatusMenu?
    private lazy var importWindow = ImportWindowController(store: store,
                                                           appearanceOverride: launchOptions.appearance)

    func applicationDidFinishLaunching(_ notification: Notification) {
        let controller = PetController(store: store)
        petController = controller
        controller.start()
        statusMenu = StatusMenu(store: store) { [weak self] in self?.importWindow.show() }
        if launchOptions.opensImport {
            importWindow.show(loading: launchOptions.importURL)
        }
    }

    func applicationWillTerminate(_ notification: Notification) {
        petController?.stop()
    }
}

/// `--open-import [path]` opens the import window at launch and, with a path, loads that file.
/// `--appearance dark|light` forces the import window's appearance.
struct LaunchOptions {
    let opensImport: Bool
    let importURL: URL?
    let appearance: NSAppearance?

    init(arguments: [String]) {
        let rest = Array(arguments.dropFirst())
        let importIndex = rest.firstIndex(of: "--open-import")
        opensImport = importIndex != nil
        importURL = importIndex.flatMap { index in
            let next = index + 1
            guard rest.indices.contains(next), !rest[next].hasPrefix("--") else { return nil }
            return URL(fileURLWithPath: (rest[next] as NSString).expandingTildeInPath)
        }
        let appearanceIndex = rest.firstIndex(of: "--appearance").map { $0 + 1 }
        switch appearanceIndex.flatMap({ rest.indices.contains($0) ? rest[$0] : nil }) {
        case "dark": appearance = NSAppearance(named: .darkAqua)
        case "light": appearance = NSAppearance(named: .aqua)
        default: appearance = nil
        }
    }
}

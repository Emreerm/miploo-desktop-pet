import AppKit
import ScreenPetCore

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private let library = PetLibrary(root: PetLibrary.defaultRoot)
    private let launchOptions = LaunchOptions(arguments: CommandLine.arguments)
    private var coordinator: PetCoordinator?
    private var statusMenu: StatusMenu?
    private var tour: TourController?
    /// Tells the coordinator and the import window about pet folders added or removed outside the app.
    private let watcher = LibraryWatcher(root: PetLibrary.defaultRoot)
    /// Reads the library each time it opens, so migrations and command-line changes made since launch count.
    /// Opening it with no pets creates "Pet 1".
    private lazy var importWindow = ImportWindowController(
        library: library,
        requests: launchOptions.importRequests,
        appearanceOverride: launchOptions.appearance
    )

    func applicationDidFinishLaunching(_ notification: Notification) {
        Settings.shared.applyLanguage()
        AppResources.registerFonts()
        let coordinator = PetCoordinator(library: library, demo: launchOptions.demo,
                                         presenceDemo: launchOptions.presenceDemo, demoMeet: launchOptions.demoMeet)
        self.coordinator = coordinator
        coordinator.start()
        watcher.start()
        // Opening the import window from the menu ends a running tour, as the card's Import… does.
        let menu = StatusMenu(library: library) { [weak self] in
            self?.tour?.skip()
            self?.importWindow.show()
        }
        statusMenu = menu
        let tour = makeTour(coordinator: coordinator, menu: menu)
        if launchOptions.opensImport {
            importWindow.show(loading: launchOptions.importURL)
        } else if launchOptions.demoTour {
            tour.start(fromMenu: true)
        } else {
            tour.startIfFirstLaunch()
        }
    }

    /// The tour, its card under the paw and its menu items. After `coordinator.start()`, whose first reload
    /// migrates and repairs the library, so the launch decision reads the repaired index.
    private func makeTour(coordinator: PetCoordinator, menu: StatusMenu) -> TourController {
        let card = TourCard(anchor: { [weak menu] in menu?.buttonScreenFrame },
                            onCopyPrompt: { [weak menu] in menu?.copyGridPrompt() })
        let tour = TourController(library: library, coordinator: coordinator, card: card,
                                  persists: !launchOptions.demoTour) { [weak self] in self?.importWindow.show() }
        coordinator.tour = tour
        menu.tourHooks = StatusMenu.TourHooks(
            // Opening the menu steps the tour, so a guide that never appeared is given up before it is drawn.
            isRunning: { [weak tour] in
                tour?.pump()
                return tour?.isRunning ?? false
            },
            show: { [weak tour] in tour?.start(fromMenu: true) },
            skip: { [weak tour] in tour?.skip() }
        )
        self.tour = tour
        return tour
    }

    /// Unsaved work in the import window is asked about first; Cancel keeps the app running.
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        importWindow.terminationReply { sender.reply(toApplicationShouldTerminate: $0) }
    }

    func applicationWillTerminate(_ notification: Notification) {
        watcher.stop()
        coordinator?.stop()
    }
}

/// `--open-import [path]` opens the import window at launch and, with a path, loads that file.
/// `--appearance dark|light` forces the import window's appearance.
/// For checking the import window without a mouse (each needs `--open-import` and runs once;
/// none deletes, saves or hides anything on its own):
/// `--import-pet <name>` selects that pet (matched ignoring case) instead of the last selected one;
/// `--import-rename [text]` opens the selected pet's name for editing; `text`, when given, is placed in the field and
/// checked against the name rules at once. Like typed text, it is saved if Return or focus loss commits a valid name;
/// `--import-confirm-delete` shows the delete question for the selected pet (neither button deletes);
/// `--import-confirm-discard` shows the unsaved-changes question when there is unsaved work (neither button acts).
/// `--demo-drop <points>`, `--demo-hover <seconds>` and `--demo-speech <text>` trigger a reaction once at launch on the
/// default pet (see `PetDemo`).
/// `--demo-away <seconds>` counts the user as away from that many seconds after launch until `--demo-back <seconds>`
/// after launch (never back without it), instead of the system's idle time; `--demo-hour <0-23>` fixes the local
/// hour; `--demo-meet` starts the first two shown pets 300 points apart, facing each other (see `PresenceDemo`).
/// `--demo-tour` starts the first-run tour as Show Tour does, whatever `tourSeen` says, and writes no setting.
struct LaunchOptions {
    let opensImport: Bool
    let importURL: URL?
    let appearance: NSAppearance?
    let demo: PetDemo
    let presenceDemo: PresenceDemo
    let demoMeet: Bool
    let demoTour: Bool
    let importRequests: ImportLaunchRequests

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
        importRequests = ImportLaunchRequests(
            petName: Self.value(after: "--import-pet", in: rest),
            rename: rest.contains("--import-rename"),
            renameText: Self.value(after: "--import-rename", in: rest),
            confirmDelete: rest.contains("--import-confirm-delete"),
            confirmDiscard: rest.contains("--import-confirm-discard")
        )
        demo = PetDemo(dropHeight: Self.number(after: "--demo-drop", in: rest),
                       hoverSeconds: Self.number(after: "--demo-hover", in: rest),
                       speechText: Self.value(after: "--demo-speech", in: rest))
        presenceDemo = PresenceDemo(awayAfter: Self.number(after: "--demo-away", in: rest),
                                    backAfter: Self.number(after: "--demo-back", in: rest),
                                    hour: Self.number(after: "--demo-hour", in: rest))
        demoMeet = rest.contains("--demo-meet")
        demoTour = rest.contains("--demo-tour")
    }

    /// The argument after `flag`, unless it is another flag.
    private static func value(after flag: String, in arguments: [String]) -> String? {
        guard let index = arguments.firstIndex(of: flag), arguments.indices.contains(index + 1),
              !arguments[index + 1].hasPrefix("--") else { return nil }
        return arguments[index + 1]
    }

    private static func number(after flag: String, in arguments: [String]) -> Double? {
        guard let index = arguments.firstIndex(of: flag), arguments.indices.contains(index + 1) else { return nil }
        return Double(arguments[index + 1])
    }
}

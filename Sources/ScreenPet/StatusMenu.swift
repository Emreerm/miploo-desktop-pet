import AppKit
import os
import ScreenPetCore

/// The paw in the menu bar and its menu. Items are rebuilt every time the menu opens,
/// so check marks and titles reflect changes made elsewhere (the CLI, System Settings, the import window).
/// With two or more pets, or any pet hidden on its own, a Pets section lists them; with two or more the
/// hide item reads "Hide All Pets".
@MainActor
final class StatusMenu: NSObject, NSMenuDelegate {
    /// Order in Copy Prompt: the grid sheet's row order, as in the import window. Walk, the only required
    /// action, comes first.
    private static let promptOrder: [PetAction] = PetAction.gridOrder
    private static let copiedFeedbackDuration: Duration = .seconds(1)

    private enum PromptRequest {
        /// The one image holding every action; that prompt is always complete.
        case grid
        case action(PetAction, fullRequested: Bool)
    }

    /// The first-run tour as the menu sees it: whether one runs (asked when the menu opens), Show and Skip.
    struct TourHooks {
        let isRunning: () -> Bool
        let show: () -> Void
        let skip: () -> Void
    }

    /// What one pet item does when chosen.
    private struct PetToggle {
        let id: String
        let hide: Bool
    }

    private let library: PetLibrary
    private let settings = Settings.shared
    private let logger = Logger(subsystem: "com.emreerim.ScreenPet", category: "menu")
    private let onImport: () -> Void
    private let statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    private let menu = NSMenu()
    /// Increments on every copy so an older feedback timer does not restore the icon early.
    private var feedbackGeneration = 0
    /// Set once the tour exists; without it the menu has no tour items.
    var tourHooks: TourHooks?

    init(library: PetLibrary, onImport: @escaping () -> Void) {
        self.library = library
        self.onImport = onImport
        super.init()
        statusItem.button?.image = Self.symbol("pawprint.fill", label: "Screen Pet")
        menu.delegate = self
        menu.autoenablesItems = false
        statusItem.menu = menu
        rebuild()
    }

    nonisolated func menuNeedsUpdate(_ menu: NSMenu) {
        MainActor.assumeIsolated { rebuild() }
    }

    // MARK: - Building

    private func rebuild() {
        menu.removeAllItems()
        let pets: [PetRecord]
        var libraryUnreadable = false
        do {
            pets = try library.pets()
        } catch {
            logger.error("Could not read the pet library: \(String(describing: error), privacy: .public)")
            pets = []
            libraryUnreadable = true
        }
        let defaultStore = pets.first.map { library.store(for: $0.id) }
        let tourRunning = tourHooks?.isRunning() ?? false
        if tourRunning {
            menu.addItem(item(L10n.string(.skipTour), symbol: "forward.end", action: #selector(skipTour)))
            menu.addItem(.separator())
        }
        menu.addItem(item(.importSpriteSheet, symbol: "square.and.arrow.down", action: #selector(importSheet)))
        menu.addItem(.separator())
        menu.addItem(submenuItem(.copyPrompt, symbol: "doc.on.clipboard", submenu: promptMenu(store: defaultStore)))
        menu.addItem(submenuItem(.petSize, symbol: "arrow.up.left.and.arrow.down.right", submenu: sizeMenu()))
        menu.addItem(speechBubblesItem())
        menu.addItem(submenuItem(.language, symbol: "globe", submenu: languageMenu()))
        // A lone pet hidden on its own still needs its item, or it could never be shown again.
        if pets.count >= 2 || pets.contains(where: \.hidden) {
            menu.addItem(.separator())
            addPetsSection(pets)
        }
        menu.addItem(visibilityItem(severalPets: pets.count >= 2))
        if libraryUnreadable {
            let notice = NSMenuItem(title: text(.petLibraryUnreadable), action: nil, keyEquivalent: "")
            notice.isEnabled = false
            menu.addItem(notice)
        }
        menu.addItem(.separator())
        menu.addItem(launchAtLoginItem())
        if tourHooks != nil {
            // Always listed; while a tour runs, Skip Tour at the top ends it instead.
            let showTour = item(L10n.string(.showTour), symbol: "sparkles", action: #selector(showTour))
            showTour.isEnabled = !tourRunning
            menu.addItem(showTour)
        }
        menu.addItem(.separator())
        let quit = item(.quit, action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        quit.target = NSApp
        menu.addItem(quit)
    }

    /// Check marks show what the default pet has imported.
    private func promptMenu(store: PetStore?) -> NSMenu {
        let submenu = NSMenu()
        submenu.autoenablesItems = false
        let imported = importedActions(in: store)
        let grid = item(.copyPromptGrid, action: #selector(copyPrompt(_:)))
        grid.representedObject = PromptRequest.grid
        submenu.addItem(grid)
        submenu.addItem(.separator())
        for action in Self.promptOrder {
            let primary = item(action.titleKey, action: #selector(copyPrompt(_:)))
            primary.representedObject = PromptRequest.action(action, fullRequested: false)
            primary.state = imported.contains(action) ? .on : .off

            // Shown in place of the primary item while Option is held.
            let full = NSMenuItem(title: "\(text(action.titleKey)) \(text(.fullPromptSuffix))",
                                  action: #selector(copyPrompt(_:)), keyEquivalent: "")
            full.target = self
            full.representedObject = PromptRequest.action(action, fullRequested: true)
            full.state = primary.state
            full.keyEquivalentModifierMask = .option
            full.isAlternate = true

            submenu.addItem(primary)
            submenu.addItem(full)
            if action == .walk {
                submenu.addItem(.separator())
            }
        }
        submenu.addItem(.separator())
        let hint = NSMenuItem(title: text(.copyPromptHint), action: nil, keyEquivalent: "")
        hint.isEnabled = false
        submenu.addItem(hint)
        return submenu
    }

    private func sizeMenu() -> NSMenu {
        let submenu = NSMenu()
        submenu.autoenablesItems = false
        for size in PetSize.allCases {
            let sizeItem = item(size.titleKey, action: #selector(chooseSize(_:)))
            sizeItem.representedObject = size
            sizeItem.state = settings.petSize == size ? .on : .off
            submenu.addItem(sizeItem)
        }
        return submenu
    }

    /// Each language named in itself; the check mark is on the stored choice.
    private func languageMenu() -> NSMenu {
        let submenu = NSMenu()
        submenu.autoenablesItems = false
        for language in AppLanguage.allCases {
            let languageItem = NSMenuItem(title: language.displayName(), action: #selector(chooseLanguage(_:)),
                                          keyEquivalent: "")
            languageItem.target = self
            languageItem.representedObject = language
            languageItem.state = settings.language == language ? .on : .off
            submenu.addItem(languageItem)
        }
        return submenu
    }

    /// One item per pet, titled with its name as typed; checked while the pet is not hidden on its own.
    private func addPetsSection(_ pets: [PetRecord]) {
        menu.addItem(NSMenuItem.sectionHeader(title: text(.menuPets)))
        for pet in pets {
            // Plain title: no format string and no key equivalent, whatever the name contains.
            let petItem = NSMenuItem(title: pet.name, action: #selector(togglePet(_:)), keyEquivalent: "")
            petItem.target = self
            petItem.state = pet.hidden ? .off : .on
            petItem.representedObject = PetToggle(id: pet.id, hide: !pet.hidden)
            menu.addItem(petItem)
        }
    }

    private func visibilityItem(severalPets: Bool) -> NSMenuItem {
        switch (settings.isHidden, severalPets) {
        case (true, false): return item(.showPet, symbol: "eye", action: #selector(toggleHidden))
        case (false, false): return item(.hidePet, symbol: "eye.slash", action: #selector(toggleHidden))
        case (true, true): return item(.showAllPets, symbol: "eye", action: #selector(toggleHidden))
        case (false, true): return item(.hideAllPets, symbol: "eye.slash", action: #selector(toggleHidden))
        }
    }

    private func speechBubblesItem() -> NSMenuItem {
        let bubblesItem = item(.speechBubbles, symbol: "text.bubble", action: #selector(toggleSpeechBubbles))
        bubblesItem.state = settings.speechBubbles ? .on : .off
        return bubblesItem
    }

    private func launchAtLoginItem() -> NSMenuItem {
        let loginItem = item(.launchAtLogin, action: #selector(toggleLaunchAtLogin))
        let state = settings.launchAtLogin
        loginItem.state = state == .on ? .on : .off
        loginItem.isEnabled = state != .unavailable
        return loginItem
    }

    // MARK: - Actions

    @objc private func importSheet() {
        onImport()
    }

    @objc private func copyPrompt(_ sender: NSMenuItem) {
        guard let request = sender.representedObject as? PromptRequest else { return }
        let prompt: String
        switch request {
        case .grid:
            copyGridPrompt()
            return
        case let .action(action, fullRequested):
            let store = (try? library.defaultPet(createIfNone: false)).flatMap { $0 }.map { library.store(for: $0.id) }
            prompt = Prompts.menuPrompt(for: action, hasImportedActions: !importedActions(in: store).isEmpty,
                                        fullRequested: fullRequested || NSEvent.modifierFlags.contains(.option))
        }
        copy(prompt)
    }

    /// What All Actions (One Image) copies, with the same feedback; also the tour card's Copy Prompt.
    func copyGridPrompt() {
        copy(Prompts.grid)
    }

    private func copy(_ prompt: String) {
        let pasteboard = NSPasteboard.general
        pasteboard.clearContents()
        pasteboard.setString(prompt, forType: .string)
        showCopiedFeedback()
    }

    /// The paw's frame on screen, for the tour card; nil while the status item is not shown.
    var buttonScreenFrame: NSRect? {
        guard let button = statusItem.button, let window = button.window else { return nil }
        return window.convertToScreen(button.convert(button.bounds, to: nil))
    }

    @objc private func showTour() {
        tourHooks?.show()
    }

    @objc private func skipTour() {
        tourHooks?.skip()
    }

    @objc private func chooseSize(_ sender: NSMenuItem) {
        guard let size = sender.representedObject as? PetSize else { return }
        settings.petSize = size
    }

    /// Applies at once: the menu is rebuilt when it next opens, and the change notification updates the rest.
    @objc private func chooseLanguage(_ sender: NSMenuItem) {
        guard let language = sender.representedObject as? AppLanguage else { return }
        settings.language = language
    }

    /// Writes off the main thread: the library waits for its file lock. The library's change notification
    /// updates the pets; on failure nothing changes and the menu shows the real state when next opened.
    @objc private func togglePet(_ sender: NSMenuItem) {
        guard let toggle = sender.representedObject as? PetToggle else { return }
        let handle = LibraryHandle(library: library)
        let logger = logger
        DispatchQueue.global(qos: .userInitiated).async {
            do {
                try handle.library.setHidden(toggle.hide, for: toggle.id)
            } catch {
                logger.error("Could not change pet visibility: \(String(describing: error), privacy: .public)")
            }
        }
    }

    @objc private func toggleHidden() {
        settings.isHidden.toggle()
    }

    @objc private func toggleSpeechBubbles() {
        settings.speechBubbles.toggle()
    }

    @objc private func toggleLaunchAtLogin() {
        settings.setLaunchAtLogin(settings.launchAtLogin != .on)
    }

    // MARK: - Helpers

    /// Swaps the paw for a check mark briefly; no alert and no focus change.
    private func showCopiedFeedback() {
        feedbackGeneration += 1
        let generation = feedbackGeneration
        statusItem.button?.image = Self.symbol("checkmark", label: "Screen Pet")
        Task { @MainActor [weak self] in
            try? await Task.sleep(for: Self.copiedFeedbackDuration)
            guard let self, self.feedbackGeneration == generation else { return }
            self.statusItem.button?.image = Self.symbol("pawprint.fill", label: "Screen Pet")
        }
    }

    /// A corrupt pet store, or no pet at all, counts as nothing imported, so the menu keeps working.
    private func importedActions(in store: PetStore?) -> Set<PetAction> {
        let keys = (try? store?.loadManifest())?.actions.keys
        return Set(keys?.compactMap(PetAction.init(rawValue:)) ?? [])
    }

    private func item(_ key: L10n.Key, symbol: String? = nil, action: Selector, keyEquivalent: String = "") -> NSMenuItem {
        item(text(key), symbol: symbol, action: action, keyEquivalent: keyEquivalent)
    }

    private func item(_ title: String, symbol: String? = nil, action: Selector,
                      keyEquivalent: String = "") -> NSMenuItem {
        let menuItem = NSMenuItem(title: title, action: action, keyEquivalent: keyEquivalent)
        menuItem.target = self
        menuItem.image = symbol.flatMap { Self.symbol($0, label: nil) }
        return menuItem
    }

    private func submenuItem(_ key: L10n.Key, symbol: String, submenu: NSMenu) -> NSMenuItem {
        let menuItem = NSMenuItem(title: text(key), action: nil, keyEquivalent: "")
        menuItem.image = Self.symbol(symbol, label: nil)
        menuItem.submenu = submenu
        return menuItem
    }

    private func text(_ key: L10n.Key) -> String {
        L10n.string(key)
    }

    private static func symbol(_ name: String, label: String?) -> NSImage? {
        let image = NSImage(systemSymbolName: name, accessibilityDescription: label)
        image?.isTemplate = true
        return image
    }
}

/// Hands the library to a background queue. `PetLibrary` keeps only constants (its root, `FileManager.default`
/// and closures that move folders to the Trash and post a distributed notification) and serializes index
/// changes with a file lock, so calling it from another thread is safe.
private struct LibraryHandle: @unchecked Sendable {
    let library: PetLibrary
}

private extension PetAction {
    var titleKey: L10n.Key {
        switch self {
        case .idle: return .actionIdle
        case .sit: return .actionSit
        case .walk: return .actionWalk
        case .run: return .actionRun
        case .stretch: return .actionStretch
        case .sleep: return .actionSleep
        case .fall: return .actionFall
        case .petted: return .actionPetted
        }
    }
}

private extension PetSize {
    var titleKey: L10n.Key {
        switch self {
        case .small: return .sizeSmall
        case .medium: return .sizeMedium
        case .large: return .sizeLarge
        }
    }
}

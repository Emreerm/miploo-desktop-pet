import AppKit
import ScreenPetCore

/// The paw in the menu bar and its menu. Items are rebuilt every time the menu opens,
/// so check marks and titles reflect changes made elsewhere (the CLI, System Settings).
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

    private let store: PetStore
    private let settings = Settings.shared
    private let onImport: () -> Void
    private let statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    private let menu = NSMenu()
    /// Increments on every copy so an older feedback timer does not restore the icon early.
    private var feedbackGeneration = 0

    init(store: PetStore, onImport: @escaping () -> Void) {
        self.store = store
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
        menu.addItem(item(.importSpriteSheet, symbol: "square.and.arrow.down", action: #selector(importSheet)))
        menu.addItem(.separator())
        menu.addItem(submenuItem(.copyPrompt, symbol: "doc.on.clipboard", submenu: promptMenu()))
        menu.addItem(submenuItem(.petSize, symbol: "arrow.up.left.and.arrow.down.right", submenu: sizeMenu()))
        menu.addItem(visibilityItem())
        menu.addItem(.separator())
        menu.addItem(launchAtLoginItem())
        menu.addItem(.separator())
        let quit = item(.quit, action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        quit.target = NSApp
        menu.addItem(quit)
    }

    private func promptMenu() -> NSMenu {
        let submenu = NSMenu()
        submenu.autoenablesItems = false
        let imported = importedActions()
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

    private func visibilityItem() -> NSMenuItem {
        settings.isHidden
            ? item(.showPet, symbol: "eye", action: #selector(toggleHidden))
            : item(.hidePet, symbol: "eye.slash", action: #selector(toggleHidden))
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
            prompt = Prompts.grid
        case let .action(action, fullRequested):
            prompt = Prompts.menuPrompt(for: action, hasImportedActions: !importedActions().isEmpty,
                                        fullRequested: fullRequested || NSEvent.modifierFlags.contains(.option))
        }
        let pasteboard = NSPasteboard.general
        pasteboard.clearContents()
        pasteboard.setString(prompt, forType: .string)
        showCopiedFeedback()
    }

    @objc private func chooseSize(_ sender: NSMenuItem) {
        guard let size = sender.representedObject as? PetSize else { return }
        settings.petSize = size
    }

    @objc private func toggleHidden() {
        settings.isHidden.toggle()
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

    /// A corrupt pet store counts as nothing imported, so the menu keeps working.
    private func importedActions() -> Set<PetAction> {
        let keys = (try? store.loadManifest())?.actions.keys
        return Set(keys?.compactMap(PetAction.init(rawValue:)) ?? [])
    }

    private func item(_ key: L10n.Key, symbol: String? = nil, action: Selector, keyEquivalent: String = "") -> NSMenuItem {
        let menuItem = NSMenuItem(title: text(key), action: action, keyEquivalent: keyEquivalent)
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

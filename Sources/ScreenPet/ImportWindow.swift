import AppKit
import Combine
import ScreenPetCore
import SwiftUI

/// Launch-argument requests for verification without a mouse; each runs once when the window first opens.
struct ImportLaunchRequests {
    var petName: String?
    var rename = false
    var renameText: String?
    var confirmDelete = false
    var confirmDiscard = false
}

/// Owns the single import window. Opening it again brings the same window forward;
/// closing it only hides it, so the accessory app keeps running.
///
/// The window works on the pet selected in its strip: its `ImportModel` is rebuilt whenever the selection
/// changes, and every save is checked under the library lock against that pet still existing. Anything that
/// would drop unsaved work (another pet or action tab, a new pet, another file, closing, quitting) goes through
/// `whenConfirmed`. An open rename is ended first by the Core rule (`RenameSession`) before selecting, adding,
/// deleting, closing or quitting; an invalid name stops the request.
@MainActor
final class ImportWindowController: NSObject, NSWindowDelegate {
    private let library: PetLibrary
    private var requests: ImportLaunchRequests
    private var window: NSWindow?
    private var pets: PetLibraryModel?
    private var model: ImportModel?
    private var hosting: NSHostingController<ImportWindowContent>?
    private var selectionObserver: AnyCancellable?
    /// Settings changes; a new language redraws the open window at once.
    private var settingsObserver: NSObjectProtocol?
    /// The language the window's text was last drawn in.
    private var shownLanguage = L10n.currentLanguage
    private var contentHeight: CGFloat = ImportStyle.windowSize.height
    private let appearanceOverride: NSAppearance?
    /// A confirmation sheet is up: drops and other requests are ignored until it closes.
    private var isConfirming = false
    private var closeConfirmed = false

    init(library: PetLibrary, requests: ImportLaunchRequests = ImportLaunchRequests(),
         appearanceOverride: NSAppearance? = nil) {
        self.library = library
        self.requests = requests
        self.appearanceOverride = appearanceOverride
    }

    func show(loading url: URL? = nil) {
        let isNew = window == nil
        let window = self.window ?? makeWindow()
        NSApp.activate()
        if !window.isVisible {
            window.center()
        }
        window.makeKeyAndOrderFront(nil)
        if let url {
            whenConfirmed { [weak self] in self?.model?.load(url: url) }
        }
        if isNew {
            runLaunchRequests()
        }
    }

    func windowShouldClose(_ sender: NSWindow) -> Bool {
        if closeConfirmed { return true }
        guard !isConfirming, pets?.endRename(before: .closeWindow) ?? true else { return false }
        if !(model?.unsavedChanges.needsConfirmation ?? false) { return true }
        whenConfirmed(boundToPet: false) { [weak self] in
            self?.closeConfirmed = true
            self?.window?.close()
        }
        return false
    }

    /// Quitting with unsaved work in the window asks the same question; `reply` gets the answer later.
    /// No question when the window is closed or nothing is unsaved. An invalid open name cancels the quit.
    func terminationReply(_ reply: @escaping (Bool) -> Void) -> NSApplication.TerminateReply {
        guard let window else { return .terminateNow }
        let bringForward = {
            NSApp.activate()
            window.makeKeyAndOrderFront(nil)
        }
        guard !isConfirming, pets?.endRename(before: .closeWindow) ?? true else {
            bringForward()
            return .terminateCancel
        }
        guard model?.unsavedChanges.needsConfirmation ?? false else { return .terminateNow }
        bringForward()
        whenConfirmed(boundToPet: false, cancelled: { reply(false) }) { reply(true) }
        return .terminateLater
    }

    func windowWillClose(_ notification: Notification) {
        // A fresh model next time, so the window reopens on what is saved, not a half-finished import.
        pets?.stop()
        selectionObserver = nil
        settingsObserver.map(NotificationCenter.default.removeObserver)
        settingsObserver = nil
        window = nil
        pets = nil
        model = nil
        hosting = nil
        closeConfirmed = false
        isConfirming = false
    }

    // MARK: - Building

    /// Reads the library as it opens; an unreadable library still opens, with the strip and Save disabled.
    private func makeWindow() -> NSWindow {
        let pets = PetLibraryModel(library: library)
        pets.onSelectedPetRemoved = { [weak self] removed in
            guard let self, let pets = self.pets else { return }
            let dropped = self.model?.unsavedChanges.needsConfirmation ?? false
            pets.notice = .key(dropped ? .petRemovedChangesDropped : .petRemovedElsewhere, .text(removed.name))
        }
        pets.open(preferredName: requests.petName)
        self.pets = pets
        let size = Self.fittedContentSize()
        contentHeight = size.height
        model = makeModel(for: pets.selectedID)
        let hosting = NSHostingController(rootView: makeContent())
        self.hosting = hosting
        // Emits before the change lands, with the new id.
        selectionObserver = pets.$selectedID.removeDuplicates().dropFirst().sink { [weak self] id in
            MainActor.assumeIsolated { self?.selectionChanged(to: id) }
        }

        let window = NSWindow(
            contentRect: NSRect(origin: .zero, size: size),
            styleMask: [.titled, .closable, .miniaturizable],
            backing: .buffered,
            defer: false
        )
        window.title = L10n.string(.importWindowTitle)
        shownLanguage = L10n.currentLanguage
        settingsObserver = NotificationCenter.default.addObserver(
            forName: Settings.changedNotification, object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.redrawIfLanguageChanged() }
        }
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.appearance = appearanceOverride
        window.contentViewController = hosting
        window.setContentSize(size)
        self.window = window
        return window
    }

    /// Every string in the window is built when its view is drawn, so a new root with the new language as its
    /// identity redraws all of it. Unsaved work lives in the models and is kept; a sheet already up stays as asked.
    private func redrawIfLanguageChanged() {
        let language = L10n.currentLanguage
        guard language != shownLanguage, let window else { return }
        shownLanguage = language
        window.title = L10n.string(.importWindowTitle)
        hosting?.rootView = makeContent()
    }

    private func makeModel(for id: String?) -> ImportModel? {
        guard let id, let pets else { return nil }
        return ImportModel(store: pets.store(for: id), guardedWrite: pets.guardedWrite(into: id))
    }

    private func makeContent() -> ImportWindowContent {
        ImportWindowContent(
            pets: pets ?? PetLibraryModel(library: library),
            model: model,
            contentHeight: contentHeight,
            language: shownLanguage,
            actions: ImportWindowActions(
                select: { [weak self] id in self?.select(id) },
                add: { [weak self] in
                    guard self?.pets?.endRename(before: .addPet) ?? false else { return }
                    self?.whenConfirmed { self?.pets?.add() }
                },
                delete: { [weak self] id in self?.confirmDelete(id) },
                endRename: { [weak self] request in self?.pets?.endRename(before: request) },
                chooseFile: { [weak self] in self?.whenConfirmed { self?.chooseFile() } },
                dropFile: { [weak self] url in self?.whenConfirmed { self?.model?.load(url: url) } },
                selectAction: { [weak self] action in self?.selectAction(action) },
                saved: { [weak self] in self?.pets?.notice = nil },
                petGone: { [weak self] in self?.pets?.reload() }
            )
        )
    }

    /// Clicking the pet already selected changes nothing, so it asks nothing. An open name is ended first.
    private func select(_ id: String) {
        guard let pets, id != pets.selectedID, pets.endRename(before: .selectOtherPet) else { return }
        whenConfirmed { [weak self] in self?.pets?.select(id) }
    }

    /// A stored sheet with changes is replaced by another action's sheet, so that asks first; a loaded file
    /// or a grid sheet stays on screen across tabs.
    private func selectAction(_ action: PetAction) {
        guard let model, action != model.action else { return }
        let needed = model.showingAnotherActionNeedsConfirmation
        whenConfirmed(needed: needed) { [weak model] in model?.action = action }
    }

    /// The work on screen belongs to the previous pet; it was confirmed away or its pet is gone.
    private func selectionChanged(to id: String?) {
        model = makeModel(for: id)
        hosting?.rootView = makeContent()
    }

    /// The ideal size, made shorter on a screen too short for it (the steps then scroll).
    private static func fittedContentSize() -> CGSize {
        let ideal = ImportStyle.windowSize
        let styleMask: NSWindow.StyleMask = [.titled, .closable, .miniaturizable]
        let contentRect = NSRect(origin: .zero, size: ideal)
        let titleBar = NSWindow.frameRect(forContentRect: contentRect, styleMask: styleMask).height - ideal.height
        let height = WindowFit.contentHeight(ideal: ideal.height, minimum: ImportStyle.minimumWindowHeight,
                                             visibleHeight: NSScreen.main.map { Double($0.visibleFrame.height) },
                                             titleBarHeight: titleBar)
        return CGSize(width: ideal.width, height: height.rounded(.down))
    }

    // MARK: - Confirmations

    /// Runs `action` at once when nothing unsaved would be lost (or `needed` is false); otherwise asks first.
    /// Cancel keeps everything and runs `cancelled`. Ignored (and `cancelled` run) while a question is already
    /// up, so a second drop cannot slip past the first. With `boundToPet`, the answer only counts for the pet
    /// and the work it was asked about: if that pet was removed while the question was up (its work already
    /// dropped, with the footer notice), Discard does not run the action on the fallback pet.
    private func whenConfirmed(needed: Bool? = nil, boundToPet: Bool = true, cancelled: @escaping () -> Void = {},
                               _ action: @escaping () -> Void) {
        guard !isConfirming else {
            cancelled()
            return
        }
        let loss = model?.unsavedChanges.loss
        guard let window, needed ?? (loss != nil) else {
            action()
            return
        }
        isConfirming = true
        let askedPet = pets?.selectedID
        let askedModel = model.map(ObjectIdentifier.init)
        let alert = ImportConfirmations.discard(loss ?? .frameMarks, petName: pets?.selectedPet?.name ?? "")
        ImportConfirmations.present(alert, on: window) { [weak self] response in
            guard let self else { return }
            self.isConfirming = false
            guard response == ImportConfirmations.proceed else {
                cancelled()
                return
            }
            let stillThere = self.pets?.selectedID == askedPet && self.model.map(ObjectIdentifier.init) == askedModel
            if stillThere || !boundToPet { action() }
        }
    }

    /// Deleting the selected pet drops its own unsaved work with it, so only the delete question is asked.
    /// An open name is ended first. The sheet holds the id; a pet removed meanwhile is not deleted twice.
    private func confirmDelete(_ id: String, perform: Bool = true) {
        guard !isConfirming, let window, pets?.endRename(before: .deletePet) ?? false,
              let pet = pets?.pets.first(where: { $0.id == id }) else { return }
        isConfirming = true
        ImportConfirmations.present(ImportConfirmations.delete(petName: pet.name), on: window) { [weak self] response in
            self?.isConfirming = false
            if perform && response == ImportConfirmations.proceed { self?.pets?.delete(id) }
        }
    }

    private func runLaunchRequests() {
        defer { requests = ImportLaunchRequests() }
        if requests.rename, let id = pets?.selectedID {
            pets?.beginRename(id, draft: requests.renameText)
        }
        if requests.confirmDelete, let id = pets?.selectedID {
            // Shows the question only; neither button deletes anything.
            confirmDelete(id, perform: false)
        } else if requests.confirmDiscard {
            // Shows the question only when there is unsaved work; Discard does nothing here.
            whenConfirmed(boundToPet: false) {}
        }
    }

    private func chooseFile() {
        guard let window else { return }
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.image]
        panel.allowsMultipleSelection = false
        panel.canChooseDirectories = false
        panel.message = L10n.string(.importPanelMessage)
        panel.prompt = L10n.string(.importPanelButton)
        panel.beginSheetModal(for: window) { [weak self] response in
            guard response == .OK, let url = panel.url else { return }
            MainActor.assumeIsolated { self?.model?.load(url: url) }
        }
    }
}

/// Everything below the pet strip, for the selected pet: action picker, three numbered steps, Save in the footer.
/// A grid sheet swaps steps 2 and 3 for the selected row's frames and a review of every row.
struct ImportView: View {
    enum SaveFailure {
        case failed
        /// The library no longer lists the pet; nothing was written.
        case petGone
        /// Another process held the library lock past the wait; nothing was written.
        case busy
    }

    @ObservedObject var model: ImportModel
    /// True on a short screen; the steps then scroll between the fixed top and footer.
    let isHeightCapped: Bool
    let isDropTargeted: Bool
    /// The selected pet's name when there are several pets, shown beside Save.
    let saveTarget: String?
    /// The selected pet's name while it is not on the desktop (hidden itself, or every pet is hidden), so a
    /// save says where to show it instead of a bare "Saved".
    let hiddenPetName: String?
    /// Set while the library cannot be read; Save is disabled.
    let libraryNotice: String?
    /// One line about a change made under the window (a pet deleted elsewhere, a failed delete).
    let notice: String?
    let onChooseFile: () -> Void
    /// Picking an action tab; the controller asks first when that would drop unsaved work.
    let onSelectAction: (PetAction) -> Void
    let onSaved: () -> Void
    /// A save was refused because the pet no longer exists.
    let onPetGone: () -> Void

    @State private var saveFailure: SaveFailure?

    private var hasFrames: Bool { !model.frames.isEmpty && !model.isProcessing }
    private var activeGrid: GridImportState? { model.isProcessing ? nil : model.grid }
    /// Step 1 shows the large drop zone (empty, working or failed) instead of the loaded sheet row.
    private var showsDropZone: Bool { model.showsDropZone }
    /// A single-action sheet is on screen (stored or chosen), so the one-image path is offered above it.
    private var offersOneImage: Bool { model.grid == nil && model.sourceImage != nil && !model.isProcessing }

    var body: some View {
        VStack(spacing: 0) {
            if offersOneImage {
                OneImageBanner(onChooseFile: onChooseFile)
                Divider()
            }
            ActionPicker(model: model, onSelect: onSelectAction)
                .padding(.horizontal, 24)
                // Tighter under the one-image band, so the steps keep their room.
                .padding(.vertical, offersOneImage ? 10 : 14)
            Divider()
            if isHeightCapped {
                ScrollView(.vertical) {
                    steps.padding(.bottom, 18)
                }
            } else {
                steps
                Spacer(minLength: 0)
            }
            footer
        }
        .frame(width: ImportStyle.windowSize.width)
        .frame(maxHeight: .infinity)
        .onChange(of: model.frames.count) { saveFailure = nil }
        .onChange(of: model.grid == nil) { saveFailure = nil }
    }

    private var steps: some View {
        VStack(alignment: .leading, spacing: 0) {
            StepSection(number: 1, title: L10n.string(.importStepSheet)) {
                SheetSection(model: model, isDropTargeted: isDropTargeted, onChooseFile: onChooseFile)
            }
            if let grid = activeGrid {
                gridSteps(grid)
            } else {
                StepSection(number: 2, title: L10n.string(.importStepFrames), isActive: hasFrames) {
                    FramesSection(model: model)
                }
                StepSection(number: 3, title: L10n.string(.importStepSize), isActive: hasFrames, isLast: true) {
                    SizeSection(model: model)
                }
            }
        }
        .padding(.horizontal, 24)
        .padding(.top, 18)
    }

    @ViewBuilder
    private func gridSteps(_ grid: GridImportState) -> some View {
        StepSection(number: 2, title: L10n.string(.importStepFrames), trailing: {
            AnyView(GridRowCaption(action: model.action, grid: grid))
        }) {
            GridFramesSection(model: model, grid: grid)
        }
        StepSection(number: 3, title: L10n.string(.importStepReview), isLast: true) {
            GridReviewSection(model: model, grid: grid)
        }
    }

    private var footer: some View {
        HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 3) {
                windowNotices
                status
            }
            Spacer()
            if let saveTarget {
                SaveTargetLabel(name: saveTarget)
            }
            Button(L10n.string(.importSave), action: save)
                .keyboardShortcut(.defaultAction)
                .buttonStyle(.borderedProminent)
                .tint(ImportStyle.accent)
                .controlSize(.large)
                .disabled(!model.canSave || libraryNotice != nil)
                .accessibilityHint(saveTarget.map { "\(L10n.string(.importSaveTarget)) \($0)" } ?? "")
        }
        .padding(.horizontal, 24)
        .padding(.vertical, 14)
        .background(.bar)
        .overlay(alignment: .top) { Divider() }
    }

    @ViewBuilder
    private var windowNotices: some View {
        if let libraryNotice {
            statusLabel(libraryNotice, symbol: "exclamationmark.triangle.fill", color: .orange)
        }
        if let notice {
            statusLabel(notice, symbol: "info.circle.fill", color: .orange)
        }
    }

    @ViewBuilder
    private var status: some View {
        if let saveFailure {
            statusLabel(saveFailure.messageKey, symbol: "exclamationmark.triangle.fill", color: .orange)
        } else if let outcome = model.lastGridSave {
            gridStatus(outcome)
        } else if let grid = activeGrid {
            if !grid.canSaveAny {
                statusLabel(.importNeedTwoFrames, symbol: "exclamationmark.circle", color: .secondary)
            }
        } else if let saved = model.lastSave {
            if let hiddenPetName {
                statusLabel(L10n.format(.importSavedHidden, hiddenPetName), symbol: "checkmark.circle.fill",
                            color: .green)
            } else {
                statusLabel(saved == .saved ? .importSaved : .importSavedNeedsWalk,
                            symbol: "checkmark.circle.fill", color: .green)
            }
        } else if hasFrames && model.keptIndices.count < PetStore.minimumKeptFrames {
            statusLabel(.importNeedTwoFrames, symbol: "exclamationmark.circle", color: .secondary)
        } else if hasFrames && model.action != .walk && !model.walkIsImported {
            statusLabel(.importNeedsWalk, symbol: "info.circle", color: .secondary)
        }
    }

    /// Lines after a grid save: the actions saved, the ones skipped with why, then the ones kept from before.
    private func gridStatus(_ outcome: GridSaveOutcome) -> some View {
        VStack(alignment: .leading, spacing: 3) {
            if !outcome.saved.isEmpty {
                let names = outcome.saved.map { L10n.string($0.importTitleKey) }.joined(separator: ", ")
                statusLabel(L10n.format(.importGridSaved, names), symbol: "checkmark.circle.fill", color: .green)
            }
            if !outcome.skipped.isEmpty {
                let names = outcome.skipped.map {
                    "\(L10n.string($0.action.importTitleKey)) (\(L10n.string($0.reason.messageKey)))"
                }.joined(separator: ", ")
                statusLabel(L10n.format(.importGridSkipped, names), symbol: "exclamationmark.triangle.fill",
                            color: .orange)
            }
            if !outcome.kept.isEmpty {
                let names = outcome.kept.map { L10n.string($0.importTitleKey) }.joined(separator: ", ")
                statusLabel(L10n.format(.importGridKeptFromBefore, names), symbol: "info.circle", color: .secondary)
            }
            if !model.walkIsImported {
                statusLabel(.importNeedsWalk, symbol: "info.circle", color: .secondary)
            }
            if !outcome.saved.isEmpty, let hiddenPetName {
                statusLabel(L10n.format(.importPetHidden, hiddenPetName), symbol: "eye.slash", color: .secondary)
            }
        }
    }

    private func statusLabel(_ key: L10n.Key, symbol: String, color: Color) -> some View {
        statusLabel(L10n.string(key), symbol: symbol, color: color)
    }

    private func statusLabel(_ text: String, symbol: String, color: Color) -> some View {
        Label {
            Text(text).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
        } icon: {
            Image(systemName: symbol).foregroundStyle(color)
        }
        .font(.system(size: 12))
    }

    private func save() {
        do {
            try model.save()
            saveFailure = nil
            onSaved()
        } catch PetLibraryError.unknownPet {
            saveFailure = .petGone
            onPetGone()
        } catch FileLockError.timedOut {
            saveFailure = .busy
        } catch {
            saveFailure = .failed
        }
    }
}

extension ImportView.SaveFailure {
    var messageKey: L10n.Key {
        switch self {
        case .failed: return .importErrorSaveFailed
        case .petGone: return .importPetGone
        case .busy: return .importLibraryBusy
        }
    }
}

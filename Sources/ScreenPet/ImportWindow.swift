import AppKit
import ScreenPetCore
import SwiftUI
import UniformTypeIdentifiers

/// Owns the single import window. Opening it again brings the same window forward;
/// closing it only hides it, so the accessory app keeps running.
@MainActor
final class ImportWindowController: NSObject, NSWindowDelegate {
    private let store: PetStore
    private var window: NSWindow?
    private var model: ImportModel?
    private let appearanceOverride: NSAppearance?

    init(store: PetStore, appearanceOverride: NSAppearance? = nil) {
        self.store = store
        self.appearanceOverride = appearanceOverride
    }

    func show(loading url: URL? = nil) {
        let window = self.window ?? makeWindow()
        NSApp.activate()
        if !window.isVisible {
            window.center()
        }
        window.makeKeyAndOrderFront(nil)
        if let url {
            model?.load(url: url)
        }
    }

    func windowWillClose(_ notification: Notification) {
        // A fresh model next time, so the window reopens on what is saved, not a half-finished import.
        window = nil
        model = nil
    }

    private func makeWindow() -> NSWindow {
        let model = ImportModel(store: store)
        let window = NSWindow(
            contentRect: NSRect(origin: .zero, size: ImportStyle.windowSize),
            styleMask: [.titled, .closable, .miniaturizable],
            backing: .buffered,
            defer: false
        )
        window.title = L10n.string(.importWindowTitle)
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.appearance = appearanceOverride
        window.contentViewController = NSHostingController(rootView: ImportView(model: model) { [weak self] in
            self?.chooseFile()
        })
        window.setContentSize(ImportStyle.windowSize)
        self.window = window
        self.model = model
        return window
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

/// The whole window: action picker on top, three numbered steps, Save in the footer.
/// A grid sheet swaps steps 2 and 3 for the selected row's frames and a review of every row.
struct ImportView: View {
    @ObservedObject var model: ImportModel
    let onChooseFile: () -> Void

    @State private var isDropTargeted = false
    @State private var saveFailed = false

    private var hasFrames: Bool { !model.frames.isEmpty && !model.isProcessing }
    private var activeGrid: GridImportState? { model.isProcessing ? nil : model.grid }

    var body: some View {
        VStack(spacing: 0) {
            ActionPicker(model: model)
                .padding(.horizontal, 24)
                .padding(.vertical, 14)
            Divider()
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
            Spacer(minLength: 0)
            footer
        }
        .frame(width: ImportStyle.windowSize.width, height: ImportStyle.windowSize.height)
        .onDrop(of: [.fileURL], isTargeted: $isDropTargeted, perform: handleDrop)
        .onChange(of: model.frames.count) { saveFailed = false }
        .onChange(of: model.grid == nil) { saveFailed = false }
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
            status
            Spacer()
            Button(L10n.string(.importSave), action: save)
                .keyboardShortcut(.defaultAction)
                .buttonStyle(.borderedProminent)
                .tint(ImportStyle.accent)
                .controlSize(.large)
                .disabled(!model.canSave)
        }
        .padding(.horizontal, 24)
        .padding(.vertical, 14)
        .background(.bar)
        .overlay(alignment: .top) { Divider() }
    }

    @ViewBuilder
    private var status: some View {
        if saveFailed {
            statusLabel(.importErrorSaveFailed, symbol: "exclamationmark.triangle.fill", color: .orange)
        } else if let outcome = model.lastGridSave {
            gridStatus(outcome)
        } else if let grid = activeGrid {
            if !grid.canSaveAny {
                statusLabel(.importNeedTwoFrames, symbol: "exclamationmark.circle", color: .secondary)
            }
        } else if let saved = model.lastSave {
            statusLabel(saved == .saved ? .importSaved : .importSavedNeedsWalk,
                        symbol: "checkmark.circle.fill", color: .green)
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
            saveFailed = false
        } catch {
            saveFailed = true
        }
    }

    private func handleDrop(_ providers: [NSItemProvider]) -> Bool {
        guard let provider = providers.first(where: { $0.hasItemConformingToTypeIdentifier(UTType.fileURL.identifier) })
        else { return false }
        _ = provider.loadObject(ofClass: URL.self) { url, _ in
            guard let url else { return }
            Task { @MainActor in model.load(url: url) }
        }
        return true
    }
}

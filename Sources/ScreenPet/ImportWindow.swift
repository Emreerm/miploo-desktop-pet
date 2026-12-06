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
struct ImportView: View {
    @ObservedObject var model: ImportModel
    let onChooseFile: () -> Void

    @State private var isDropTargeted = false
    @State private var saveFailed = false

    private var hasFrames: Bool { !model.frames.isEmpty && !model.isProcessing }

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
                StepSection(number: 2, title: L10n.string(.importStepFrames), isActive: hasFrames) {
                    FramesSection(model: model)
                }
                StepSection(number: 3, title: L10n.string(.importStepSize), isActive: hasFrames, isLast: true) {
                    SizeSection(model: model)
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
        } else if let saved = model.lastSave {
            statusLabel(saved == .saved ? .importSaved : .importSavedNeedsWalk,
                        symbol: "checkmark.circle.fill", color: .green)
        } else if hasFrames && model.keptIndices.count < PetStore.minimumKeptFrames {
            statusLabel(.importNeedTwoFrames, symbol: "exclamationmark.circle", color: .secondary)
        } else if hasFrames && model.action != .walk && !model.walkIsImported {
            statusLabel(.importNeedsWalk, symbol: "info.circle", color: .secondary)
        }
    }

    private func statusLabel(_ key: L10n.Key, symbol: String, color: Color) -> some View {
        Label {
            Text(L10n.string(key)).foregroundStyle(.secondary)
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

/// Every action as a chip. A dot marks the ones already saved.
private struct ActionPicker: View {
    @ObservedObject var model: ImportModel

    var body: some View {
        HStack(spacing: 6) {
            Text(L10n.string(.importActionLabel))
                .font(.system(size: 12, weight: .medium))
                .foregroundStyle(.secondary)
                .padding(.trailing, 6)
            ForEach(PetAction.displayOrder, id: \.self) { action in
                chip(action)
            }
            Spacer(minLength: 0)
        }
    }

    private func chip(_ action: PetAction) -> some View {
        let isSelected = model.action == action
        let isImported = model.importedActions.contains(action)
        return Button {
            model.action = action
        } label: {
            HStack(spacing: 5) {
                Text(L10n.string(action.importTitleKey))
                    .font(.system(size: 12, weight: isSelected ? .semibold : .regular))
                Circle()
                    .fill(isSelected ? Color.white : ImportStyle.accent)
                    .frame(width: 5, height: 5)
                    .opacity(isImported ? 1 : 0)
            }
            .padding(.leading, 11)
            .padding(.trailing, 8)
            .padding(.vertical, 5)
            .foregroundStyle(isSelected ? Color.white : Color.primary)
            .background(Capsule().fill(isSelected ? ImportStyle.accent : Color.secondary.opacity(0.10)))
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(L10n.string(action.importTitleKey))
        .accessibilityValue(isImported ? L10n.string(.importActionImported) : "")
        .accessibilityAddTraits(isSelected ? .isSelected : [])
    }
}

private extension PetAction {
    /// Walk first: it is the only required action.
    static let displayOrder: [PetAction] = [.walk, .idle, .sit, .run, .stretch, .sleep, .fall, .petted]

    var importTitleKey: L10n.Key {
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

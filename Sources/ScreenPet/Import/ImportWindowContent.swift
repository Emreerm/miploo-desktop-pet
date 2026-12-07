import ScreenPetCore
import SwiftUI
import UniformTypeIdentifiers

/// What the window's views ask the controller to do; each one that drops work is confirmed there.
struct ImportWindowActions {
    let select: (String) -> Void
    let add: () -> Void
    let delete: (String) -> Void
    let endRename: (RenameSession.Request) -> Void
    let chooseFile: () -> Void
    let dropFile: (URL) -> Void
    let selectAction: (PetAction) -> Void
    let saved: () -> Void
    let petGone: () -> Void
}

/// The pet strip on top, then everything for the selected pet. The whole window takes a drop.
struct ImportWindowContent: View {
    @ObservedObject var pets: PetLibraryModel
    let model: ImportModel?
    let contentHeight: CGFloat
    /// The language the text is drawn in; a new one rebuilds every view, so no string is left in the old one.
    let language: String
    let actions: ImportWindowActions

    @State private var isDropTargeted = false

    var body: some View {
        VStack(spacing: 0) {
            PetStrip(pets: pets, onSelect: actions.select, onAdd: actions.add, onDelete: actions.delete,
                     onEndRename: actions.endRename)
            Divider()
            if let model {
                ImportView(model: model,
                           isHeightCapped: contentHeight < ImportStyle.windowSize.height,
                           isDropTargeted: isDropTargeted,
                           saveTarget: pets.pets.count > 1 ? pets.selectedPet?.name : nil,
                           hiddenPetName: hiddenPetName,
                           libraryNotice: libraryNotice,
                           notice: pets.notice?.string(),
                           onChooseFile: actions.chooseFile,
                           onSelectAction: actions.selectAction,
                           onSaved: actions.saved,
                           onPetGone: actions.petGone)
                    .id(ObjectIdentifier(model))
            } else {
                unavailable
            }
        }
        // The save-failure line and the rename field's focus start over; the rename draft itself is kept.
        .id(language)
        .frame(width: ImportStyle.windowSize.width, height: contentHeight)
        // Over the strip too; step 1's own drop zone highlights itself instead when it is on screen.
        // `model` is read when the drag state changes, which is when this is drawn.
        .overlay {
            if isDropTargeted, let model, !model.showsDropZone {
                WindowDropHighlight()
            }
        }
        // The whole window takes a drop in every state, the strip and empty areas included.
        .contentShape(Rectangle())
        .onDrop(of: [.fileURL], isTargeted: $isDropTargeted, perform: handleDrop)
    }

    /// The selected pet's name while it is not shown on the desktop; read when the view is drawn, as after a save.
    private var hiddenPetName: String? {
        guard let pet = pets.selectedPet, !pet.isShown(allHidden: Settings.shared.isHidden) else { return nil }
        return pet.name
    }

    /// Why the strip and Save are disabled, while the library cannot be read.
    private var libraryNotice: String? {
        pets.libraryProblem.map { "\(L10n.string($0)). \(L10n.string(.petLibraryPaused))" }
    }

    /// No pet is selected: the library was unreadable when the window opened, or an outside change left it
    /// with no pets (the window then waits for New Pet rather than creating one itself).
    private var unavailable: some View {
        VStack(spacing: 8) {
            Image(systemName: libraryNotice == nil ? "pawprint" : "exclamationmark.triangle.fill")
                .font(.system(size: 22))
                .foregroundStyle(libraryNotice == nil ? Color.secondary : Color.orange)
            Text(libraryNotice ?? L10n.string(.petsEmpty))
                .font(.system(size: 12))
                .foregroundStyle(.secondary)
                .multilineTextAlignment(.center)
                .frame(maxWidth: 360)
            if let notice = pets.notice {
                Label(notice.string(), systemImage: "info.circle.fill")
                    .font(.system(size: 12))
                    .foregroundStyle(.secondary)
                    .padding(.top, 4)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private func handleDrop(_ providers: [NSItemProvider]) -> Bool {
        guard model != nil,
              let provider = providers.first(where: { $0.hasItemConformingToTypeIdentifier(UTType.fileURL.identifier) })
        else { return false }
        let dropFile = actions.dropFile
        _ = provider.loadObject(ofClass: URL.self) { url, _ in
            guard let url else { return }
            Task { @MainActor in dropFile(url) }
        }
        return true
    }
}

/// Which pet Save writes into, beside the button whenever there is more than one pet.
struct SaveTargetLabel: View {
    let name: String

    var body: some View {
        HStack(spacing: 5) {
            Image(systemName: "pawprint.fill")
                .foregroundStyle(ImportStyle.accent)
                .accessibilityHidden(true)
            Text(L10n.string(.importSaveTarget))
                .foregroundStyle(.secondary)
                .fixedSize()
            // Only the name gives way, from its end, when a long name meets a long status line.
            Text(name)
                .fontWeight(.semibold)
                .lineLimit(1)
                .truncationMode(.tail)
        }
        .font(.system(size: 12))
        .frame(maxWidth: 360, alignment: .trailing)
        .layoutPriority(1)
        .accessibilityElement(children: .combine)
    }
}

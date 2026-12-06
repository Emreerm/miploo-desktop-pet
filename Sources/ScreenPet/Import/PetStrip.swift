import ScreenPetCore
import SwiftUI

/// The pets along the top of the import window: one chip per pet (first walk frame and name), the
/// selected one tinted and outlined in the accent. "New Pet", rename and delete stay fixed at the trailing
/// end; rename and delete act on the selected pet. The chips scroll sideways (fading out at the edge) when
/// they do not fit, so names never shrink. Everything below the strip applies to the selected pet only.
struct PetStrip: View {
    @ObservedObject var pets: PetLibraryModel
    let onSelect: (String) -> Void
    let onAdd: () -> Void
    let onDelete: (String) -> Void
    /// Return, focus loss and Escape in the name field; the controller ends the rename by the Core rule.
    let onEndRename: (RenameSession.Request) -> Void

    /// The pet whose name field has focus. Each field is bound to its own pet, so a late focus change
    /// can only ever end that pet's rename.
    @FocusState private var focusedField: String?

    var body: some View {
        HStack(spacing: 8) {
            ScrollViewReader { proxy in
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        ForEach(pets.pets) { pet in
                            Group {
                                if pets.renamingID == pet.id {
                                    renameChip(pet)
                                } else {
                                    chip(pet)
                                }
                            }
                            .id(pet.id)
                        }
                    }
                    .padding(.leading, 24)
                    .padding(.trailing, 20)
                    .frame(height: ImportStyle.petStripHeight)
                }
                .mask(edgeFade)
                .onAppear { reveal(pets.selectedID, with: proxy) }
                .onChange(of: pets.selectedID) { reveal(pets.selectedID, with: proxy) }
                // The name field is wider than the chip it replaces.
                .onChange(of: pets.renamingID) { reveal(pets.renamingID, with: proxy) }
            }
            .accessibilityElement(children: .contain)
            .accessibilityLabel(L10n.string(.menuPets))
            addButton
            Divider()
                .frame(height: 20)
            trailing
                .padding(.trailing, 24)
        }
        .frame(height: ImportStyle.petStripHeight)
        .disabled(!pets.isLibraryReadable)
        .opacity(pets.isLibraryReadable ? 1 : 0.55)
        .onAppear { focusRenameField() }
        .onChange(of: pets.renamingID) { focusRenameField() }
        .onChange(of: focusedField) { old, new in
            // The field that lost focus ends its own rename, never whichever is open now.
            if let old, old != new, old == pets.renamingID { onEndRename(.focusLoss) }
        }
    }

    // MARK: - Chips

    private func chip(_ pet: PetRecord) -> some View {
        let isSelected = pet.id == pets.selectedID
        let thumbnail = pets.thumbnails[pet.id]
        return Button {
            onSelect(pet.id)
        } label: {
            chipBody(pet, isSelected: isSelected, thumbnail: thumbnail) {
                Text(pet.name)
                    .font(.system(size: 12, weight: isSelected ? .semibold : .regular))
                    .lineLimit(1)
                    .fixedSize()
            }
        }
        .buttonStyle(.plain)
        .help(help(for: pet, hasWalk: thumbnail != nil))
        .accessibilityLabel(pet.name)
        .accessibilityValue(pet.hidden ? L10n.string(.petHidden) : "")
        .accessibilityHint(thumbnail == nil ? L10n.string(.petNoWalkHelp) : "")
        .accessibilityAddTraits(isSelected ? .isSelected : [])
    }

    private func renameChip(_ pet: PetRecord) -> some View {
        chipBody(pet, isSelected: true, thumbnail: pets.thumbnails[pet.id]) {
            TextField(L10n.string(.petNameField), text: draftBinding)
                .textFieldStyle(.plain)
                .font(.system(size: 12, weight: .semibold))
                .frame(width: 168)
                .focused($focusedField, equals: pet.id)
                .onSubmit { onEndRename(.submit) }
                .onExitCommand { onEndRename(.cancel) }
                .accessibilityLabel(L10n.string(.petNameField))
        }
    }

    private func chipBody<Name: View>(_ pet: PetRecord, isSelected: Bool, thumbnail: CGImage?,
                                      @ViewBuilder name: () -> Name) -> some View {
        HStack(spacing: 7) {
            PetThumbnail(image: thumbnail, dimmed: pet.hidden)
            name()
            if pet.hidden {
                Image(systemName: "eye.slash")
                    .font(.system(size: 10, weight: .medium))
                    .foregroundStyle(.secondary)
                    .accessibilityHidden(true)
            }
        }
        .padding(.leading, 4)
        .padding(.trailing, 10)
        .frame(height: ImportStyle.petChipHeight)
        .foregroundStyle(isSelected ? Color.primary : Color.primary.opacity(0.85))
        .background(RoundedRectangle(cornerRadius: 8)
            .fill(isSelected ? ImportStyle.accent.opacity(0.14) : Color.secondary.opacity(0.08)))
        .overlay(RoundedRectangle(cornerRadius: 8)
            .strokeBorder(isSelected ? ImportStyle.accent : Color.clear, lineWidth: 1.5))
        .contentShape(RoundedRectangle(cornerRadius: 8))
    }

    /// Chips running past either edge fade out, a hint that the row scrolls. At rest the fades fall
    /// on the row's padding, so nothing visible is dimmed.
    private var edgeFade: some View {
        HStack(spacing: 0) {
            LinearGradient(colors: [.clear, .black], startPoint: .leading, endPoint: .trailing)
                .frame(width: 20)
            Rectangle()
            LinearGradient(colors: [.black, .clear], startPoint: .leading, endPoint: .trailing)
                .frame(width: 20)
        }
    }

    private func reveal(_ id: String?, with proxy: ScrollViewProxy) {
        guard let id else { return }
        DispatchQueue.main.async { proxy.scrollTo(id, anchor: .center) }
    }

    private func help(for pet: PetRecord, hasWalk: Bool) -> String {
        if pet.hidden { return L10n.string(.petHiddenHelp) }
        return hasWalk ? pet.name : L10n.string(.petNoWalkHelp)
    }

    private var addButton: some View {
        Button(action: onAdd) {
            Label(L10n.string(.petNew), systemImage: "plus")
                .font(.system(size: 12, weight: .medium))
                .fixedSize()
                .padding(.horizontal, 10)
                .frame(height: ImportStyle.petChipHeight)
                // Disabled at the limit: secondary text and outline, still readable in dark mode.
                .foregroundStyle(pets.canAdd ? ImportStyle.accent : Color.secondary)
                .overlay(RoundedRectangle(cornerRadius: 8)
                    .strokeBorder(pets.canAdd ? ImportStyle.accent.opacity(0.55) : Color.secondary.opacity(0.45),
                                  style: StrokeStyle(lineWidth: 1, dash: ImportStyle.dropDash)))
                .contentShape(RoundedRectangle(cornerRadius: 8))
        }
        .buttonStyle(.plain)
        .disabled(!pets.canAdd)
        .help(pets.canAdd ? L10n.string(.petNew) : L10n.format(.petNewLimit, PetLibrary.maximumPets))
        .accessibilityHint(pets.canAdd ? "" : L10n.format(.petNewLimit, PetLibrary.maximumPets))
    }

    // MARK: - Rename and delete

    /// While a name is open: its problem, if any, and a cancel button that also answers Escape anywhere in the
    /// window, so an invalid name never leaves the strip stuck. Otherwise Rename and Delete.
    @ViewBuilder
    private var trailing: some View {
        if pets.renamingID != nil {
            HStack(spacing: 6) {
                if let problem = pets.renameProblem {
                    Label(problem.message(), systemImage: "exclamationmark.circle.fill")
                        .font(.system(size: 11))
                        .foregroundStyle(.orange)
                        .lineLimit(2)
                        .frame(maxWidth: 200, alignment: .trailing)
                        .fixedSize(horizontal: false, vertical: true)
                }
                iconButton("xmark.circle", key: .petRenameCancel) { onEndRename(.cancel) }
                    .keyboardShortcut(.cancelAction)
            }
        } else {
            HStack(spacing: 2) {
                iconButton("pencil", key: .petRename) {
                    if let id = pets.selectedID { pets.beginRename(id) }
                }
                iconButton("trash", key: .petDelete) {
                    if let id = pets.selectedID { onDelete(id) }
                }
            }
            .disabled(pets.selectedID == nil)
        }
    }

    private func iconButton(_ symbol: String, key: L10n.Key, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: symbol)
                .font(.system(size: 13))
                .frame(width: 26, height: 26)
                .contentShape(Rectangle())
        }
        .buttonStyle(.borderless)
        .help(L10n.string(key))
        .accessibilityLabel(L10n.string(key))
    }

    private var draftBinding: Binding<String> {
        Binding(get: { pets.renameSession?.draft ?? "" }, set: { pets.updateDraft($0) })
    }

    private func focusRenameField() {
        guard let id = pets.renamingID else { return }
        DispatchQueue.main.async { focusedField = id }
    }
}

/// A pet's first walk frame on the transparency checkerboard, or a paw placeholder before walk is saved.
private struct PetThumbnail: View {
    let image: CGImage?
    let dimmed: Bool

    var body: some View {
        ZStack {
            if let image {
                Checkerboard(cell: 4)
                PixelImage(image: image)
                    .aspectRatio(contentMode: .fit)
                    .padding(2)
                    .opacity(dimmed ? 0.4 : 1)
            } else {
                RoundedRectangle(cornerRadius: 5)
                    .strokeBorder(Color.secondary.opacity(0.45), style: StrokeStyle(lineWidth: 1, dash: [3, 2]))
                Image(systemName: "pawprint")
                    .font(.system(size: 11))
                    .foregroundStyle(.secondary)
            }
        }
        .frame(width: ImportStyle.petThumbnailSize, height: ImportStyle.petThumbnailSize)
        .clipShape(RoundedRectangle(cornerRadius: 5))
        .accessibilityHidden(true)
    }
}

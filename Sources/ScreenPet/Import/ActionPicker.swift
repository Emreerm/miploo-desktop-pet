import ScreenPetCore
import SwiftUI

/// Every action as a chip. For a single-row sheet a dot marks the actions already saved; for a grid sheet
/// the chips pick the row shown, and an orange dot and outline mark the rows Save will skip.
/// The chips wrap to a second line rather than truncate when a language needs more room.
struct ActionPicker: View {
    @ObservedObject var model: ImportModel
    /// Shows `action`; the window decides whether to ask first.
    let onSelect: (PetAction) -> Void

    var body: some View {
        ChipFlow(spacing: 5, lineSpacing: 6) {
            Text(L10n.string(.importActionLabel))
                .font(.system(size: 12, weight: .medium))
                .foregroundStyle(.secondary)
                .padding(.trailing, 4)
                .frame(height: 24)
            ForEach(PetAction.gridOrder, id: \.self) { action in
                chip(action)
            }
        }
    }

    private func chip(_ action: PetAction) -> some View {
        let isSelected = model.action == action
        let marker = marker(for: action)
        return Button {
            onSelect(action)
        } label: {
            HStack(spacing: 5) {
                Text(L10n.string(action.importTitleKey))
                    .font(.system(size: 12, weight: isSelected ? .semibold : .regular))
                    .fixedSize()
                Circle()
                    .fill(isSelected ? Color.white : marker.color)
                    .frame(width: 5, height: 5)
                    .opacity(marker == .none ? 0 : 1)
            }
            .padding(.leading, 10)
            .padding(.trailing, 7)
            .padding(.vertical, 5)
            .foregroundStyle(isSelected ? Color.white : Color.primary)
            .background(Capsule().fill(isSelected ? ImportStyle.accent : Color.secondary.opacity(0.10)))
            .overlay(Capsule().strokeBorder(Color.orange.opacity(marker == .skipped && !isSelected ? 0.6 : 0)))
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(L10n.string(action.importTitleKey))
        .accessibilityValue(marker.accessibilityValue)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
    }

    private enum Marker {
        case none, imported, skipped

        var color: Color { self == .skipped ? .orange : ImportStyle.accent }

        var accessibilityValue: String {
            switch self {
            case .none: return ""
            case .imported: return L10n.string(.importActionImported)
            case .skipped: return L10n.string(.importGridWontSave)
            }
        }
    }

    private func marker(for action: PetAction) -> Marker {
        if let grid = model.grid {
            return grid.skipReason(action) == nil ? .none : .skipped
        }
        return model.importedActions.contains(action) ? .imported : .none
    }
}

/// Lays its views out left to right, starting a new line when the next one does not fit.
/// Each view gets its ideal size, so nothing is ever truncated.
private struct ChipFlow: Layout {
    let spacing: CGFloat
    let lineSpacing: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let lines = arrange(subviews, width: proposal.width ?? .infinity)
        let height = lines.map(\.height).reduce(0, +) + lineSpacing * CGFloat(max(lines.count - 1, 0))
        let width = lines.map(\.width).max() ?? 0
        return CGSize(width: proposal.width ?? width, height: height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        var y = bounds.minY
        for line in arrange(subviews, width: bounds.width) {
            var x = bounds.minX
            for index in line.indices {
                let size = subviews[index].sizeThatFits(.unspecified)
                subviews[index].place(at: CGPoint(x: x, y: y + (line.height - size.height) / 2),
                                      proposal: ProposedViewSize(size))
                x += size.width + spacing
            }
            y += line.height + lineSpacing
        }
    }

    private struct Line {
        var indices: [Int] = []
        var width: CGFloat = 0
        var height: CGFloat = 0
    }

    private func arrange(_ subviews: Subviews, width: CGFloat) -> [Line] {
        var lines: [Line] = []
        var current = Line()
        for index in subviews.indices {
            let size = subviews[index].sizeThatFits(.unspecified)
            let needed = current.indices.isEmpty ? size.width : current.width + spacing + size.width
            if needed > width, !current.indices.isEmpty {
                lines.append(current)
                current = Line()
            }
            current.width = current.indices.isEmpty ? size.width : current.width + spacing + size.width
            current.height = max(current.height, size.height)
            current.indices.append(index)
        }
        if !current.indices.isEmpty { lines.append(current) }
        return lines
    }
}

/// Chips follow `PetAction.gridOrder`, the sheet's row order, so they match the review tiles and the menu.
extension PetAction {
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

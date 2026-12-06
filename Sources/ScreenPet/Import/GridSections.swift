import ScreenPetCore
import SwiftUI

/// Grid step 2: the selected row's frames as toggles, with the equal-split notice when the row was
/// cut into equal cells, or why the row cannot be used.
struct GridFramesSection: View {
    @ObservedObject var model: ImportModel
    let grid: GridImportState

    var body: some View {
        let action = model.action
        VStack(alignment: .leading, spacing: 10) {
            if let sheet = grid.sheet(action) {
                if sheet.usedEqualSplit {
                    MismatchNotice(found: sheet.detectedCount, expected: PetAction.gridFrameCount,
                                   hint: L10n.string(.importGridEqualSplitHint)) { EmptyView() }
                }
                FrameStrip(thumbnails: grid.thumbnails(action), excluded: grid.excluded(action), toggle: model.toggle)
            } else if case .unreadableRow(let error) = grid.skipReason(action) {
                RowFailedPanel(reason: L10n.string(GridSkipReason.unreadableRow(error).messageKey),
                               image: grid.failedRowImage(action))
            }
        }
    }
}

/// "Walk · Row 1 of 8", shown on the right of the grid frames step.
struct GridRowCaption: View {
    let action: PetAction
    let grid: GridImportState

    var body: some View {
        if let position = grid.position(of: action) {
            HStack(spacing: 6) {
                Text(L10n.string(action.importTitleKey))
                    .foregroundStyle(ImportStyle.accent)
                Text(L10n.format(.importGridRowPosition, position, grid.rows.count))
                    .foregroundStyle(.secondary)
                    .monospacedDigit()
            }
            .font(.system(size: 11, weight: .medium))
        }
    }
}

/// A row that could not be cut into frames: its crop of the sheet, the reason, and that Save skips it.
private struct RowFailedPanel: View {
    let reason: String
    let image: CGImage?

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(alignment: .top, spacing: 12) {
                Image(systemName: "exclamationmark.triangle.fill")
                    .font(.system(size: 15))
                    .foregroundStyle(.orange)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 2) {
                    Text(L10n.format(.importGridRowFailed, reason))
                        .font(.system(size: 12, weight: .semibold))
                        .fixedSize(horizontal: false, vertical: true)
                    Text(L10n.string(.importGridRowSkippedHint))
                        .font(.system(size: 11))
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: 0)
            }
            if let image {
                ZStack {
                    Checkerboard(cell: 6)
                    PixelImage(image: image)
                        .aspectRatio(CGFloat(image.width) / CGFloat(max(image.height, 1)), contentMode: .fit)
                        .padding(6)
                }
                .frame(height: 62)
                .clipShape(RoundedRectangle(cornerRadius: 6))
                .overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(ImportStyle.hairline))
                .accessibilityHidden(true)
            }
        }
        .padding(12)
        .background(Color.orange.opacity(0.10), in: RoundedRectangle(cornerRadius: 8))
        .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Color.orange.opacity(0.35)))
        .accessibilityElement(children: .combine)
    }
}

/// Grid step 3: every action of the sheet as a small live tile, so the whole pet can be checked
/// before one Save. A tile selects its row; rows Save will skip say so.
struct GridReviewSection: View {
    @ObservedObject var model: ImportModel
    let grid: GridImportState

    private let columns = Array(repeating: GridItem(.flexible(), spacing: 8), count: 4)

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            LazyVGrid(columns: columns, spacing: 8) {
                ForEach(grid.rows.map(\.action), id: \.self) { action in
                    ReviewTile(action: action, grid: grid, isSelected: model.action == action) {
                        model.action = action
                    }
                }
            }
            Text(L10n.string(.importGridReviewHint))
                .font(.system(size: 11))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}

private struct ReviewTile: View {
    let action: PetAction
    let grid: GridImportState
    let isSelected: Bool
    let select: () -> Void

    private var skipReason: GridSkipReason? { grid.skipReason(action) }

    var body: some View {
        Button(action: select) {
            HStack(spacing: 8) {
                ZStack {
                    Checkerboard(cell: 5)
                    LoopingSprite(frames: grid.keptThumbnails(action), fps: action.defaultFPS)
                        .padding(3)
                    if case .unreadableRow = skipReason {
                        Image(systemName: "exclamationmark.triangle.fill")
                            .font(.system(size: 13))
                            .foregroundStyle(.orange)
                    }
                }
                .frame(width: 48, height: 48)
                .clipShape(RoundedRectangle(cornerRadius: 5))
                VStack(alignment: .leading, spacing: 2) {
                    Text(L10n.string(action.importTitleKey))
                        .font(.system(size: 12, weight: .medium))
                        .foregroundStyle(.primary)
                    status
                        .font(.system(size: 11))
                        .lineLimit(1)
                        .minimumScaleFactor(0.85)
                }
                Spacer(minLength: 0)
            }
            .padding(6)
            .background(ImportStyle.panel, in: RoundedRectangle(cornerRadius: 8))
            .overlay(
                RoundedRectangle(cornerRadius: 8)
                    .strokeBorder(isSelected ? ImportStyle.accent : ImportStyle.hairline, lineWidth: isSelected ? 1.5 : 1)
            )
            .contentShape(RoundedRectangle(cornerRadius: 8))
        }
        .buttonStyle(.plain)
        .help(skipReason.map { L10n.string($0.messageKey) } ?? "")
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
    }

    @ViewBuilder
    private var status: some View {
        if skipReason != nil {
            Text(L10n.string(.importGridWontSave)).foregroundStyle(.orange)
        } else {
            Text(L10n.format(.importGridKept, grid.keptCount(action)))
                .foregroundStyle(.secondary)
                .monospacedDigit()
        }
    }
}

/// Frames playing in a loop at `fps`, nearest-neighbor. Holds the first frame with Reduce Motion.
private struct LoopingSprite: View {
    let frames: [CGImage]
    let fps: Double
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        if !frames.isEmpty {
            TimelineView(.periodic(from: .now, by: 1 / fps)) { context in
                let step = reduceMotion ? 0 : Int(context.date.timeIntervalSinceReferenceDate * fps)
                PixelImage(image: frames[step % frames.count])
                    .aspectRatio(contentMode: .fit)
            }
        }
    }
}

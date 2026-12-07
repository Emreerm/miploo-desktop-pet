import ScreenPetCore
import SwiftUI

/// Step 1. Empty, working and failed states share one large drop zone; a loaded sheet collapses to a row
/// (while it is shown, a drag over the window lights the whole window instead: `WindowDropHighlight`).
struct SheetSection: View {
    @ObservedObject var model: ImportModel
    let isDropTargeted: Bool
    let onChooseFile: () -> Void

    var body: some View {
        if let image = model.sourceImage, !model.isProcessing {
            loadedRow(image)
        } else {
            dropZone
        }
    }

    // MARK: - Loaded

    private func loadedRow(_ image: CGImage) -> some View {
        HStack(spacing: 14) {
            // As wide as the sheet's aspect needs, up to 160 pt, so the name sits right after it.
            PixelImage(image: image)
                .aspectRatio(CGFloat(image.width) / CGFloat(max(image.height, 1)), contentMode: .fit)
                .frame(width: min(160, 44 * CGFloat(image.width) / CGFloat(max(image.height, 1))), height: 44)
                .clipShape(RoundedRectangle(cornerRadius: 4))
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(model.sourceName?.string() ?? "")
                    .font(.system(size: 12, weight: .medium))
                    .lineLimit(1)
                    .truncationMode(.middle)
                Text(model.grid.map { L10n.format(.importGridFoundRows, $0.rows.count) }
                    ?? L10n.format(.importFoundFrames, model.detectedCount))
                    .font(.system(size: 11))
                    .foregroundStyle(.secondary)
            }
            Spacer(minLength: 8)
            Button(L10n.string(.importChooseAnother), action: onChooseFile)
        }
        .padding(10)
        .panel()
    }

    // MARK: - Drop zone

    private var dropZone: some View {
        VStack(spacing: 14) {
            if model.isProcessing {
                ProgressView().controlSize(.regular)
                Text(L10n.string(.importProcessing))
                    .font(.system(size: 12))
                    .foregroundStyle(.secondary)
            } else if let message = model.errorMessage {
                errorContent(message.string())
            } else {
                emptyContent
            }
        }
        .padding(28)
        .frame(maxWidth: .infinity, minHeight: 420)
        .background(
            RoundedRectangle(cornerRadius: 14)
                .fill(isDropTargeted ? ImportStyle.accent.opacity(ImportStyle.dropTargetWash)
                                     : Color.secondary.opacity(0.04))
        )
        .overlay(
            RoundedRectangle(cornerRadius: 14)
                .strokeBorder(isDropTargeted ? ImportStyle.accent : Color.secondary.opacity(0.35),
                              style: StrokeStyle(lineWidth: isDropTargeted ? ImportStyle.dropTargetLineWidth : 1.25,
                                                 dash: ImportStyle.dropDash))
        )
        .accessibilityElement(children: .contain)
        .accessibilityLabel(L10n.string(.importDropAccessibility))
    }

    private var emptyContent: some View {
        VStack(spacing: 14) {
            SheetGlyph()
            VStack(spacing: 4) {
                Text(L10n.string(.importDropTitle))
                    .font(.system(size: 15, weight: .semibold))
                Text(L10n.string(.importDropSubtitle))
                    .font(.system(size: 12))
                    .foregroundStyle(.secondary)
                    .multilineTextAlignment(.center)
            }
            Button(L10n.string(.importChooseFile), action: onChooseFile)
                .controlSize(.large)
        }
    }

    private func errorContent(_ message: String) -> some View {
        VStack(spacing: 12) {
            Image(systemName: "exclamationmark.triangle.fill")
                .font(.system(size: 26))
                .foregroundStyle(.orange)
                .accessibilityHidden(true)
            VStack(spacing: 4) {
                Text(L10n.string(.importFailedTitle))
                    .font(.system(size: 14, weight: .semibold))
                Text(message)
                    .font(.system(size: 12))
                    .foregroundStyle(.secondary)
                    .multilineTextAlignment(.center)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: 460)
            }
            Button(L10n.string(.importChooseFile), action: onChooseFile)
                .controlSize(.large)
        }
        .accessibilityElement(children: .combine)
    }
}

/// Empty-state illustration: a strip of four frame cells on a magenta swatch, the shape of the
/// sheet the user is about to drop.
private struct SheetGlyph: View {
    var body: some View {
        HStack(spacing: 5) {
            ForEach(0..<4, id: \.self) { index in
                RoundedRectangle(cornerRadius: 3)
                    .fill(Color.white.opacity(0.9))
                    .frame(width: 22, height: 28)
                    .overlay(
                        PawPixels()
                            .fill(ImportStyle.accent.opacity(0.85))
                            .frame(width: 12, height: 12)
                            .offset(y: index.isMultiple(of: 2) ? 2 : 0)
                    )
            }
        }
        .padding(8)
        .background(RoundedRectangle(cornerRadius: 6).fill(Color(red: 1, green: 0, blue: 1).opacity(0.75)))
        .rotationEffect(.degrees(-3))
        .shadow(color: .black.opacity(0.12), radius: 6, y: 3)
        .accessibilityHidden(true)
    }
}

/// A 6×6 pixel paw drawn as square cells.
private struct PawPixels: Shape {
    private static let cells: [(Int, Int)] = [
        (0, 1), (2, 0), (3, 0), (5, 1),
        (1, 3), (2, 3), (3, 3), (4, 3),
        (1, 4), (2, 4), (3, 4), (4, 4),
        (2, 5), (3, 5),
    ]

    func path(in rect: CGRect) -> Path {
        let side = min(rect.width, rect.height) / 6
        var path = Path()
        for (x, y) in Self.cells {
            path.addRect(CGRect(x: rect.minX + CGFloat(x) * side, y: rect.minY + CGFloat(y) * side,
                                width: side, height: side))
        }
        return path
    }
}

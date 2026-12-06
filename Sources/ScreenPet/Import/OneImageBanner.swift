import ScreenPetCore
import SwiftUI

/// A band above the action picker, shown while a single-action sheet is on screen: every action can come
/// from one image instead. The button opens the same file panel; an eight-row image goes to the grid review.
struct OneImageBanner: View {
    let onChooseFile: () -> Void

    var body: some View {
        HStack(spacing: 12) {
            GridGlyph()
            VStack(alignment: .leading, spacing: 1) {
                Text(L10n.string(.importOneImageTitle))
                    .font(.system(size: 12, weight: .semibold))
                Text(L10n.string(.importOneImageDetail))
                    .font(.system(size: 11))
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
            .accessibilityElement(children: .combine)
            Spacer(minLength: 8)
            Button(L10n.string(.importOneImageButton), action: onChooseFile)
                .fixedSize()
        }
        .padding(.horizontal, 24)
        .padding(.vertical, 7)
        .background(ImportStyle.accent.opacity(0.06))
    }
}

/// The one-image sheet in miniature: three rows of cells on a magenta swatch, kin to the empty state's strip.
private struct GridGlyph: View {
    var body: some View {
        VStack(spacing: 2) {
            ForEach(0..<3, id: \.self) { _ in
                HStack(spacing: 2) {
                    ForEach(0..<4, id: \.self) { _ in
                        RoundedRectangle(cornerRadius: 1)
                            .fill(Color.white.opacity(0.9))
                            .frame(width: 5, height: 5)
                    }
                }
            }
        }
        .padding(4)
        .background(RoundedRectangle(cornerRadius: 4).fill(Color(red: 1, green: 0, blue: 1).opacity(0.75)))
        .rotationEffect(.degrees(-3))
        .accessibilityHidden(true)
    }
}

/// Drawn over the whole window while a file is dragged over it and the large drop zone is not on screen,
/// in the drop zone's own style: a dashed accent outline on a faint accent wash.
struct WindowDropHighlight: View {
    var body: some View {
        ZStack {
            RoundedRectangle(cornerRadius: 14)
                .fill(ImportStyle.accent.opacity(ImportStyle.dropTargetWash))
            RoundedRectangle(cornerRadius: 14)
                .strokeBorder(ImportStyle.accent,
                              style: StrokeStyle(lineWidth: ImportStyle.dropTargetLineWidth, dash: ImportStyle.dropDash))
            Label(L10n.string(.importDropTitle), systemImage: "arrow.down.doc")
                .font(.system(size: 13, weight: .semibold))
                .padding(.horizontal, 14)
                .padding(.vertical, 8)
                .background(.regularMaterial, in: Capsule())
                .overlay(Capsule().strokeBorder(ImportStyle.accent.opacity(0.5)))
        }
        .padding(8)
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }
}

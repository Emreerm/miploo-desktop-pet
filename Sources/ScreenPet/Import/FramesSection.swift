import ScreenPetCore
import SwiftUI

/// Step 2: the count notice when it differs from the action's, then every frame as a toggle.
struct FramesSection: View {
    @ObservedObject var model: ImportModel

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            if model.hasMismatch {
                mismatchNotice
            }
            ScrollView(.horizontal) {
                HStack(spacing: 8) {
                    ForEach(Array(model.thumbnails.enumerated()), id: \.offset) { index, image in
                        FrameTile(index: index, image: image, isExcluded: model.excluded.contains(index)) {
                            model.toggle(index)
                        }
                    }
                }
                .padding(10)
            }
            .scrollIndicators(.automatic)
            .panel()
            HStack {
                Text(L10n.string(.importFramesHint))
                Spacer()
                Text(L10n.format(.importKeptCount, model.keptIndices.count, model.frames.count))
                    .monospacedDigit()
            }
            .font(.system(size: 11))
            .foregroundStyle(.secondary)
        }
    }

    private var mismatchNotice: some View {
        HStack(alignment: .center, spacing: 12) {
            Image(systemName: "square.split.2x1")
                .font(.system(size: 15))
                .foregroundStyle(.orange)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(L10n.format(.importMismatch, model.detectedCount, model.action.expectedFrameCount))
                    .font(.system(size: 12, weight: .semibold))
                    .monospacedDigit()
                Text(L10n.string(.importMismatchHint))
                    .font(.system(size: 11))
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 8)
            Stepper(value: $model.stepperCount, in: ImportModel.frameCountRange) {
                HStack(spacing: 6) {
                    Text(L10n.string(.importFrameCount))
                        .font(.system(size: 12))
                        .foregroundStyle(.secondary)
                    Text("\(model.stepperCount)")
                        .font(ImportStyle.numeric)
                        .frame(minWidth: 18, alignment: .trailing)
                }
            }
            .fixedSize()
            .disabled(model.isProcessing)
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 9)
        .background(Color.orange.opacity(0.10), in: RoundedRectangle(cornerRadius: 8))
        .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Color.orange.opacity(0.35)))
    }
}

/// One frame: click to leave it out. Left-out frames dim and get a diagonal strike.
private struct FrameTile: View {
    static let side: CGFloat = 62

    let index: Int
    let image: CGImage?
    let isExcluded: Bool
    let toggle: () -> Void

    var body: some View {
        Button(action: toggle) {
            VStack(spacing: 5) {
                ZStack {
                    Checkerboard(cell: 6)
                    if let image {
                        PixelImage(image: image)
                            .aspectRatio(contentMode: .fit)
                            .padding(4)
                            .opacity(isExcluded ? 0.28 : 1)
                    }
                    if isExcluded {
                        StrikeMark()
                            .stroke(ImportStyle.accent, style: StrokeStyle(lineWidth: 2, lineCap: .round))
                            .padding(10)
                    }
                }
                .frame(width: Self.side, height: Self.side)
                .clipShape(RoundedRectangle(cornerRadius: 6))
                .overlay(
                    RoundedRectangle(cornerRadius: 6)
                        .strokeBorder(isExcluded ? ImportStyle.hairline : ImportStyle.accent.opacity(0.55),
                                      lineWidth: isExcluded ? 1 : 1.5)
                )
                Text("\(index + 1)")
                    .font(ImportStyle.numeric)
                    .foregroundStyle(isExcluded ? .tertiary : .secondary)
                    .strikethrough(isExcluded)
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(L10n.format(.importFrameLabel, index + 1))
        .accessibilityValue(L10n.string(isExcluded ? .importFrameExcluded : .importFrameKept))
        .accessibilityAddTraits(isExcluded ? [] : .isSelected)
    }
}

private struct StrikeMark: Shape {
    func path(in rect: CGRect) -> Path {
        var path = Path()
        path.move(to: CGPoint(x: rect.minX, y: rect.maxY))
        path.addLine(to: CGPoint(x: rect.maxX, y: rect.minY))
        return path
    }
}

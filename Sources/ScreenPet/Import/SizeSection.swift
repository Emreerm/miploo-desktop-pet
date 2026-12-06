import ScreenPetCore
import SwiftUI

/// Step 3: the animated preview standing on a floor line, and the scale slider beside it.
struct SizeSection: View {
    @ObservedObject var model: ImportModel

    var body: some View {
        HStack(alignment: .top, spacing: 16) {
            PreviewStage(model: model)
                .frame(width: 300, height: 184)
            VStack(alignment: .leading, spacing: 12) {
                Text(L10n.string(hintKey))
                    .font(.system(size: 12))
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                if model.action == .walk {
                    // Walk is pinned to 1.0; overall size comes from the menu's Pet Size.
                    Label(L10n.string(.importSizeWalkMenu), systemImage: "arrow.up.left.and.arrow.down.right")
                        .font(.system(size: 11))
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                } else {
                    scaleControl
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    private var hintKey: L10n.Key {
        if model.action == .walk { return .importSizeHintWalk }
        return model.walkReference == nil ? .importSizeHintNoWalk : .importSizeHintMatch
    }

    private var scaleControl: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(alignment: .firstTextBaseline) {
                Text(L10n.string(.importScale))
                    .font(.system(size: 12, weight: .medium))
                Spacer()
                Text(String(format: "%.2f×", model.scale))
                    .font(ImportStyle.numeric)
                    .foregroundStyle(ImportStyle.accent)
            }
            Slider(value: $model.scale, in: ImportModel.scaleRange) {
                Text(L10n.string(.importScale))
            } minimumValueLabel: {
                Text("0.3").font(.system(size: 10)).foregroundStyle(.tertiary)
            } maximumValueLabel: {
                Text("2.0").font(.system(size: 10)).foregroundStyle(.tertiary)
            }
            .labelsHidden()
            .tint(ImportStyle.accent)
            .accessibilityValue(String(format: "%.2f", model.scale))
            if abs(model.scale - model.suggestedScale) >= 0.005 {
                Button {
                    model.resetScale()
                } label: {
                    Label(String(format: "%@ %.2f×", L10n.string(.importResetScale), model.suggestedScale),
                          systemImage: "arrow.uturn.backward")
                }
                .buttonStyle(.borderless)
                .font(.system(size: 11))
                .foregroundStyle(ImportStyle.accent)
            }
        }
    }
}

/// The kept frames playing at the action's fps over a checkerboard. Pixel sizes are fixed to the walk
/// frame (or the frames themselves without walk), so moving the slider visibly grows and shrinks the pet.
private struct PreviewStage: View {
    @ObservedObject var model: ImportModel
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    private static let floorInset: CGFloat = 26
    /// Share of the stage height the reference stands at, leaving room to scale up.
    private static let referenceShare: CGFloat = 0.42

    var body: some View {
        GeometryReader { proxy in
            ZStack(alignment: .bottom) {
                Checkerboard(cell: 10)
                floorLine
                sprites(in: proxy.size)
            }
            .frame(width: proxy.size.width, height: proxy.size.height)
        }
        .clipShape(RoundedRectangle(cornerRadius: ImportStyle.cornerRadius))
        .overlay(RoundedRectangle(cornerRadius: ImportStyle.cornerRadius).strokeBorder(ImportStyle.hairline))
        .accessibilityElement()
        .accessibilityLabel(L10n.string(.importPreviewLabel))
    }

    private var floorLine: some View {
        Rectangle()
            .fill(Color.secondary.opacity(0.45))
            .frame(height: 1)
            .padding(.horizontal, 14)
            .padding(.bottom, Self.floorInset)
    }

    @ViewBuilder
    private func sprites(in size: CGSize) -> some View {
        if let metrics = model.frameMetrics {
            let ghost = model.action == .walk ? nil : model.walkReference
            let reference = (ghost != nil ? model.walkMetrics : nil) ?? metrics
            let pointsPerPixel = size.height * Self.referenceShare / max(reference.standingHeight, 1)
            ZStack(alignment: .bottom) {
                if let ghost, let walk = model.walkMetrics {
                    sprite(PixelImage(image: ghost), metrics: walk, scale: pointsPerPixel)
                        .opacity(0.3)
                }
                let actionScale = ScaleEstimator.effectiveScale(for: model.action, requested: model.scale)
                animatedFrame(metrics: metrics, scale: pointsPerPixel * actionScale)
            }
            .padding(.bottom, Self.floorInset)
        }
    }

    private func sprite<V: View>(_ view: V, metrics: SpriteMetrics, scale: CGFloat) -> some View {
        view
            .frame(width: metrics.width * scale, height: metrics.height * scale)
            .offset(y: metrics.bottomInset * scale)
    }

    @ViewBuilder
    private func animatedFrame(metrics: SpriteMetrics, scale: CGFloat) -> some View {
        let kept = model.keptIndices
        let fps = model.action.defaultFPS
        if !kept.isEmpty {
            TimelineView(.periodic(from: .now, by: 1 / fps)) { context in
                let step = reduceMotion ? 0 : Int(context.date.timeIntervalSinceReferenceDate * fps)
                let index = kept[step % kept.count]
                if model.thumbnails.indices.contains(index), let image = model.thumbnails[index] {
                    sprite(PixelImage(image: image), metrics: metrics, scale: scale)
                }
            }
        }
    }
}

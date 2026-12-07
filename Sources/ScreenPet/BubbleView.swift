import AppKit

/// What one bubble looks like at one moment: the art, the line, how much of it shows and where the tail sits.
struct BubbleDrawing: Equatable {
    /// Screen points per bubble pixel, whatever the pet size.
    static let pointsPerPixel = 2
    /// Cream pixels between the body's edge and the text, left and right.
    static let textPadding = 5

    enum Stage: Equatable {
        /// Half size, anchored at the tail's tip, no text.
        case popIn
        /// Full size with the first `visible` characters.
        case text(visible: Int)
    }

    let width: Int          // bubble pixels
    let tailX: Int          // bubble pixels from the left edge
    let stage: Stage

    /// Device pixels per bubble pixel on a screen with `backing` device pixels per point.
    static func scale(backing: Int) -> Int {
        pointsPerPixel * max(backing, 1)
    }

    /// Bubble width in bubble pixels for `text`.
    static func width(for text: BubbleText, art: BubbleArt) -> Int {
        max(art.minimumWidth, art.leftEdge + textPadding + text.width + textPadding + art.rightEdge)
    }

    /// The whole window's image, `backing` device pixels per point.
    func image(art: BubbleArt, text: BubbleText, backing: Int) -> CGImage? {
        let scale = Self.scale(backing: backing)
        let size = (width: width * scale, height: art.height * scale)
        guard let space = CGColorSpace(name: CGColorSpace.sRGB),
              let context = CGContext(data: nil, width: size.width, height: size.height, bitsPerComponent: 8,
                                      bytesPerRow: 0, space: space,
                                      bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        context.interpolationQuality = .none
        switch stage {
        case .popIn:
            // Half size with the tip where the full bubble's tip will be; at least one device pixel per pixel.
            let half = max(scale / 2, 1)
            guard let small = art.image(width: width, tailX: tailX, scale: half) else { return nil }
            let tip = CGFloat(tailX) + CGFloat(art.tailTip)
            let x = (tip * CGFloat(scale) - tip * CGFloat(half)).rounded()
            context.draw(small, in: CGRect(x: x, y: 0, width: CGFloat(small.width), height: CGFloat(small.height)))
        case let .text(visible):
            guard let full = art.image(width: width, tailX: tailX, scale: scale) else { return nil }
            context.draw(full, in: CGRect(x: 0, y: 0, width: size.width, height: size.height))
            // A layout made for another backing scale (the bubble moved screens) is rasterized again.
            let line = text.scale == scale ? text : BubbleText(text.text, scale: scale)
            line.draw(in: context, visible: visible, origin: textOrigin(art: art, text: line, scale: scale),
                      color: art.ink.cgColor)
        }
        return context.makeImage()
    }

    /// Text centered in the cream body; capitals optically centered in the cream rows (shadow rows excluded),
    /// any odd pixel going below.
    private func textOrigin(art: BubbleArt, text: BubbleText, scale: Int) -> CGPoint {
        let inner = width - art.leftEdge - art.rightEdge
        let left = art.leftEdge + (inner - text.width) / 2
        let rows = art.textRows.count
        let capTop = art.textRows.lowerBound + (rows - PixelFont.shared.capHeight) / 2
        let baselineFromTop = capTop + PixelFont.shared.capHeight
        return CGPoint(x: left * scale, y: (art.height - baselineFromTop) * scale)
    }
}

private extension BubbleArt.Pixel {
    var cgColor: CGColor {
        CGColor(srgbRed: CGFloat(r) / 255, green: CGFloat(g) / 255, blue: CGFloat(b) / 255, alpha: 1)
    }
}

/// Shows a finished bubble image with nearest-neighbor scaling; never takes mouse events.
final class BubbleView: NSView {
    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        wantsLayer = true
        layerContentsRedrawPolicy = .never
    }

    required init?(coder: NSCoder) {
        nil
    }

    override func makeBackingLayer() -> CALayer {
        let layer = CALayer()
        layer.magnificationFilter = .nearest
        layer.minificationFilter = .nearest
        layer.contentsGravity = .resize
        layer.actions = ["contents": NSNull(), "bounds": NSNull(), "position": NSNull()]
        return layer
    }

    func show(_ image: CGImage) {
        layer?.contents = image
    }

    override func hitTest(_ point: NSPoint) -> NSView? { nil }
}

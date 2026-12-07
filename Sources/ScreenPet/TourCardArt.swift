import AppKit

/// The card's pixel drawing, in the speech bubble's language: one card pixel is `TourCardArt.unit` points, drawn
/// with hard edges in the bubble's three colors (ink outline, paper body, lilac shadow inside the right and bottom
/// edges), corners stepped like the bubble's. Rows are counted from the top.
struct PixelCanvas {
    enum Color: UInt8 {
        case clear, ink, paper, lilac

        var nsColor: NSColor? {
            switch self {
            case .clear: return nil
            case .ink: return TourCardArt.ink
            case .paper: return TourCardArt.paper
            case .lilac: return TourCardArt.lilac
            }
        }
    }

    let width: Int
    let height: Int
    private var cells: [Color]

    init(width: Int, height: Int) {
        self.width = max(width, 1)
        self.height = max(height, 1)
        cells = Array(repeating: .clear, count: self.width * self.height)
    }

    subscript(x: Int, y: Int) -> Color {
        get { contains(x, y) ? cells[y * width + x] : .clear }
        set { if contains(x, y) { cells[y * width + x] = newValue } }
    }

    func contains(_ x: Int, _ y: Int) -> Bool {
        (0..<width).contains(x) && (0..<height).contains(y)
    }

    mutating func fill(x: Int, y: Int, width: Int, height: Int, _ color: Color) {
        for row in y..<(y + height) {
            for column in x..<(x + width) { self[column, row] = color }
        }
    }

    /// Fills `inside` with paper, its edge (any of the four neighbours outside) with ink and the paper pixels just
    /// inside the right and bottom ink with lilac, as the bubble does.
    mutating func paintShape(_ inside: (Int, Int) -> Bool) {
        func isEdge(_ x: Int, _ y: Int) -> Bool {
            inside(x, y) && (!inside(x - 1, y) || !inside(x + 1, y) || !inside(x, y - 1) || !inside(x, y + 1))
        }
        for y in 0..<height {
            for x in 0..<width where inside(x, y) {
                if isEdge(x, y) {
                    self[x, y] = .ink
                } else {
                    self[x, y] = isEdge(x + 1, y) || isEdge(x, y + 1) ? .lilac : .paper
                }
            }
        }
    }

    /// Fills each card pixel as a `unit`-point square in the current (flipped) graphics context. Whole points
    /// only, so nothing is antialiased.
    func fillFlipped(unit: CGFloat) {
        for y in 0..<height {
            var x = 0
            while x < width {
                let color = self[x, y]
                var end = x + 1
                while end < width, self[end, y] == color { end += 1 }
                if let nsColor = color.nsColor {
                    nsColor.setFill()
                    NSRect(x: CGFloat(x) * unit, y: CGFloat(y) * unit, width: CGFloat(end - x) * unit, height: unit).fill()
                }
                x = end
            }
        }
    }

    /// Each card pixel as a `scale`×`scale` block of device pixels, then `overlay` (y up, device pixels).
    func image(scale: Int, overlay: (CGContext) -> Void = { _ in }) -> CGImage? {
        let scale = max(scale, 1)
        guard let space = CGColorSpace(name: CGColorSpace.sRGB),
              let context = CGContext(data: nil, width: width * scale, height: height * scale, bitsPerComponent: 8,
                                      bytesPerRow: 0, space: space,
                                      bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        context.setShouldAntialias(false)
        context.interpolationQuality = .none
        for y in 0..<height {
            var x = 0
            while x < width {
                let color = self[x, y]
                var end = x + 1
                while end < width, self[end, y] == color { end += 1 }
                if let nsColor = color.nsColor {
                    context.setFillColor(nsColor.cgColor)
                    context.fill(CGRect(x: x * scale, y: (height - 1 - y) * scale, width: (end - x) * scale, height: scale))
                }
                x = end
            }
        }
        overlay(context)
        return context.makeImage()
    }
}

enum TourCardArt {
    /// Points per card pixel, as in the speech bubble.
    static let unit: CGFloat = CGFloat(BubbleDrawing.pointsPerPixel)
    static let ink = NSColor(srgbRed: 0x2C / 255, green: 0x18 / 255, blue: 0x3C / 255, alpha: 1)
    static let paper = NSColor(srgbRed: 0xF8 / 255, green: 0xEC / 255, blue: 0xD4 / 255, alpha: 1)
    static let lilac = NSColor(srgbRed: 0xC8 / 255, green: 0xB8 / 255, blue: 0xE0 / 255, alpha: 1)

    /// Rows of the tail above the body; its tip is one pixel wide.
    static let tailHeight = 6
    /// How far each of the body's top and bottom rows is set in from the side, like the bubble's corners.
    private static let cornerInsets = [5, 3, 2, 1, 1]

    /// The card's outline: a body `width`×`bodyHeight` under a tail whose tip is at column `tailX`.
    static func card(width: Int, bodyHeight: Int, tailX: Int) -> PixelCanvas {
        var canvas = PixelCanvas(width: width, height: tailHeight + bodyHeight)
        let tip = min(max(tailX, cornerInsets[0] + tailHeight), width - 1 - cornerInsets[0] - tailHeight)
        canvas.paintShape { x, y in
            guard x >= 0, x < width, y >= 0, y < tailHeight + bodyHeight else { return false }
            if y < tailHeight { return abs(x - tip) <= y }
            let row = y - tailHeight
            let fromEdge = min(row, bodyHeight - 1 - row)
            let inset = fromEdge < cornerInsets.count ? cornerInsets[fromEdge] : 0
            return x >= inset && x < width - inset
        }
        return canvas
    }

    /// A small paw, 11×8 pixels, in ink.
    static func drawPaw(on canvas: inout PixelCanvas, x: Int, y: Int) {
        let rows = [
            "...##.##...",
            "...##.##...",
            "##.......##",
            "##..###..##",
            "...#####...",
            "..#######..",
            "..#######..",
            "...##.##...",
        ]
        for (row, line) in rows.enumerated() {
            for (column, mark) in line.enumerated() where mark == "#" { canvas[x + column, y + row] = .ink }
        }
    }

    static let pawSize = (width: 11, height: 8)
    static let badgeSize = 11

    /// A step number's square: ink with its corners cut.
    static func drawBadge(on canvas: inout PixelCanvas, x: Int, y: Int) {
        canvas.fill(x: x, y: y, width: badgeSize, height: badgeSize, .ink)
        for (cx, cy) in [(x, y), (x + badgeSize - 1, y), (x, y + badgeSize - 1), (x + badgeSize - 1, y + badgeSize - 1)] {
            canvas[cx, cy] = .paper
        }
    }

    /// A lilac rule one pixel high.
    static func drawRule(on canvas: inout PixelCanvas, x: Int, y: Int, width: Int) {
        canvas.fill(x: x, y: y, width: width, height: 1, .lilac)
    }

    /// `text` in the pixel font, one font pixel per card pixel: first ink column at `x`, baseline under row
    /// `baselineRow` (rows from the top of a canvas `canvasHeight` rows high), `scale` device pixels per card pixel.
    static func draw(_ text: BubbleText, in context: CGContext, x: Int, baselineRow: Int, canvasHeight: Int,
                     scale: Int, color: NSColor) {
        text.draw(in: context, visible: text.count,
                  origin: CGPoint(x: x * scale, y: (canvasHeight - baselineRow) * scale), color: color.cgColor)
    }
}

/// A button drawn in the card's pixel language: an ink outline with cut corners, a paper (or, for the main
/// button, ink) face with a lilac shadow row, the label in the system font. Pressed, the face drops one pixel.
/// Focused (key window, first responder), a second ink outline shows around it. Takes the first click, so the
/// card works without activating the app.
final class PixelButton: NSButton {
    private let isMain: Bool
    private var isPressedDown = false

    init(title: String, isMain: Bool, target: AnyObject?, action: Selector) {
        self.isMain = isMain
        super.init(frame: .zero)
        self.title = title
        self.target = target
        self.action = action
        isBordered = false
        setButtonType(.momentaryPushIn)
        font = NSFont.systemFont(ofSize: 12, weight: .semibold)
        focusRingType = .none
    }

    required init?(coder: NSCoder) {
        nil
    }

    /// Fits `title` (and `alternateTitles`, so a later swap does not resize it) with room for the frame.
    func fittingWidth(alternateTitles: [String] = []) -> CGFloat {
        let attributes: [NSAttributedString.Key: Any] = [.font: font ?? NSFont.systemFont(ofSize: 12)]
        let widest = ([title] + alternateTitles).map { ($0 as NSString).size(withAttributes: attributes).width }.max() ?? 0
        let unit = TourCardArt.unit
        return ((widest + 28) / unit).rounded(.up) * unit
    }

    static let height: CGFloat = 14 * TourCardArt.unit

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func mouseDown(with event: NSEvent) {
        isPressedDown = true
        needsDisplay = true
        super.mouseDown(with: event)
        isPressedDown = false
        needsDisplay = true
    }

    override func draw(_ dirtyRect: NSRect) {
        let unit = TourCardArt.unit
        let columns = Int((bounds.width / unit).rounded(.down)), rows = Int((bounds.height / unit).rounded(.down))
        guard columns > 4, rows > 4 else { return }
        let focused = window?.isKeyWindow == true && window?.firstResponder === self
        let inset = 1
        let pressed = isPressedDown || isHighlighted
        var canvas = PixelCanvas(width: columns, height: rows)
        // The face sits one pixel lower when pressed; its shadow row is then hidden.
        let top = inset + (pressed ? 1 : 0), faceHeight = rows - 2 * inset - 1
        canvas.paintShape { x, y in
            guard x >= inset, x < columns - inset, y >= top, y < top + faceHeight else { return false }
            let corner = (x == inset || x == columns - inset - 1) && (y == top || y == top + faceHeight - 1)
            return !corner
        }
        if isMain {
            for y in top..<(top + faceHeight) {
                for x in inset..<(columns - inset) where canvas[x, y] == .paper || canvas[x, y] == .lilac {
                    canvas[x, y] = .ink
                }
            }
        }
        if !pressed {
            canvas.fill(x: inset + 1, y: top + faceHeight, width: columns - 2 * inset - 2, height: 1, .ink)
        }
        if focused {
            canvas.paintFocusRing(columns: columns, rows: rows)
        }
        canvas.fillFlipped(unit: unit)
        drawLabel(faceTop: CGFloat(top) * unit, faceHeight: CGFloat(faceHeight) * unit)
    }

    private func drawLabel(faceTop: CGFloat, faceHeight: CGFloat) {
        let attributes: [NSAttributedString.Key: Any] = [
            .font: font ?? NSFont.systemFont(ofSize: 12),
            .foregroundColor: isMain ? TourCardArt.paper : TourCardArt.ink,
        ]
        let size = (title as NSString).size(withAttributes: attributes)
        // `draw(_:)` runs in a flipped context for buttons, so y grows downward. The line box holds descender
        // room below the capitals; one point up centers what shows.
        let origin = NSPoint(x: ((bounds.width - size.width) / 2).rounded(),
                             y: (faceTop + (faceHeight - size.height) / 2).rounded() - 1)
        (title as NSString).draw(at: origin, withAttributes: attributes)
    }

    override var isFlipped: Bool { true }
}

private extension PixelCanvas {
    /// One ink pixel around the button's edge, corners cut: the keyboard focus.
    mutating func paintFocusRing(columns: Int, rows: Int) {
        for x in 1..<(columns - 1) {
            self[x, 0] = .ink
            self[x, rows - 1] = .ink
        }
        for y in 1..<(rows - 1) {
            self[0, y] = .ink
            self[columns - 1, y] = .ink
        }
    }
}

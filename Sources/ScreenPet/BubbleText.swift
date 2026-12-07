import CoreGraphics
import CoreText
import Foundation

/// The bubble's font and its pixel grid. Pixelify Sans builds every glyph from squares 90.75 font units wide,
/// on a grid that starts 60 units right of the glyph origin and 12 units below the baseline; each square
/// overlaps its neighbours by about 10 units. Glyphs are rasterized here, not by Core Text (whose aliased
/// rendering snaps glyph origins and fills every touched pixel, which adds a row or column): each device pixel
/// whose center lies inside the outline is filled, on a grid shifted by half the overlap. At one font pixel =
/// `scale` device pixels every square then lands exactly on the bubble's own pixels; the font's few
/// half-pixel details (breve, cedilla) keep their shape at device resolution.
struct PixelFont {
    static let fileName = "PixelifySans.ttf"
    /// The Regular (400) instance of the variable font: one-pixel strokes, like the bubble's one-pixel outline.
    private static let postScriptName = "PixelifySans-Regular"

    /// Font units per font pixel.
    let unitsPerPixel: CGFloat
    /// The pixel grid's origin relative to the glyph origin, in font units.
    let gridOrigin: CGPoint
    /// The font at one point per font unit.
    let unitFont: CTFont

    /// Pixelify Sans when it is registered, otherwise the system monospaced font on an 11-pixel em.
    static let shared: PixelFont = {
        let pixel = CTFontCreateWithName(postScriptName as CFString, 1, nil)
        if CTFontCopyPostScriptName(pixel) as String == postScriptName {
            return PixelFont(font: pixel, unitsPerPixel: 90.75, gridOrigin: CGPoint(x: 60 + 5, y: -12 + 4.5))
        }
        let fallback = CTFontCreateUIFontForLanguage(.userFixedPitch, 1, nil) ?? pixel
        return PixelFont(font: fallback, unitsPerPixel: CGFloat(CTFontGetUnitsPerEm(fallback)) / 11, gridOrigin: .zero)
    }()

    private init(font: CTFont, unitsPerPixel: CGFloat, gridOrigin: CGPoint) {
        let unitsPerEm = CGFloat(CTFontGetUnitsPerEm(font))
        unitFont = CTFontCreateCopyWithAttributes(font, unitsPerEm, nil, nil)
        self.unitsPerPixel = unitsPerPixel
        self.gridOrigin = gridOrigin
        capHeight = 1
        let ink = pixels(of: glyphs(for: "H"), scale: 1).reduce(CGRect.null) { $0.union($1) }
        capHeight = ink.isNull ? 1 : max(1, Int(ink.maxY))
    }

    /// Height of a capital letter in font pixels, measured once from "H".
    private(set) var capHeight: Int

    func glyphs(for character: Character) -> [CGGlyph] {
        var units = Array(String(character).utf16)
        var glyphs = [CGGlyph](repeating: 0, count: units.count)
        CTFontGetGlyphsForCharacters(unitFont, &units, &glyphs, units.count)
        return glyphs.filter { $0 != 0 }
    }

    /// Advance of `glyphs` drawn together, in whole font pixels (at least one).
    func advance(of glyphs: [CGGlyph]) -> Int {
        var units: CGFloat = 0
        for var glyph in glyphs {
            units += CTFontGetAdvancesForGlyphs(unitFont, .horizontal, &glyph, nil, 1)
        }
        return max(1, Int((units / unitsPerPixel).rounded()))
    }

    /// Filled device pixels of `glyphs` at `scale` device pixels per font pixel, as one-pixel-high runs;
    /// x from the grid origin, y up from the baseline.
    func pixels(of glyphs: [CGGlyph], scale: Int) -> [CGRect] {
        let perUnit = CGFloat(max(scale, 1)) / unitsPerPixel
        var runs: [CGRect] = []
        for glyph in glyphs {
            guard let path = CTFontCreatePathForGlyph(unitFont, glyph, nil), !path.isEmpty else { continue }
            let box = path.boundingBoxOfPath
            let columns = Int(((box.minX - gridOrigin.x) * perUnit).rounded(.down))...Int(((box.maxX - gridOrigin.x) * perUnit).rounded(.up))
            let rows = Int(((box.minY - gridOrigin.y) * perUnit).rounded(.down))...Int(((box.maxY - gridOrigin.y) * perUnit).rounded(.up))
            for row in rows {
                var start: Int?
                for column in columns.lowerBound...(columns.upperBound + 1) {
                    let center = CGPoint(x: (CGFloat(column) + 0.5) / perUnit + gridOrigin.x,
                                         y: (CGFloat(row) + 0.5) / perUnit + gridOrigin.y)
                    let inside = column <= columns.upperBound && path.contains(center, using: .winding)
                    if inside, start == nil { start = column }
                    if !inside, let first = start {
                        runs.append(CGRect(x: first, y: row, width: column - first, height: 1))
                        start = nil
                    }
                }
            }
        }
        return runs
    }
}

/// One line laid out on whole font pixels and rasterized at one scale: each character starts at a whole
/// font pixel and advances by its rounded width, so the reveal never shifts what is already shown.
struct BubbleText {
    let text: String
    /// Device pixels per font pixel this layout was rasterized for.
    let scale: Int
    /// Each character's filled device pixels, x from the line's first ink pixel, y up from the baseline.
    private let characters: [[CGRect]]
    /// Ink width in font pixels.
    let width: Int
    /// Characters, as `SpeechSession` counts them.
    var count: Int { characters.count }

    init(_ text: String, scale: Int, font: PixelFont = .shared) {
        let scale = max(scale, 1)
        self.text = text
        self.scale = scale
        var placed: [[CGRect]] = []
        var cache: [Character: (pixels: [CGRect], advance: Int)] = [:]
        var x = 0
        for character in text {
            let shape = cache[character] ?? {
                let glyphs = font.glyphs(for: character)
                return (font.pixels(of: glyphs, scale: scale), font.advance(of: glyphs))
            }()
            cache[character] = shape
            placed.append(shape.pixels.map { $0.offsetBy(dx: CGFloat(x * scale), dy: 0) })
            x += shape.advance
        }
        let ink = placed.joined().reduce(CGRect.null) { $0.union($1) }
        // Shift so the first ink column is at a whole font pixel's left edge.
        let left = ink.isNull ? 0 : Int((ink.minX / CGFloat(scale)).rounded(.down))
        characters = placed.map { $0.map { $0.offsetBy(dx: CGFloat(-left * scale), dy: 0) } }
        width = ink.isNull ? 0 : Int((ink.maxX / CGFloat(scale)).rounded(.up)) - left
    }

    /// Fills the first `visible` characters in `color`, the first ink pixel at `origin.x` and the baseline at
    /// `origin.y`, in device pixels (y up). Whole-pixel rectangles only, so nothing is antialiased.
    func draw(in context: CGContext, visible: Int, origin: CGPoint, color: CGColor) {
        context.saveGState()
        defer { context.restoreGState() }
        context.setShouldAntialias(false)
        context.setFillColor(color)
        context.translateBy(x: origin.x, y: origin.y)
        for rects in characters.prefix(max(visible, 0)) where !rects.isEmpty {
            context.fill(rects)
        }
    }
}

import AppKit
import CoreText
import Foundation
import ImageIO

// Fixture generator for the Windows tour card art tests (TourCardArtTests). Built by generate.sh together with the
// unmodified Sources/ScreenPet/TourCardArt.swift, BubbleText.swift, BubbleArt.swift and BubbleView.swift, plus the
// AppResources stub below. Usage: gen <resources dir> <output dir>

let resources = URL(fileURLWithPath: CommandLine.arguments[1])
let output = URL(fileURLWithPath: CommandLine.arguments[2])

enum AppResources {
    static func url(_ name: String) -> URL? {
        let url = resources.appendingPathComponent(name)
        return FileManager.default.fileExists(atPath: url.path) ? url : nil
    }
}

// As AppResources.registerFonts in the app: process-only registration, before PixelFont.shared is touched.
var error: Unmanaged<CFError>?
guard CTFontManagerRegisterFontsForURL(AppResources.url(PixelFont.fileName)! as CFURL, .process, &error) else {
    fatalError("font registration failed")
}
let font = PixelFont.shared
guard CTFontCopyPostScriptName(font.unitFont) as String == "PixelifySans-Regular" else { fatalError("fallback font") }

// MARK: - Images

/// Straight RGBA bytes of `image` (every pixel is fully opaque or fully clear, so premultiplied bytes are the colours).
func rgba(_ image: CGImage) -> [UInt8] {
    var bytes = [UInt8](repeating: 0, count: image.width * image.height * 4)
    bytes.withUnsafeMutableBytes { buffer in
        let context = CGContext(data: buffer.baseAddress, width: image.width, height: image.height, bitsPerComponent: 8,
                                bytesPerRow: image.width * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                                bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
        context.interpolationQuality = .none
        context.draw(image, in: CGRect(x: 0, y: 0, width: image.width, height: image.height))
    }
    for i in stride(from: 3, to: bytes.count, by: 4) where bytes[i] != 0 && bytes[i] != 255 {
        fatalError("a partly transparent pixel")
    }
    return bytes
}

let crcTable: [UInt32] = (0..<256).map { n in
    (0..<8).reduce(UInt32(n)) { c, _ in c & 1 != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1 }
}

func crc32(_ bytes: [UInt8]) -> UInt32 {
    ~bytes.reduce(~UInt32(0)) { crcTable[Int(($0 ^ UInt32($1)) & 0xFF)] ^ ($0 >> 8) }
}

func bigEndian(_ value: UInt32) -> [UInt8] {
    [UInt8(value >> 24), UInt8(value >> 16 & 0xFF), UInt8(value >> 8 & 0xFF), UInt8(value & 0xFF)]
}

/// zlib stream: header, raw deflate (Foundation's .zlib is RFC 1951), Adler-32.
func zlib(_ bytes: [UInt8]) -> [UInt8] {
    let deflated = try! (Data(bytes) as NSData).compressed(using: .zlib) as Data
    var a: UInt32 = 1, b: UInt32 = 0
    for byte in bytes {
        a = (a + UInt32(byte)) % 65521
        b = (b + a) % 65521
    }
    return [0x78, 0xDA] + [UInt8](deflated) + bigEndian(b << 16 | a)
}

/// Writes `image` as an 8-bit palette PNG with a tRNS chunk (lossless: at most 256 colours, alpha 0 or 255), then
/// reads it back with ImageIO and checks every byte.
func writePNG(_ image: CGImage, _ name: String) {
    let pixels = rgba(image)
    var palette: [UInt32: UInt8] = [:], colours: [UInt32] = []
    var raw: [UInt8] = []
    raw.reserveCapacity(pixels.count / 4 + image.height)
    for y in 0..<image.height {
        raw.append(0) // filter: none
        for x in 0..<image.width {
            let i = (y * image.width + x) * 4
            let key = UInt32(pixels[i]) << 24 | UInt32(pixels[i + 1]) << 16 | UInt32(pixels[i + 2]) << 8 | UInt32(pixels[i + 3])
            if palette[key] == nil {
                guard colours.count < 256 else { fatalError("more than 256 colours") }
                palette[key] = UInt8(colours.count)
                colours.append(key)
            }
            raw.append(palette[key]!)
        }
    }
    func chunk(_ type: String, _ data: [UInt8]) -> [UInt8] {
        let body = [UInt8](type.utf8) + data
        return bigEndian(UInt32(data.count)) + body + bigEndian(crc32(body))
    }
    var png: [UInt8] = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]
    png += chunk("IHDR", bigEndian(UInt32(image.width)) + bigEndian(UInt32(image.height)) + [8, 3, 0, 0, 0])
    png += chunk("PLTE", colours.flatMap { [UInt8($0 >> 24), UInt8($0 >> 16 & 0xFF), UInt8($0 >> 8 & 0xFF)] })
    png += chunk("tRNS", colours.map { UInt8($0 & 0xFF) })
    png += chunk("IDAT", zlib(raw))
    png += chunk("IEND", [])
    let url = output.appendingPathComponent(name)
    try! Data(png).write(to: url)
    guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
          let back = CGImageSourceCreateImageAtIndex(source, 0, nil),
          back.width == image.width, back.height == image.height, rgba(back) == pixels else {
        fatalError("\(name) does not read back")
    }
}

// MARK: - Cases

/// Device pixels per card pixel written: the Mac's own are 2, 4 and 6 (`TourCardArt.unit` × backing 1, 2, 3);
/// Windows uses round-half-up(2 × display scale): 2, 3 (125 %, 150 %), 4 (175 %, 200 %), 5 (225 %, 250 %), 6.
/// `PixelCanvas.image(scale:)` and `BubbleText(scale:)` take any whole scale, so 1, 3 and 5 come from the same calls.
let scales = [1, 2, 3, 4, 5, 6]

func json(_ value: Any) -> String {
    let data = try! JSONSerialization.data(withJSONObject: value, options: [.sortedKeys, .withoutEscapingSlashes])
    return String(data: data, encoding: .utf8)!
}

var entries: [[String: Any]] = []

func write(_ name: String, _ entry: [String: Any], scales: [Int], image: (Int) -> CGImage?) {
    var entry = entry
    var files: [String: String] = [:]
    for scale in scales {
        guard let made = image(scale) else { fatalError("\(name)@\(scale): no image") }
        writePNG(made, "\(name)@\(scale).png")
        files["\(scale)"] = "\(name)@\(scale).png"
    }
    entry["name"] = name
    entry["files"] = files
    entries.append(entry)
}

// The card's outline (TourCardArt.card): tail positions inside, at and past both clamps, and bodies shorter than the
// stepped corners.
let shapes: [(width: Int, bodyHeight: Int, tailX: Int)] = [
    (172, 40, 86), (172, 40, 0), (172, 40, 11), (172, 40, 12), (172, 40, 160), (172, 40, 1000), (172, 40, -5),
    (40, 30, 20), (24, 12, 3), (20, 12, 10), (40, 5, 20), (40, 9, 20), (40, 10, 20), (3, 2, 0), (1, 1, 0),
]
for shape in shapes {
    let name = "card-\(shape.width)x\(shape.bodyHeight)-tail\(shape.tailX)"
    let canvas = TourCardArt.card(width: shape.width, bodyHeight: shape.bodyHeight, tailX: shape.tailX)
    write(name, ["kind": "card", "width": shape.width, "bodyHeight": shape.bodyHeight, "tailX": shape.tailX],
          scales: shape.width == 172 && shape.tailX == 86 ? scales : [1, 3]) { canvas.image(scale: $0) }
}

// The pieces, each on a small clear canvas, partly off it to pin the clipping.
for (name, x, y) in [("paw", 2, 2), ("paw-clipped", -3, 7)] {
    var canvas = PixelCanvas(width: 15, height: 12)
    TourCardArt.drawPaw(on: &canvas, x: x, y: y)
    write(name, ["kind": "paw", "canvasWidth": 15, "canvasHeight": 12, "x": x, "y": y], scales: [1, 3]) {
        canvas.image(scale: $0)
    }
}
for (name, x, y) in [("badge", 2, 2), ("badge-clipped", 8, -4)] {
    var canvas = PixelCanvas(width: 15, height: 15)
    TourCardArt.drawBadge(on: &canvas, x: x, y: y)
    write(name, ["kind": "badge", "canvasWidth": 15, "canvasHeight": 15, "x": x, "y": y], scales: [1, 3]) {
        canvas.image(scale: $0)
    }
}
do {
    var canvas = PixelCanvas(width: 20, height: 3)
    TourCardArt.drawRule(on: &canvas, x: 2, y: 1, width: 16)
    write("rule", ["kind": "rule", "canvasWidth": 20, "canvasHeight": 3, "x": 2, "y": 1, "width": 16], scales: [1, 3]) {
        canvas.image(scale: $0)
    }
}

// The whole pixel layer, as TourCardContent.paint(tailX:backing:) draws it (the same calls, in the same order, with
// its constants: 172 columns, the content 8 card pixels from the body's edge, the title at the text column, 48 points
// = 24 card pixels), for given rows: on the Mac the rows come from the system-font layout, which Windows does on its
// own. `scale` here is paint's `Int(unit) * backing`.
struct Layer {
    let name: String
    let title: String
    let tailX: Int
    let rows: Int          // card rows in all (paint's `size.height / unit`)
    let ruleRows: [Int]
    let badgeRows: [Int]
}
let pawRow = TourCardArt.tailHeight + 7
let layers = [
    Layer(name: "layer-en", title: "Make your own pet", tailX: 140, rows: 150, ruleRows: [27, 128], badgeRows: [34, 62, 96]),
    Layer(name: "layer-tr", title: "Kendi petini yap", tailX: 30, rows: 156, ruleRows: [27, 134], badgeRows: [34, 66, 101]),
]
let columns = 172, side = 8, titleColumn = 24
for layer in layers {
    var canvas = TourCardArt.card(width: columns, bodyHeight: layer.rows - TourCardArt.tailHeight, tailX: layer.tailX)
    TourCardArt.drawPaw(on: &canvas, x: side, y: pawRow)
    for row in layer.ruleRows {
        TourCardArt.drawRule(on: &canvas, x: side, y: row, width: columns - 2 * side)
    }
    for row in layer.badgeRows {
        TourCardArt.drawBadge(on: &canvas, x: side, y: row)
    }
    let capHeight = PixelFont.shared.capHeight
    write(layer.name, ["kind": "layer", "title": layer.title, "tailX": layer.tailX, "rows": layer.rows,
                       "ruleRows": layer.ruleRows, "badgeRows": layer.badgeRows, "pawRow": pawRow,
                       "capHeight": capHeight], scales: scales) { scale in
        let titleText = BubbleText(layer.title, scale: scale)
        return canvas.image(scale: scale) { context in
            TourCardArt.draw(titleText, in: context, x: titleColumn, baselineRow: pawRow + TourCardArt.pawSize.height,
                             canvasHeight: canvas.height, scale: scale, color: TourCardArt.ink)
            for (index, row) in layer.badgeRows.enumerated() {
                let digit = BubbleText("\(index + 1)", scale: scale)
                let size = TourCardArt.badgeSize
                TourCardArt.draw(digit, in: context, x: side + (size - digit.width) / 2,
                                 baselineRow: row + (size - capHeight) / 2 + capHeight,
                                 canvasHeight: canvas.height, scale: scale, color: TourCardArt.paper)
            }
        }
    }
}

let header: [String: Any] = [
    "tailHeight": TourCardArt.tailHeight, "unit": Int(TourCardArt.unit), "badgeSize": TourCardArt.badgeSize,
    "pawWidth": TourCardArt.pawSize.width, "pawHeight": TourCardArt.pawSize.height,
    "ink": "2C183C", "paper": "F8ECD4", "lilac": "C8B8E0",
]
var lines = ["{\"art\": \(json(header)),", "\"cases\": ["]
lines.append(entries.map { "  " + json($0) }.joined(separator: ",\n"))
lines.append("]}")
try! (lines.joined(separator: "\n") + "\n").write(to: output.appendingPathComponent("cases.json"), atomically: true,
                                                  encoding: .utf8)
print("cases: \(entries.count)")

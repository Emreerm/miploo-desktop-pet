import AppKit
import CoreText
import Foundation
import ImageIO
import UniformTypeIdentifiers

// Fixture generator for the Windows bubble parity tests (BubbleParityTests). Built by generate.sh together with the
// unmodified Sources/ScreenPet/BubbleArt.swift and BubbleText.swift and a temporary copy of BubbleView.swift whose
// only change is `private func textOrigin` -> `func textOrigin`, plus the AppResources stub below.
// Usage: gen <resources dir> <output dir>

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
guard let art = BubbleArt.bundled else { fatalError("no bubble art") }

// As PetController.canDraw.
let drawable = CTFontCopyCharacterSet(font.unitFont) as CharacterSet
func canDraw(_ text: String) -> Bool { text.unicodeScalars.allSatisfy(drawable.contains) }

func advance(_ text: String) -> Int {
    text.reduce(0) { $0 + font.advance(of: font.glyphs(for: $1)) }
}

/// Device scales written: 2, 4 and 6 are the Mac's own (backing 1, 2 and 3); 1, 3 and 5 pin the same code at the
/// scales Windows uses (a bubble pixel is round-half-up(2 x display scale) device pixels: 3 at 125 % and 150 %,
/// 5 at 250 %) and at one image pixel per bubble pixel.
let scales = [1, 2, 3, 4, 5, 6]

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

/// The `.text` branch of `BubbleDrawing.image` at any whole `scale`, from the same calls: `BubbleArt.image`, then
/// `BubbleText.draw` at `BubbleDrawing.textOrigin` in the ink colour. Checked against `BubbleDrawing.image` itself at
/// 2, 4 and 6, where the Mac's function can make the image (its scale is 2 x backing, backing a whole number).
func compose(_ drawing: BubbleDrawing, text: BubbleText, visible: Int) -> CGImage {
    let scale = text.scale
    let width = drawing.width * scale, height = art.height * scale
    guard let space = CGColorSpace(name: CGColorSpace.sRGB),
          let context = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0,
                                  space: space, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue),
          let full = art.image(width: drawing.width, tailX: drawing.tailX, scale: scale) else { fatalError("context") }
    context.interpolationQuality = .none
    context.draw(full, in: CGRect(x: 0, y: 0, width: width, height: height))
    let ink = CGColor(srgbRed: CGFloat(art.ink.r) / 255, green: CGFloat(art.ink.g) / 255,
                      blue: CGFloat(art.ink.b) / 255, alpha: 1)
    text.draw(in: context, visible: visible, origin: drawing.textOrigin(art: art, text: text, scale: scale), color: ink)
    return context.makeImage()!
}

// MARK: - Cases

struct Case {
    let name: String
    let text: String
    /// Requested tail x in bubble pixels; nil = centred under the body as (width - tailWidth) / 2.
    let tailX: Int?
    var visible: Int? = nil
}

let cases: [Case] = [
    Case(name: "hi", text: "Hi!", tailX: nil),
    Case(name: "single-i", text: "I", tailX: nil),
    Case(name: "single-dot", text: ".", tailX: nil),
    Case(name: "empty", text: "", tailX: nil),
    Case(name: "space", text: " ", tailX: nil),
    Case(name: "zzz", text: "Zzz…", tailX: nil),
    Case(name: "ellipsis-only", text: "…", tailX: nil),
    Case(name: "lower-26", text: "abcdefghijklmnopqrstuvwxyz", tailX: nil),
    Case(name: "upper-26", text: "ABCDEFGHIJKLMNOPQRSTUVWXYZ", tailX: nil),
    Case(name: "digits", text: "0123456789", tailX: nil),
    Case(name: "punctuation", text: "!'(),-.?{}… ", tailX: nil),
    Case(name: "turkish-lower", text: "çğıiöşü â", tailX: nil),
    Case(name: "turkish-upper", text: "ÇĞIİÖŞÜ Â", tailX: nil),
    Case(name: "turkish-26", text: "Çok güzel bir gün değil mi", tailX: nil),
    Case(name: "turkish-pangram", text: "Pijamalı hasta yağız şoför", tailX: nil),
    Case(name: "turkish-pangram-2", text: "ÇABUK GÜVEN İŞ ÖĞLE Ş Ğ İ", tailX: nil),
    Case(name: "purr", text: "Purr… don't stop", tailX: nil),
    Case(name: "put-me-down", text: "Put me down! …Or don't.", tailX: nil),
    Case(name: "best-day", text: "Best day ever!", tailX: nil),
    Case(name: "favorite", text: "You're my favorite.", tailX: nil),
    Case(name: "ta-da", text: "Ta-da!", tailX: nil),
    Case(name: "mirr", text: "Mırr… devam et", tailX: nil),
    Case(name: "indim", text: "Of! İndim.", tailX: nil),
    Case(name: "ogle", text: "Öğle yemeği vakti!", tailX: nil),
    Case(name: "cay", text: "Çay demlesek mi?", tailX: nil),
    Case(name: "hala", text: "Hâlâ uyumadın mı?", tailX: nil),
    Case(name: "iyilik", text: "İyilik, sağlık!", tailX: nil),
    Case(name: "soyle", text: "Şöyle bir turluyorum.", tailX: nil),
    Case(name: "kulagimin", text: "Kulağımın arkasını da…", tailX: nil),
    Case(name: "named-en", text: "Oh, hi Boncuk!", tailX: nil),
    Case(name: "named-tr", text: "Selam Boncuk! Nereye?", tailX: nil),
    Case(name: "named-tr-2", text: "Ooo, Boncuk gelmiş!", tailX: nil),
    Case(name: "named-en-2", text: "Hey, Boncuk! Fancy that!", tailX: nil),
    Case(name: "slash", text: "a/b 1/2 //", tailX: nil),
    Case(name: "curly", text: "It’s ‘fine’ “ok”", tailX: nil),
    Case(name: "combining", text: "e\u{301}te\u{301} Cafe\u{301}", tailX: nil),
    Case(name: "emoji", text: "Hi 🐱!", tailX: nil),
    Case(name: "zwj-emoji", text: "👩‍💻 ok", tailX: nil),
    Case(name: "cjk", text: "猫 cat", tailX: nil),
    Case(name: "tail-0", text: "Where am I?", tailX: 0),
    Case(name: "tail-negative", text: "Where am I?", tailX: -50),
    Case(name: "tail-left-cap", text: "Where am I?", tailX: 3),
    Case(name: "tail-right-max", text: "Where am I?", tailX: 1000),
    Case(name: "tail-11", text: "Look who's here!", tailX: 11),
    Case(name: "tail-17", text: "Look who's here!", tailX: 17),
    Case(name: "tail-mid", text: "Look who's here!", tailX: 30),
    Case(name: "tail-right", text: "Look who's here!", tailX: 60),
    Case(name: "narrow-tail-0", text: "Hm", tailX: 0),
    Case(name: "narrow-tail-max", text: "Hm", tailX: 1000),
    Case(name: "visible-0", text: "Live and in pixels!", tailX: nil, visible: 0),
    Case(name: "visible-5", text: "Live and in pixels!", tailX: nil, visible: 5),
    Case(name: "visible-13", text: "Öğle yemeği vakti!", tailX: nil, visible: 13),
]


/// Every scalar of the font's character set (CTFontCopyCharacterSet, 582), in order, cut into lines of at most
/// SpeechLines.maxLength (26) characters: any of them can reach a bubble through a pet's name. None is left out: the
/// Mac draws every one (tab, line feed, carriage return and the line and paragraph separators as the space glyph).
/// A combining mark joins the character before it, as in any line.
func characterSetLines() -> [String] {
    var lines: [String] = [], current = ""
    for plane in 0...16 where drawable.hasMember(inPlane: UInt8(plane)) {
        for value in (plane << 16)...((plane << 16) | 0xFFFF) {
            guard let scalar = Unicode.Scalar(value), drawable.contains(scalar) else { continue }
            let next = current + String(Character(scalar))
            if next.count > 26 {
                lines.append(current)
                current = String(Character(scalar))
            } else {
                current = next
            }
        }
    }
    if !current.isEmpty { lines.append(current) }
    return lines
}

let allCases = cases + characterSetLines().enumerated().map { index, line in
    Case(name: String(format: "charset-%02d", index + 1), text: line, tailX: nil)
}

/// Pop-in images (stage .popIn of BubbleDrawing.image) for these, at backings 1, 2 and 3 (scales 2, 4 and 6). The
/// pop-in's arithmetic lives inside BubbleDrawing.image, whose scale is 2 x backing, so the Mac code cannot make one
/// at 1, 3 or 5; those are not written.
let popInCases: Set<String> = ["hi", "turkish-26", "tail-0", "tail-right-max", "tail-mid", "narrow-tail-0"]

func json(_ value: Any) -> String {
    let data = try! JSONSerialization.data(withJSONObject: value, options: [.sortedKeys, .withoutEscapingSlashes])
    return String(data: data, encoding: .utf8)!
}

var entries: [[String: Any]] = []
for item in allCases {
    let one = BubbleText(item.text, scale: 1)
    let width = BubbleDrawing.width(for: one, art: art)
    let tailX = item.tailX ?? (width - art.tailWidth) / 2
    let visible = item.visible ?? one.count
    let clampedTail = min(max(tailX, art.capInset), max(width, art.minimumWidth) - art.capInset - art.tailWidth)
    var entry: [String: Any] = [
        "name": item.name, "text": item.text, "tailX": tailX, "tailCentred": item.tailX == nil,
        "clampedTailX": clampedTail, "visible": visible, "width": width, "height": art.height, "inkWidth": one.width,
        "advance": advance(item.text), "count": one.count, "canDraw": canDraw(item.text),
    ]
    // The app lays the line out at the device scale and sizes the bubble from that layout: a half-pixel detail
    // (a slash's end) can make it one bubble pixel wider than at scale 1.
    var widths: [String: Int] = [:], inkWidths: [String: Int] = [:], files: [String: String] = [:]
    for scale in scales {
        let text = BubbleText(item.text, scale: scale)
        let scaledWidth = BubbleDrawing.width(for: text, art: art)
        widths["\(scale)"] = scaledWidth
        inkWidths["\(scale)"] = text.width
        let scaledTail = item.tailX ?? (scaledWidth - art.tailWidth) / 2
        let drawing = BubbleDrawing(width: scaledWidth, tailX: scaledTail, stage: .text(visible: visible))
        let image = compose(drawing, text: text, visible: visible)
        if scale % 2 == 0 {
            // The Mac's own function at backing scale / 2 must give the same image.
            let mac = drawing.image(art: art, text: text, backing: scale / 2)!
            guard rgba(mac) == rgba(image) else { fatalError("\(item.name)@\(scale): compose differs from the app") }
            writePNG(mac, "\(item.name)@\(scale).png")
        } else {
            writePNG(image, "\(item.name)@\(scale).png")
        }
        files["\(scale)"] = "\(item.name)@\(scale).png"
    }
    entry["widths"] = widths
    entry["inkWidths"] = inkWidths
    entry["files"] = files
    if popInCases.contains(item.name) {
        var popIns: [String: String] = [:]
        for backing in [1, 2, 3] {
            let scale = BubbleDrawing.scale(backing: backing)
            let pop = BubbleDrawing(width: width, tailX: tailX, stage: .popIn)
            writePNG(pop.image(art: art, text: one, backing: backing)!, "\(item.name)-popin@\(scale).png")
            popIns["\(scale)"] = "\(item.name)-popin@\(scale).png"
        }
        entry["popIn"] = popIns
    }
    entries.append(entry)
}

let header: [String: Any] = [
    "height": art.height, "tailWidth": art.tailWidth, "tailTip": art.tailTip, "capInset": art.capInset,
    "minimumWidth": art.minimumWidth, "textRowsFirst": art.textRows.lowerBound, "textRowsLast": art.textRows.upperBound,
    "leftEdge": art.leftEdge, "rightEdge": art.rightEdge,
    "ink": [Int(art.ink.r), Int(art.ink.g), Int(art.ink.b), Int(art.ink.a)],
    "capHeight": font.capHeight, "unitsPerPixel": Double(font.unitsPerPixel),
]
var lines = ["{\"art\": \(json(header)),", "\"cases\": ["]
lines.append(entries.map { "  " + json($0) }.joined(separator: ",\n"))
lines.append("]}")
try! (lines.joined(separator: "\n") + "\n").write(to: output.appendingPathComponent("cases.json"), atomically: true,
                                                  encoding: .utf8)

// The drawable character set, for the C# CanDraw test (scalars, hex, one per line).
var scalars: [String] = []
for plane in 0...16 where drawable.hasMember(inPlane: UInt8(plane)) {
    for value in (plane << 16)...((plane << 16) | 0xFFFF) {
        if let scalar = Unicode.Scalar(value), drawable.contains(scalar) { scalars.append(String(value, radix: 16)) }
    }
}
try! (scalars.joined(separator: "\n") + "\n").write(to: output.appendingPathComponent("charset.txt"),
                                                    atomically: true, encoding: .utf8)
print("cases: \(entries.count), capHeight \(font.capHeight), characters \(scalars.count)")

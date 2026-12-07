#!/usr/bin/env swift
// Derives the app's native-size speech bubble from the owner's upscaled drawing.
//
// Usage: swift scripts/derive-bubble.swift <source.png> <output.png>
//   e.g. swift scripts/derive-bubble.swift docs/prototype/text-bubble.png Sources/ScreenPet/Resources/bubble.png
//
// The source is a pixel drawing scaled up by a non-integer factor with soft edges and transparent margins,
// so its cells are 22–30 source pixels wide. The script:
//   1. crops to the opaque area (alpha >= 128),
//   2. finds where the color class changes along every row and column, keeps the positions many lines agree on
//      and takes the median spacing between neighbouring ones as the cell size,
//   3. divides the crop into whole cells and gives each cell the class most of its inner samples have,
//   4. paints each cell with that class's dominant source color (transparent, outline, fill or shadow),
// then writes one output pixel per cell and prints the result as text for a quick look.
import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers

enum Cell: Int, CaseIterable {
    case clear, outline, fill, shadow

    var symbol: Character { [".", "O", "F", "S"][rawValue] }
}

struct RGBA: Hashable {
    var r: UInt8, g: UInt8, b: UInt8, a: UInt8

    /// Transparent, dark (outline), bluish light (shadow) or warm light (fill).
    var cell: Cell {
        if a < 128 { return .clear }
        if Int(r) + Int(g) + Int(b) < 300 { return .outline }
        return Int(b) > Int(g) + 15 ? .shadow : .fill
    }
}

struct Bitmap {
    let width: Int, height: Int
    var pixels: [RGBA]

    subscript(x: Int, y: Int) -> RGBA { pixels[y * width + x] }
}

func fail(_ message: String) -> Never {
    FileHandle.standardError.write(Data("derive-bubble: \(message)\n".utf8))
    exit(1)
}

func load(_ url: URL) -> Bitmap {
    guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
          let image = CGImageSourceCreateImageAtIndex(source, 0, nil) else { fail("cannot read \(url.path)") }
    let width = image.width, height = image.height
    var bytes = [UInt8](repeating: 0, count: width * height * 4)
    let drawn: Bool = bytes.withUnsafeMutableBytes { buffer in
        guard let context = CGContext(data: buffer.baseAddress, width: width, height: height, bitsPerComponent: 8,
                                      bytesPerRow: width * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                                      bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return false }
        context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
        return true
    }
    guard drawn else { fail("cannot decode \(url.path)") }
    var pixels: [RGBA] = []
    pixels.reserveCapacity(width * height)
    for i in stride(from: 0, to: bytes.count, by: 4) {
        let a = bytes[i + 3]
        // Undo premultiplication so colors compare as drawn.
        func straight(_ v: UInt8) -> UInt8 { a == 0 ? 0 : UInt8(min(255, Int(v) * 255 / Int(a))) }
        pixels.append(RGBA(r: straight(bytes[i]), g: straight(bytes[i + 1]), b: straight(bytes[i + 2]), a: a))
    }
    return Bitmap(width: width, height: height, pixels: pixels)
}

/// The opaque area as (minX, minY, maxX, maxY), inclusive.
func opaqueBounds(_ bitmap: Bitmap) -> (Int, Int, Int, Int) {
    var minX = Int.max, minY = Int.max, maxX = -1, maxY = -1
    for y in 0..<bitmap.height {
        for x in 0..<bitmap.width where bitmap[x, y].a >= 128 {
            minX = min(minX, x); maxX = max(maxX, x)
            minY = min(minY, y); maxY = max(maxY, y)
        }
    }
    guard maxX >= 0 else { fail("source has no opaque pixels") }
    return (minX, minY, maxX, maxY)
}

/// Positions along one axis where at least `minimumVotes` lines change class, merged within 8 pixels.
func edgePeaks(_ bitmap: Bitmap, horizontal: Bool) -> [Int] {
    let length = horizontal ? bitmap.width : bitmap.height
    let lines = horizontal ? bitmap.height : bitmap.width
    var votes = [Int](repeating: 0, count: length)
    for line in 0..<lines {
        var previous: Cell?
        for position in 0..<length {
            let cell = horizontal ? bitmap[position, line].cell : bitmap[line, position].cell
            if let previous, previous != cell { votes[position] += 1 }
            previous = cell
        }
    }
    let minimumVotes = 15
    var peaks: [Int] = []
    var group: [Int] = []
    func closeGroup() {
        guard !group.isEmpty else { return }
        let weight = group.reduce(0) { $0 + votes[$1] }
        peaks.append(Int((Double(group.reduce(0) { $0 + $1 * votes[$1] }) / Double(weight)).rounded()))
        group = []
    }
    for position in 0..<length where votes[position] >= minimumVotes {
        if let last = group.last, position - last > 8 { closeGroup() }
        group.append(position)
    }
    closeGroup()
    return peaks
}

/// Median spacing between neighbouring edge peaks that look like single cells.
func cellSize(_ bitmap: Bitmap) -> Double {
    var spacings: [Int] = []
    for horizontal in [true, false] {
        let peaks = edgePeaks(bitmap, horizontal: horizontal)
        spacings += zip(peaks, peaks.dropFirst()).map { $1 - $0 }.filter { (15...40).contains($0) }
    }
    guard !spacings.isEmpty else { fail("cannot measure the pixel cell") }
    let sorted = spacings.sorted()
    return Double(sorted[sorted.count / 2])
}

/// Most frequent exact color among the source pixels of each class (fully opaque pixels only).
func palette(_ bitmap: Bitmap) -> [Cell: RGBA] {
    var counts: [Cell: [RGBA: Int]] = [:]
    for pixel in bitmap.pixels where pixel.a == 255 || pixel.a == 254 {
        let quantized = RGBA(r: pixel.r & 0xFC, g: pixel.g & 0xFC, b: pixel.b & 0xFC, a: 255)
        counts[pixel.cell, default: [:]][quantized, default: 0] += 1
    }
    var result: [Cell: RGBA] = [.clear: RGBA(r: 0, g: 0, b: 0, a: 0)]
    for cell in [Cell.outline, .fill, .shadow] {
        guard let best = counts[cell]?.max(by: { $0.value < $1.value })?.key else { fail("no \(cell) pixels found") }
        result[cell] = best
    }
    return result
}

func write(_ cells: [[Cell]], colors: [Cell: RGBA], to url: URL) {
    let height = cells.count, width = cells.first?.count ?? 0
    var bytes: [UInt8] = []
    for row in cells {
        for cell in row {
            let c = colors[cell]!
            bytes += [c.r, c.g, c.b, c.a]   // straight alpha: only 0 or 255 occur
        }
    }
    guard let provider = CGDataProvider(data: Data(bytes) as CFData),
          let image = CGImage(width: width, height: height, bitsPerComponent: 8, bitsPerPixel: 32,
                              bytesPerRow: width * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                              bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.last.rawValue),
                              provider: provider, decode: nil, shouldInterpolate: false, intent: .defaultIntent),
          let destination = CGImageDestinationCreateWithURL(url as CFURL, UTType.png.identifier as CFString, 1, nil)
    else { fail("cannot encode \(url.path)") }
    CGImageDestinationAddImage(destination, image, nil)
    guard CGImageDestinationFinalize(destination) else { fail("cannot write \(url.path)") }
}

let arguments = CommandLine.arguments
guard arguments.count == 3 else { fail("usage: derive-bubble.swift <source.png> <output.png>") }
let bitmap = load(URL(fileURLWithPath: arguments[1]))
let (minX, minY, maxX, maxY) = opaqueBounds(bitmap)
let cell = cellSize(bitmap)
let columns = max(1, Int((Double(maxX - minX + 1) / cell).rounded()))
let rows = max(1, Int((Double(maxY - minY + 1) / cell).rounded()))
let cellWidth = Double(maxX - minX + 1) / Double(columns)
let cellHeight = Double(maxY - minY + 1) / Double(rows)
let colors = palette(bitmap)

var cells: [[Cell]] = []
for row in 0..<rows {
    var line: [Cell] = []
    for column in 0..<columns {
        var votes = [Cell: Int]()
        // A 5×5 sample grid inside the cell, away from its soft edges.
        for i in 1...5 {
            for j in 1...5 {
                let x = Int(Double(minX) + (Double(column) + Double(i) / 6) * cellWidth)
                let y = Int(Double(minY) + (Double(row) + Double(j) / 6) * cellHeight)
                votes[bitmap[x, y].cell, default: 0] += 1
            }
        }
        line.append(votes.max { $0.value < $1.value || ($0.value == $1.value && $0.key.rawValue > $1.key.rawValue) }!.key)
    }
    cells.append(line)
}

write(cells, colors: colors, to: URL(fileURLWithPath: arguments[2]))
print("cell \(cell) source px -> \(columns)×\(rows) pixels")
for cellType in [Cell.outline, .fill, .shadow] {
    let c = colors[cellType]!
    print("\(cellType): #" + String(format: "%02X%02X%02X", c.r, c.g, c.b))
}
for line in cells { print(String(line.map(\.symbol))) }

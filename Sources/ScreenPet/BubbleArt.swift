import CoreGraphics
import Foundation
import ImageIO

/// The speech bubble sprite (`bubble.png`, one pixel per bubble pixel) cut into a left cap, a one-column middle
/// that repeats, a right cap and the tail. The tail's columns are replaced by the plain bottom edge, so the tail
/// can be laid back at any x. Composes bubbles of any width at an integer scale with nearest-neighbor pixels.
/// Coordinates are in bubble pixels, rows counted from the top.
struct BubbleArt {
    /// One straight-alpha RGBA pixel.
    struct Pixel: Equatable {
        var r: UInt8, g: UInt8, b: UInt8, a: UInt8
        static let clear = Pixel(r: 0, g: 0, b: 0, a: 0)
        var isOpaque: Bool { a >= 128 }
    }

    enum LoadError: Error {
        case missing, unreadable, unexpectedShape
    }

    /// Height of every composed bubble, tail included.
    let height: Int
    /// Width of the tail piece.
    let tailWidth: Int
    /// Center of the tail's tip (its lowest opaque pixels) from the tail piece's left edge, in bubble pixels.
    let tailTip: Double
    /// Widest cap: the tail stays at least this far from either end.
    var capInset: Int { max(leftCap.count, rightCap.count) }
    /// Body rows the text may use: the cream rows of the plain column (the shadow row does not count).
    let textRows: ClosedRange<Int>
    /// Columns at the left and right edge that are not cream in the text rows (outline, shadow).
    let leftEdge: Int, rightEdge: Int
    /// The outline color, used for the text.
    let ink: Pixel

    private let leftCap: [[Pixel]]    // columns
    private let middle: [Pixel]
    private let rightCap: [[Pixel]]
    private let tail: [[Pixel]]       // columns, rows `tailTop..<height`
    private let tailTop: Int

    /// The bundled `bubble.png`, loaded once.
    static let bundled: BubbleArt? = {
        guard let url = AppResources.url("bubble.png") else { return nil }
        return try? BubbleArt(url: url)
    }()

    init(url: URL) throws {
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
              let image = CGImageSourceCreateImageAtIndex(source, 0, nil) else { throw LoadError.unreadable }
        try self.init(columns: try Self.columns(of: image))
    }

    private init(columns: [[Pixel]]) throws {
        guard let first = columns.first, columns.count >= 3, first.count >= 3 else { throw LoadError.unexpectedShape }
        let rows = first.count
        let plain = try Self.plainColumn(columns)
        guard let bodyBottom = plain.lastIndex(where: \.isOpaque),
              let textTop = plain.firstIndex(where: { $0.isOpaque && $0 != plain[0] }) else {
            throw LoadError.unexpectedShape
        }
        let fill = plain[textTop]
        let tailColumns = columns.indices.filter { c in columns[c][(bodyBottom + 1)...].contains(where: \.isOpaque) }
        guard let tailStart = tailColumns.first, let tailEnd = tailColumns.last,
              let tailTop = (0..<rows).first(where: { r in tailColumns.contains { columns[$0][r] != plain[r] } })
        else { throw LoadError.unexpectedShape }
        let isPlain = { (c: Int) in !(tailStart...tailEnd).contains(c) && columns[c] == plain }
        guard let leftWidth = columns.indices.first(where: isPlain),
              let lastPlain = columns.indices.last(where: isPlain), leftWidth < tailStart, lastPlain > tailEnd
        else { throw LoadError.unexpectedShape }
        let tailPiece = columns[tailStart...tailEnd].map { Array($0[tailTop...]) }
        let tipRow = tailPiece.map { $0.lastIndex(where: \.isOpaque) ?? -1 }.max() ?? -1
        let tips = tailPiece.indices.filter { tailPiece[$0].lastIndex(where: \.isOpaque) == tipRow }
        guard let firstTip = tips.first, let lastTip = tips.last else { throw LoadError.unexpectedShape }
        let textRows = textTop...(plain.lastIndex(of: fill) ?? textTop)
        let middleRow = (textRows.lowerBound + textRows.upperBound) / 2

        height = rows
        leftCap = Array(columns[..<leftWidth])
        middle = plain
        rightCap = Array(columns[(lastPlain + 1)...])
        tail = tailPiece
        self.tailTop = tailTop
        tailWidth = tailPiece.count
        tailTip = Double(firstTip + lastTip + 1) / 2
        self.textRows = textRows
        leftEdge = leftCap.firstIndex { $0[middleRow] == fill } ?? leftCap.count
        rightEdge = rightCap.count - 1 - (rightCap.lastIndex { $0[middleRow] == fill } ?? -1)
        ink = plain[0]
    }

    /// Narrowest bubble that still fits both caps and the tail between them.
    var minimumWidth: Int { 2 * capInset + tailWidth }

    /// The bubble `width` bubble pixels wide (at least `minimumWidth`) with the tail's left edge at `tailX`
    /// (kept between the caps), drawn `scale` device pixels per bubble pixel.
    func image(width requested: Int, tailX requestedTail: Int, scale: Int) -> CGImage? {
        let width = max(requested, minimumWidth)
        let tailX = min(max(requestedTail, capInset), width - capInset - tailWidth)
        var columns = leftCap
        columns += Array(repeating: middle, count: width - leftCap.count - rightCap.count)
        columns += rightCap
        for (offset, piece) in tail.enumerated() {
            columns[tailX + offset].replaceSubrange(tailTop..., with: piece)
        }
        return Self.render(columns: columns, scale: max(scale, 1))
    }

    // MARK: - Pixels

    /// The column most body columns share: the plain stretch between the caps.
    private static func plainColumn(_ columns: [[Pixel]]) throws -> [Pixel] {
        var best = (column: [Pixel](), count: 0)
        var index = 0
        while index < columns.count {
            var end = index
            while end + 1 < columns.count, columns[end + 1] == columns[index] { end += 1 }
            if end - index + 1 > best.count { best = (columns[index], end - index + 1) }
            index = end + 1
        }
        guard best.count >= 2 else { throw LoadError.unexpectedShape }
        return best.column
    }

    private static func columns(of image: CGImage) throws -> [[Pixel]] {
        let width = image.width, height = image.height
        var bytes = [UInt8](repeating: 0, count: width * height * 4)
        let drawn = bytes.withUnsafeMutableBytes { buffer -> Bool in
            guard let space = CGColorSpace(name: CGColorSpace.sRGB),
                  let context = CGContext(data: buffer.baseAddress, width: width, height: height, bitsPerComponent: 8,
                                          bytesPerRow: width * 4, space: space,
                                          bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return false }
            context.interpolationQuality = .none
            context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
            return true
        }
        guard drawn else { throw LoadError.unreadable }
        // The sprite holds only fully opaque or fully clear pixels, so premultiplied bytes are the colors.
        return (0..<width).map { x in
            (0..<height).map { y in
                let i = (y * width + x) * 4
                return bytes[i + 3] >= 128
                    ? Pixel(r: bytes[i], g: bytes[i + 1], b: bytes[i + 2], a: 255)
                    : .clear
            }
        }
    }

    /// Each pixel becomes a `scale`×`scale` block; no filtering.
    private static func render(columns: [[Pixel]], scale: Int) -> CGImage? {
        guard let rows = columns.first?.count else { return nil }
        let width = columns.count * scale, height = rows * scale
        var bytes = [UInt8](repeating: 0, count: width * height * 4)
        for (x, column) in columns.enumerated() {
            for (y, pixel) in column.enumerated() where pixel.isOpaque {
                for dy in 0..<scale {
                    var i = ((y * scale + dy) * width + x * scale) * 4
                    for _ in 0..<scale {
                        bytes[i] = pixel.r; bytes[i + 1] = pixel.g; bytes[i + 2] = pixel.b; bytes[i + 3] = 255
                        i += 4
                    }
                }
            }
        }
        guard let space = CGColorSpace(name: CGColorSpace.sRGB),
              let provider = CGDataProvider(data: Data(bytes) as CFData) else { return nil }
        return CGImage(width: width, height: height, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: width * 4,
                       space: space, bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.premultipliedLast.rawValue),
                       provider: provider, decode: nil, shouldInterpolate: false, intent: .defaultIntent)
    }
}

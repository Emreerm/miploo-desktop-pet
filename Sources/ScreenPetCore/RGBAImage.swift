import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers

/// An integer rectangle in pixel coordinates, origin at the top-left.
public struct PixelRect: Equatable, Sendable {
    public var x: Int
    public var y: Int
    public var width: Int
    public var height: Int

    public init(x: Int, y: Int, width: Int, height: Int) {
        self.x = x
        self.y = y
        self.width = width
        self.height = height
    }
}

public enum ImageError: Error, Equatable {
    case unreadable(String)
    case unwritable(String)
}

/// An RGBA8 pixel buffer with straight (non-premultiplied) alpha, stored row-major from the top-left.
public struct RGBAImage: Equatable, Sendable {
    public let width: Int
    public let height: Int
    public var pixels: [UInt8]

    private static let bytesPerPixel = 4
    private static let opaqueThreshold: UInt8 = 128

    public init(width: Int, height: Int, pixels: [UInt8]) {
        precondition(width >= 0 && height >= 0, "RGBAImage dimensions must be non-negative")
        precondition(pixels.count == width * height * Self.bytesPerPixel, "RGBAImage pixel count mismatch")
        self.width = width
        self.height = height
        self.pixels = pixels
    }

    public init(width: Int, height: Int, fill: (UInt8, UInt8, UInt8, UInt8)) {
        let count = max(0, width * height)
        var buffer = [UInt8]()
        buffer.reserveCapacity(count * Self.bytesPerPixel)
        for _ in 0..<count {
            buffer.append(contentsOf: [fill.0, fill.1, fill.2, fill.3])
        }
        self.init(width: width, height: height, pixels: buffer)
    }

    /// Loads any ImageIO-readable file and converts it to straight-alpha RGBA8.
    public init(contentsOf url: URL) throws {
        guard
            let source = CGImageSourceCreateWithURL(url as CFURL, nil),
            let cgImage = CGImageSourceCreateImageAtIndex(source, 0, nil)
        else {
            throw ImageError.unreadable(url.path)
        }
        let width = cgImage.width
        let height = cgImage.height
        var buffer = [UInt8](repeating: 0, count: width * height * Self.bytesPerPixel)
        let drawn = buffer.withUnsafeMutableBytes { raw -> Bool in
            guard let context = CGContext(
                data: raw.baseAddress,
                width: width,
                height: height,
                bitsPerComponent: 8,
                bytesPerRow: width * Self.bytesPerPixel,
                space: Self.colorSpace,
                bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
            ) else {
                return false
            }
            context.interpolationQuality = .none
            context.draw(cgImage, in: CGRect(x: 0, y: 0, width: width, height: height))
            return true
        }
        guard drawn else {
            throw ImageError.unreadable(url.path)
        }
        Self.unpremultiply(&buffer)
        self.init(width: width, height: height, pixels: buffer)
    }

    public func writePNG(to url: URL) throws {
        guard
            let cgImage = makeCGImage(),
            let destination = CGImageDestinationCreateWithURL(
                url as CFURL, UTType.png.identifier as CFString, 1, nil
            )
        else {
            throw ImageError.unwritable(url.path)
        }
        CGImageDestinationAddImage(destination, cgImage, nil)
        guard CGImageDestinationFinalize(destination) else {
            throw ImageError.unwritable(url.path)
        }
    }

    /// The image as PNG bytes, for writing later (for example once a lock is held).
    public func pngData() throws -> Data {
        let data = NSMutableData()
        guard
            let cgImage = makeCGImage(),
            let destination = CGImageDestinationCreateWithData(data as CFMutableData, UTType.png.identifier as CFString, 1, nil)
        else {
            throw ImageError.unwritable("PNG data")
        }
        CGImageDestinationAddImage(destination, cgImage, nil)
        guard CGImageDestinationFinalize(destination) else {
            throw ImageError.unwritable("PNG data")
        }
        return data as Data
    }

    public func pixel(_ x: Int, _ y: Int) -> (r: UInt8, g: UInt8, b: UInt8, a: UInt8) {
        let i = offset(x, y)
        return (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3])
    }

    public mutating func setPixel(_ x: Int, _ y: Int, _ c: (UInt8, UInt8, UInt8, UInt8)) {
        let i = offset(x, y)
        pixels[i] = c.0
        pixels[i + 1] = c.1
        pixels[i + 2] = c.2
        pixels[i + 3] = c.3
    }

    /// Returns the part of the image inside `rect`, clamped to the image bounds.
    public func cropped(to rect: PixelRect) -> RGBAImage {
        let x0 = min(max(rect.x, 0), width)
        let y0 = min(max(rect.y, 0), height)
        let x1 = min(max(rect.x + rect.width, x0), width)
        let y1 = min(max(rect.y + rect.height, y0), height)
        let rowBytes = (x1 - x0) * Self.bytesPerPixel
        var buffer = [UInt8]()
        buffer.reserveCapacity(rowBytes * (y1 - y0))
        for y in y0..<y1 {
            let start = offset(x0, y)
            buffer.append(contentsOf: pixels[start..<(start + rowBytes)])
        }
        return RGBAImage(width: x1 - x0, height: y1 - y0, pixels: buffer)
    }

    /// Bounds of all pixels with alpha >= 128, or nil when there are none.
    public func opaqueBounds() -> PixelRect? {
        var minX = width, minY = height, maxX = -1, maxY = -1
        for y in 0..<height {
            for x in 0..<width where pixels[offset(x, y) + 3] >= Self.opaqueThreshold {
                minX = min(minX, x)
                maxX = max(maxX, x)
                minY = min(minY, y)
                maxY = max(maxY, y)
            }
        }
        guard maxX >= 0 else { return nil }
        return PixelRect(x: minX, y: minY, width: maxX - minX + 1, height: maxY - minY + 1)
    }

    public func flippedHorizontally() -> RGBAImage {
        var buffer = [UInt8]()
        buffer.reserveCapacity(pixels.count)
        for y in 0..<height {
            for x in stride(from: width - 1, through: 0, by: -1) {
                let i = offset(x, y)
                buffer.append(contentsOf: pixels[i..<(i + Self.bytesPerPixel)])
            }
        }
        return RGBAImage(width: width, height: height, pixels: buffer)
    }

    /// A straight-alpha sRGB CGImage backed by a copy of the pixels.
    public func makeCGImage() -> CGImage? {
        guard width > 0, height > 0,
              let provider = CGDataProvider(data: Data(pixels) as CFData)
        else {
            return nil
        }
        return CGImage(
            width: width,
            height: height,
            bitsPerComponent: 8,
            bitsPerPixel: 8 * Self.bytesPerPixel,
            bytesPerRow: width * Self.bytesPerPixel,
            space: Self.colorSpace,
            bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.last.rawValue),
            provider: provider,
            decode: nil,
            shouldInterpolate: false,
            intent: .defaultIntent
        )
    }

    // MARK: - Private

    private static var colorSpace: CGColorSpace {
        CGColorSpace(name: CGColorSpace.sRGB) ?? CGColorSpaceCreateDeviceRGB()
    }

    private func offset(_ x: Int, _ y: Int) -> Int {
        precondition(x >= 0 && x < width && y >= 0 && y < height, "pixel (\(x), \(y)) out of bounds")
        return (y * width + x) * Self.bytesPerPixel
    }

    private static func unpremultiply(_ buffer: inout [UInt8]) {
        for i in stride(from: 0, to: buffer.count, by: bytesPerPixel) {
            let alpha = Int(buffer[i + 3])
            guard alpha > 0, alpha < 255 else { continue }
            for c in i..<(i + 3) {
                buffer[c] = UInt8(min(255, (Int(buffer[c]) * 255 + alpha / 2) / alpha))
            }
        }
    }
}

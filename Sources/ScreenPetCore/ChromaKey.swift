/// Tuning for magenta background removal.
public struct KeyingOptions {
    /// A pixel is background when `min(r, b) - g` reaches this value.
    public var magentaThreshold = 70
    /// Kept pixels within this many pixels (square neighborhood) of background get despilled.
    public var edgeBand = 3

    public init() {}
}

/// Removes a flat magenta background and cleans the magenta spill along the cut edge.
public enum ChromaKey {
    private static let opaqueThreshold: UInt8 = 128
    private static let warmthBias = 8

    public static func removeBackground(_ image: RGBAImage, options: KeyingOptions = .init()) -> RGBAImage {
        let background = backgroundMask(image, threshold: options.magentaThreshold)
        let band = dilate(background, width: image.width, height: image.height, radius: max(0, options.edgeBand))
        var out = image
        for i in 0..<background.count {
            let p = i * 4
            if background[i] {
                out.pixels[p] = 0
                out.pixels[p + 1] = 0
                out.pixels[p + 2] = 0
                out.pixels[p + 3] = 0
            } else if band[i] {
                despill(&out.pixels, at: p)
            }
        }
        return out
    }

    // MARK: - Private

    private static func backgroundMask(_ image: RGBAImage, threshold: Int) -> [Bool] {
        let count = image.width * image.height
        var mask = [Bool](repeating: false, count: count)
        for i in 0..<count {
            let p = i * 4
            let r = Int(image.pixels[p]), g = Int(image.pixels[p + 1]), b = Int(image.pixels[p + 2])
            mask[i] = min(r, b) - g >= threshold || image.pixels[p + 3] < opaqueThreshold
        }
        return mask
    }

    /// Pulls a magenta-tinted edge pixel back toward the warm fur hue.
    private static func despill(_ pixels: inout [UInt8], at p: Int) {
        let r = Int(pixels[p]), g = Int(pixels[p + 1]), b = Int(pixels[p + 2])
        guard min(r, b) - g > 0 else { return }
        pixels[p] = UInt8(min(r, g + max(0, r - b) + warmthBias))
        pixels[p + 2] = UInt8(min(b, g))
    }

    /// Square (Chebyshev) dilation as two separable sliding-window passes, O(width * height).
    private static func dilate(_ mask: [Bool], width: Int, height: Int, radius: Int) -> [Bool] {
        guard radius > 0 else { return mask }
        var horizontal = [Bool](repeating: false, count: mask.count)
        for y in 0..<height {
            slidingMax(mask, into: &horizontal, start: y * width, stride: 1, length: width, radius: radius)
        }
        var result = [Bool](repeating: false, count: mask.count)
        for x in 0..<width {
            slidingMax(horizontal, into: &result, start: x, stride: width, length: height, radius: radius)
        }
        return result
    }

    /// Marks each element of one line true when any element within `radius` along that line is true.
    private static func slidingMax(
        _ source: [Bool], into target: inout [Bool], start: Int, stride: Int, length: Int, radius: Int
    ) {
        var inWindow = 0
        for k in 0..<min(radius, length) where source[start + k * stride] {
            inWindow += 1
        }
        for k in 0..<length {
            let entering = k + radius
            if entering < length, source[start + entering * stride] { inWindow += 1 }
            let leaving = k - radius - 1
            if leaving >= 0, source[start + leaving * stride] { inWindow -= 1 }
            target[start + k * stride] = inWindow > 0
        }
    }
}

/// Lays frames out left to right on a dark background, for a human or Claude to inspect.
public enum ContactSheet {
    private static let background: (UInt8, UInt8, UInt8) = (30, 32, 40)
    private static let gutter = 8
    private static let excludedOpacity = 0.25

    /// Frames sit top-aligned with 8px gutters around and between them.
    /// Frames whose index is in `excluded` are drawn at 25% opacity.
    public static func render(_ frames: [RGBAImage], excluded: Set<Int> = []) -> RGBAImage {
        let width = frames.reduce(gutter) { $0 + $1.width + gutter }
        let height = (frames.map(\.height).max() ?? 0) + 2 * gutter
        var sheet = RGBAImage(width: width, height: height, fill: (background.0, background.1, background.2, 255))
        var x = gutter
        for (index, frame) in frames.enumerated() {
            let opacity = excluded.contains(index) ? excludedOpacity : 1.0
            composite(frame, onto: &sheet, x: x, y: gutter, opacity: opacity)
            x += frame.width + gutter
        }
        return sheet
    }

    /// Straight-alpha "over" compositing onto an opaque destination.
    private static func composite(_ frame: RGBAImage, onto sheet: inout RGBAImage, x: Int, y: Int, opacity: Double) {
        for row in 0..<frame.height {
            for col in 0..<frame.width {
                let src = frame.pixel(col, row)
                let alpha = Double(src.a) / 255 * opacity
                guard alpha > 0 else { continue }
                let dst = sheet.pixel(x + col, y + row)
                sheet.setPixel(x + col, y + row, (
                    blend(src.r, over: dst.r, alpha: alpha),
                    blend(src.g, over: dst.g, alpha: alpha),
                    blend(src.b, over: dst.b, alpha: alpha),
                    255
                ))
            }
        }
    }

    private static func blend(_ src: UInt8, over dst: UInt8, alpha: Double) -> UInt8 {
        UInt8((Double(src) * alpha + Double(dst) * (1 - alpha)).rounded())
    }
}

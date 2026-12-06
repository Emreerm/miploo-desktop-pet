/// Splits a keyed (transparent-background) sprite sheet into frames and aligns them on a shared canvas.
public enum FrameSlicer {
    private static let opaqueThreshold: UInt8 = 128

    /// Full-height rectangles for each run of columns that contain an opaque pixel.
    /// Runs narrower than `minWidth` (specks, stray marks) are dropped.
    public static func detectFrames(in keyed: RGBAImage, minWidth: Int = 20) -> [PixelRect] {
        let occupied = occupiedColumns(keyed)
        var rects = [PixelRect]()
        var runStart: Int?
        for x in 0...keyed.width {
            let filled = x < keyed.width && occupied[x]
            if filled, runStart == nil {
                runStart = x
            } else if !filled, let start = runStart {
                if x - start >= minWidth {
                    rects.append(PixelRect(x: start, y: 0, width: x - start, height: keyed.height))
                }
                runStart = nil
            }
        }
        return rects
    }

    /// `count` full-height cells of (near) equal width covering the whole sheet.
    public static func equalCells(in keyed: RGBAImage, count: Int) -> [PixelRect] {
        guard count > 0, keyed.width > 0 else { return [] }
        return (0..<count).compactMap { i in
            let x0 = i * keyed.width / count
            let x1 = (i + 1) * keyed.width / count
            guard x1 > x0 else { return nil }
            return PixelRect(x: x0, y: 0, width: x1 - x0, height: keyed.height)
        }
    }

    /// Crops each rect to its opaque content and places every frame on a same-size canvas,
    /// centered horizontally with the content's bottom at `cellHeight - padding`.
    /// Rects without opaque content yield no frame.
    public static func align(_ keyed: RGBAImage, rects: [PixelRect], padding: Int = 4) -> [RGBAImage] {
        let pad = max(0, padding)
        let contents = rects.compactMap { rect -> RGBAImage? in
            let cell = keyed.cropped(to: rect)
            guard let bounds = cell.opaqueBounds() else { return nil }
            return cell.cropped(to: bounds)
        }
        guard let maxWidth = contents.map(\.width).max(),
              let maxHeight = contents.map(\.height).max()
        else {
            return []
        }
        let cellWidth = maxWidth + 2 * pad
        let cellHeight = maxHeight + 2 * pad
        return contents.map { content in
            place(content, x: (cellWidth - content.width) / 2, y: cellHeight - pad - content.height,
                  cellWidth: cellWidth, cellHeight: cellHeight)
        }
    }

    // MARK: - Private

    private static func occupiedColumns(_ image: RGBAImage) -> [Bool] {
        var occupied = [Bool](repeating: false, count: image.width)
        image.pixels.withUnsafeBufferPointer { px in
            for y in 0..<image.height {
                let row = y * image.width * 4
                for x in 0..<image.width where !occupied[x] && px[row + x * 4 + 3] >= opaqueThreshold {
                    occupied[x] = true
                }
            }
        }
        return occupied
    }

    private static func place(_ content: RGBAImage, x: Int, y: Int, cellWidth: Int, cellHeight: Int) -> RGBAImage {
        var buffer = [UInt8](repeating: 0, count: cellWidth * cellHeight * 4)
        let rowBytes = content.width * 4
        for row in 0..<content.height {
            let source = row * rowBytes
            let target = ((y + row) * cellWidth + x) * 4
            buffer.replaceSubrange(target..<(target + rowBytes), with: content.pixels[source..<(source + rowBytes)])
        }
        return RGBAImage(width: cellWidth, height: cellHeight, pixels: buffer)
    }
}

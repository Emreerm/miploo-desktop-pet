import AppKit

/// Shows one frame with nearest-neighbor scaling and lets the user drag the pet's window.
final class PetView: NSView {
    var onDragBegan: (() -> Void)?
    var onDragEnded: (() -> Void)?

    /// Cursor position relative to the window origin at mouse-down, so the pet follows from the grab point.
    private var grabOffset: NSPoint?

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        wantsLayer = true
        layerContentsRedrawPolicy = .never
    }

    required init?(coder: NSCoder) {
        nil
    }

    override func makeBackingLayer() -> CALayer {
        let layer = CALayer()
        layer.magnificationFilter = .nearest
        layer.minificationFilter = .nearest
        layer.contentsGravity = .resize
        layer.actions = ["contents": NSNull(), "bounds": NSNull(), "position": NSNull()]
        return layer
    }

    func show(_ image: CGImage) {
        guard let layer, (layer.contents as AnyObject?) !== image else { return }
        layer.contents = image
    }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func mouseDown(with event: NSEvent) {
        guard let window else { return }
        let mouse = NSEvent.mouseLocation
        grabOffset = NSPoint(x: mouse.x - window.frame.minX, y: mouse.y - window.frame.minY)
        onDragBegan?()
    }

    override func mouseDragged(with event: NSEvent) {
        guard let window, let grabOffset else { return }
        let mouse = NSEvent.mouseLocation
        window.setFrameOrigin(NSPoint(x: mouse.x - grabOffset.x, y: mouse.y - grabOffset.y))
    }

    override func mouseUp(with event: NSEvent) {
        guard grabOffset != nil else { return }
        grabOffset = nil
        onDragEnded?()
    }
}

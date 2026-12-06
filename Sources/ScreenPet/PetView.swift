import AppKit
import ScreenPetCore

/// Shows one frame with nearest-neighbor scaling and lets the user drag the pet's window.
final class PetView: NSView {
    /// Mouse-down on the pet: the controller freezes it until the press ends or a drag begins.
    var onPressBegan: (() -> Void)?
    /// Mouse-up without a drag.
    var onPressEnded: (() -> Void)?
    var onDragBegan: (() -> Void)?
    var onDragEnded: (() -> Void)?

    /// Cursor position at mouse-down. A drag begins only once the cursor moved `DragRules.dragThreshold`
    /// from it, so a plain click changes nothing.
    private var downPoint: NSPoint?
    /// Mouse-down point relative to the window's bottom center once the drag began, so the pet follows from
    /// the grab point even though the controller resized the window around the feet for the held pose.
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
        downPoint = NSEvent.mouseLocation
        grabOffset = nil
        onPressBegan?()
    }

    /// Forgets the current press or drag without calling back, for when the controller ended it
    /// (pet hidden, reloaded or cleared, or the button found released without a mouse-up).
    func cancelPress() {
        downPoint = nil
        grabOffset = nil
    }

    override func mouseDragged(with event: NSEvent) {
        guard let window, let downPoint else { return }
        let mouse = NSEvent.mouseLocation
        if grabOffset == nil {
            guard DragRules.passesThreshold(dx: mouse.x - downPoint.x, dy: mouse.y - downPoint.y) else { return }
            // The controller swaps to the held pose here; measure the grab point on that frame.
            onDragBegan?()
            grabOffset = NSPoint(x: downPoint.x - window.frame.midX, y: downPoint.y - window.frame.minY)
        }
        guard let grabOffset else { return }
        window.setFrameOrigin(NSPoint(x: mouse.x - grabOffset.x - window.frame.width / 2,
                                      y: mouse.y - grabOffset.y))
    }

    override func mouseUp(with event: NSEvent) {
        let wasPressed = downPoint != nil
        let wasDragging = grabOffset != nil
        cancelPress()
        if wasDragging {
            onDragEnded?()
        } else if wasPressed {
            onPressEnded?()
        }
    }
}

import AppKit

/// Borderless, transparent, non-activating panel for one speech bubble: the pet window's level and Spaces,
/// no shadow, and it always lets mouse events through to whatever is below.
final class BubbleWindow: NSPanel {
    private let bubbleView = BubbleView(frame: NSRect(x: 0, y: 0, width: 1, height: 1))

    init() {
        super.init(
            contentRect: NSRect(x: 0, y: 0, width: 1, height: 1),
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        level = .floating
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        hidesOnDeactivate = false
        isMovable = false
        isReleasedWhenClosed = false
        animationBehavior = .none
        ignoresMouseEvents = true
        contentView = bubbleView
    }

    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }

    func show(_ image: CGImage) {
        bubbleView.show(image)
    }
}

import CoreGraphics

/// Where a speech bubble goes relative to its pet, in AppKit screen coordinates (origin bottom-left, y up).
public enum BubbleLayout {
    public struct Placement: Equatable, Sendable {
        public var origin: CGPoint      // bubble's bottom-left, tail included
        public var tailX: CGFloat       // tail's left edge, from the bubble's left edge
    }

    /// `petRect`: the pet's opaque area on screen. `bodyInset`: the cap width the tail must stay inside of.
    /// Centers the tail over the pet, keeps the bubble inside `screen`, lowers it when the pet is near the top.
    /// A bubble wider than the screen aligns to the screen's left edge. Results are whole points.
    public static func place(petRect: CGRect, bubbleSize: CGSize, tailWidth: CGFloat, bodyInset: CGFloat,
                             gap: CGFloat, screen: CGRect) -> Placement {
        let x = clamp((petRect.midX - bubbleSize.width / 2).rounded(),
                      screen.minX, screen.maxX - bubbleSize.width)
        let y = min((petRect.maxY + gap).rounded(), screen.maxY - bubbleSize.height)
        let tailX = clamp((petRect.midX - tailWidth / 2 - x).rounded(),
                          bodyInset, bubbleSize.width - bodyInset - tailWidth)
        return Placement(origin: CGPoint(x: x, y: y), tailX: tailX)
    }

    /// Where a pet's head is: the half of its opaque area on the side it faces (sprites are drawn facing
    /// right and mirrored when facing left). Pass it as `petRect` so the tail points at the head.
    public static func headArea(of petRect: CGRect, facing: Facing) -> CGRect {
        var head = petRect
        head.size.width = petRect.width / 2
        if facing == .right { head.origin.x = petRect.midX }
        return head
    }

    /// `value` inside `lower...upper`; `lower` wins when the range is empty.
    private static func clamp(_ value: CGFloat, _ lower: CGFloat, _ upper: CGFloat) -> CGFloat {
        max(lower, min(value, upper))
    }
}

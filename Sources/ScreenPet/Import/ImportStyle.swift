import AppKit
import SwiftUI

/// Visual tokens for the import window. The accent is a softened chroma-key magenta:
/// the color the user's sheet is drawn on, turned into the window's one signal color.
enum ImportStyle {
    static let accent = Color(nsColor: NSColor(name: nil) { appearance in
        appearance.isDark
            ? NSColor(srgbRed: 1.00, green: 0.42, blue: 0.71, alpha: 1)
            : NSColor(srgbRed: 0.80, green: 0.10, blue: 0.47, alpha: 1)
    })

    static let checkerLight = Color(nsColor: NSColor(name: nil) { appearance in
        appearance.isDark ? NSColor(white: 0.17, alpha: 1) : NSColor(white: 1.0, alpha: 1)
    })

    static let checkerDark = Color(nsColor: NSColor(name: nil) { appearance in
        appearance.isDark ? NSColor(white: 0.21, alpha: 1) : NSColor(white: 0.93, alpha: 1)
    })

    static let panel = Color(nsColor: .controlBackgroundColor)
    static let hairline = Color(nsColor: .separatorColor)

    /// The steps were laid out for 764 pt; the pet strip and its divider sit on top of that.
    static let windowSize = CGSize(width: 720, height: 764 + petStripHeight + 1)
    static let petStripHeight: CGFloat = 54
    static let petChipHeight: CGFloat = 34
    static let petThumbnailSize: CGFloat = 26
    /// The shortest the window's content gets on a small screen; below the ideal height the steps scroll.
    static let minimumWindowHeight: CGFloat = 480
    static let cornerRadius: CGFloat = 10

    /// The drop look, shared by step 1's drop zone and the window-wide highlight.
    static let dropTargetWash = 0.08
    static let dropTargetLineWidth: CGFloat = 2
    static let dropDash: [CGFloat] = [6, 5]
    static let railWidth: CGFloat = 28

    static let stepTitle = Font.system(size: 13, weight: .semibold)
    static let badge = Font.system(size: 12, weight: .bold, design: .rounded)
    static let numeric = Font.system(size: 12, weight: .medium, design: .monospaced)
}

private extension NSAppearance {
    var isDark: Bool { bestMatch(from: [.aqua, .darkAqua]) == .darkAqua }
}

/// A sprite drawn with nearest-neighbor scaling, so pixels stay square.
struct PixelImage: View {
    let image: CGImage

    var body: some View {
        Image(decorative: image, scale: 1)
            .resizable()
            .interpolation(.none)
            .antialiased(false)
    }
}

/// Transparency checkerboard drawn behind sprites.
struct Checkerboard: View {
    var cell: CGFloat = 8

    var body: some View {
        Canvas { context, size in
            context.fill(Path(CGRect(origin: .zero, size: size)), with: .color(ImportStyle.checkerLight))
            let columns = Int((size.width / cell).rounded(.up))
            let rows = Int((size.height / cell).rounded(.up))
            var path = Path()
            for row in 0..<rows {
                for column in 0..<columns where (row + column).isMultiple(of: 2) {
                    path.addRect(CGRect(x: CGFloat(column) * cell, y: CGFloat(row) * cell, width: cell, height: cell))
                }
            }
            context.fill(path, with: .color(ImportStyle.checkerDark))
        }
        .accessibilityHidden(true)
    }
}

/// A rounded, hairline-bordered surface.
struct PanelBackground: ViewModifier {
    func body(content: Content) -> some View {
        content
            .background(ImportStyle.panel, in: RoundedRectangle(cornerRadius: ImportStyle.cornerRadius))
            .overlay(RoundedRectangle(cornerRadius: ImportStyle.cornerRadius).strokeBorder(ImportStyle.hairline))
    }
}

extension View {
    func panel() -> some View { modifier(PanelBackground()) }
}

/// One numbered step on the left rail. Inactive steps show only their dimmed header,
/// so the empty window already reads as the route: drop, check, match, save.
struct StepSection<Content: View>: View {
    let number: Int
    let title: String
    var isActive = true
    var isLast = false
    @ViewBuilder var trailing: () -> AnyView
    @ViewBuilder var content: () -> Content

    init(number: Int, title: String, isActive: Bool = true, isLast: Bool = false,
         trailing: @escaping () -> AnyView = { AnyView(EmptyView()) },
         @ViewBuilder content: @escaping () -> Content) {
        self.number = number
        self.title = title
        self.isActive = isActive
        self.isLast = isLast
        self.trailing = trailing
        self.content = content
    }

    var body: some View {
        HStack(alignment: .top, spacing: 12) {
            Text("\(number)")
                .font(ImportStyle.badge)
                .foregroundStyle(isActive ? Color.white : Color.secondary)
                .frame(width: 22, height: 22)
                .background(Circle().fill(isActive ? ImportStyle.accent : Color.secondary.opacity(0.18)))
                .frame(width: ImportStyle.railWidth)
                .accessibilityHidden(true)

            VStack(alignment: .leading, spacing: 10) {
                HStack(alignment: .firstTextBaseline) {
                    Text(title)
                        .font(ImportStyle.stepTitle)
                        .foregroundStyle(isActive ? .primary : .tertiary)
                        .accessibilityAddTraits(.isHeader)
                    Spacer(minLength: 8)
                    trailing()
                }
                .frame(minHeight: 22)
                if isActive {
                    content()
                }
            }
            .padding(.bottom, isLast ? 0 : 18)
        }
        .background(alignment: .topLeading) {
            if !isLast {
                // The rail joining this step's badge to the next one.
                Rectangle()
                    .fill(ImportStyle.hairline)
                    .frame(width: 1)
                    .padding(.top, 26)
                    .padding(.bottom, 4)
                    .offset(x: ImportStyle.railWidth / 2)
                    .accessibilityHidden(true)
            }
        }
    }
}

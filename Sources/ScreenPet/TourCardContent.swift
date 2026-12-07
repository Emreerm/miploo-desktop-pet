import AppKit
import ScreenPetCore

/// The card's inside, laid out on the card's pixel grid: a pixel paw and the title in the pixel font, a lilac rule,
/// three numbered steps (number squares in the pixel font, headings and details in the system font so they stay
/// readable, buttons under steps 1 and 3), another rule and Done at the bottom right. Built anew for each language;
/// `paint` draws the pixel layer once the tail's place under the paw is known.
@MainActor
final class TourCardContent {
    /// Card width in card pixels (344 points): step 2's detail fits in two lines in both languages.
    static let columns = 172

    let view = TourCardView()
    let copyButton: PixelButton
    private(set) var size = NSSize.zero
    private let background = BubbleView(frame: .zero)
    private let title = L10n.string(.cardTitle)

    /// Rows (from the top) of the paw's top, the rules and each number square's top.
    private let pawRow = TourCardArt.tailHeight + 7
    private var ruleRows: [Int] = []
    private var badgeRows: [Int] = []

    private static let side = 8                          // card pixels from the body's edge to the content
    private static let textX: CGFloat = 48               // points: the step text column, also the title's start
    private static var textWidth: CGFloat { CGFloat(columns) * TourCardArt.unit - textX - 16 }

    init(target: AnyObject, copy: Selector, importImage: Selector, done: Selector) {
        copyButton = PixelButton(title: L10n.string(L10n.TourKey.copyPrompt), isMain: false, target: target, action: copy)
        let importButton = PixelButton(title: L10n.string(.importImage), isMain: false, target: target,
                                       action: importImage)
        let doneButton = PixelButton(title: L10n.string(.done), isMain: true, target: target, action: done)
        doneButton.keyEquivalent = "\r"
        describe(copyButton, help: .copyPromptHelp)
        describe(importButton, help: .importHelp)
        describe(doneButton, help: .doneHelp)
        view.addSubview(background)
        view.setAccessibilityElement(true)
        view.setAccessibilityRole(.group)
        view.setAccessibilityLabel(title)
        layOut(copy: copyButton, importButton: importButton, done: doneButton)
    }

    // MARK: - Layout

    private func layOut(copy: PixelButton, importButton: PixelButton, done: PixelButton) {
        let unit = TourCardArt.unit
        ruleRows = [pawRow + TourCardArt.pawSize.height + 6]
        var rowTop = ruleRows[0] + 7
        let steps: [(L10n.TourKey, L10n.TourKey, PixelButton?)] = [
            (.stepCopy, .stepCopyDetail, copy),
            (.stepMake, .stepMakeDetail, nil),
            (.stepImport, .stepImportDetail, importButton),
        ]
        for (index, step) in steps.enumerated() {
            badgeRows.append(rowTop)
            let bottom = layOutStep(number: index + 1, heading: step.0, detail: step.1, button: step.2,
                                    top: CGFloat(rowTop) * unit)
            rowTop = Int(((bottom + 14) / unit).rounded(.up))
        }
        ruleRows.append(rowTop)
        let doneWidth = done.fittingWidth()
        let doneTop = CGFloat(rowTop + 1) * unit + 10
        let width = CGFloat(Self.columns) * unit
        done.frame = NSRect(x: width - 16 + unit - doneWidth, y: doneTop, width: doneWidth, height: PixelButton.height)
        view.addSubview(done)
        let height = ((done.frame.maxY + 12) / unit).rounded(.up) * unit
        size = NSSize(width: width, height: height)
        view.frame = NSRect(origin: .zero, size: size)
        background.frame = view.bounds
    }

    /// Places one step's heading, detail and button; returns the step's bottom in points.
    private func layOutStep(number: Int, heading: L10n.TourKey, detail: L10n.TourKey, button: PixelButton?,
                            top: CGFloat) -> CGFloat {
        let unit = TourCardArt.unit
        let headingLabel = label(L10n.string(heading), font: .systemFont(ofSize: 13, weight: .semibold), alpha: 1)
        headingLabel.setAccessibilityLabel("\(number). \(L10n.string(heading))")
        var y = place(headingLabel, y: top + 3) + 2
        y = place(label(L10n.string(detail), font: .systemFont(ofSize: 12), alpha: 0.8), y: y)
        if let button {
            let buttonTop = ((y + 8) / unit).rounded(.up) * unit
            let alternates = button === copyButton ? [L10n.string(.copied)] : []
            button.frame = NSRect(x: Self.textX - unit, y: buttonTop, width: button.fittingWidth(alternateTitles: alternates),
                                  height: PixelButton.height)
            view.addSubview(button)
            y = button.frame.maxY
        }
        return max(y, CGFloat(badgeRowsBottom(top: top)))
    }

    private func badgeRowsBottom(top: CGFloat) -> CGFloat {
        top + CGFloat(TourCardArt.badgeSize) * TourCardArt.unit
    }

    /// Adds `field` at `y` in the text column; returns its bottom.
    private func place(_ field: NSTextField, y: CGFloat) -> CGFloat {
        let fitted = field.sizeThatFits(NSSize(width: Self.textWidth, height: .greatestFiniteMagnitude))
        field.frame = NSRect(x: Self.textX, y: y, width: Self.textWidth, height: fitted.height.rounded(.up))
        view.addSubview(field)
        return field.frame.maxY
    }

    private func label(_ text: String, font: NSFont, alpha: CGFloat) -> NSTextField {
        let field = NSTextField(wrappingLabelWithString: text)
        field.font = font
        field.textColor = TourCardArt.ink.withAlphaComponent(alpha)
        field.isSelectable = false
        field.drawsBackground = false
        field.preferredMaxLayoutWidth = Self.textWidth
        return field
    }

    private func describe(_ button: PixelButton, help: L10n.TourKey) {
        button.toolTip = L10n.string(help)
        button.setAccessibilityHelp(L10n.string(help))
    }

    // MARK: - Pixels

    /// Draws the frame with its tail at column `tailX`, the paw, the rules, the number squares and the pixel-font
    /// text, `backing` device pixels per point.
    func paint(tailX: Int, backing: Int) {
        let unit = TourCardArt.unit
        let rows = Int((size.height / unit).rounded()) - TourCardArt.tailHeight
        var canvas = TourCardArt.card(width: Self.columns, bodyHeight: rows, tailX: tailX)
        TourCardArt.drawPaw(on: &canvas, x: Self.side, y: pawRow)
        for row in ruleRows {
            TourCardArt.drawRule(on: &canvas, x: Self.side, y: row, width: Self.columns - 2 * Self.side)
        }
        for row in badgeRows {
            TourCardArt.drawBadge(on: &canvas, x: Self.side, y: row)
        }
        let scale = Int(unit) * max(backing, 1)
        let titleText = BubbleText(title, scale: scale)
        let titleColumn = Int(Self.textX / unit)
        let capHeight = PixelFont.shared.capHeight
        let image = canvas.image(scale: scale) { [badgeRows, pawRow] context in
            TourCardArt.draw(titleText, in: context, x: titleColumn, baselineRow: pawRow + TourCardArt.pawSize.height,
                             canvasHeight: canvas.height, scale: scale, color: TourCardArt.ink)
            for (index, row) in badgeRows.enumerated() {
                let digit = BubbleText("\(index + 1)", scale: scale)
                let size = TourCardArt.badgeSize
                TourCardArt.draw(digit, in: context, x: Self.side + (size - digit.width) / 2,
                                 baselineRow: row + (size - capHeight) / 2 + capHeight,
                                 canvasHeight: canvas.height, scale: scale, color: TourCardArt.paper)
            }
        }
        if let image { background.show(image) }
    }
}

/// The card's content view: flipped, so the layout reads top to bottom like the pixel rows.
final class TourCardView: NSView {
    override var isFlipped: Bool { true }
}

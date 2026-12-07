import AppKit
import os
import ScreenPetCore

/// The tour's last card, under the paw in the menu bar: how to make your own pet in three steps, with Copy Prompt
/// (the menu's one-image prompt), Import… and Done. A borderless panel that never activates the app and opens
/// without taking the keyboard: the user's frontmost app keeps it until the user clicks the card. Then Esc and Done
/// (also Return) close it. Clicking elsewhere leaves it open. It keeps its own paper color in light and dark menu
/// bars, like the speech bubble, and is drawn on whole card pixels so it stays crisp at 1x and 2x.
@MainActor
final class TourCard {
    /// The paw button's frame on screen, nil when the status item is not shown.
    private let anchor: () -> NSRect?
    private let onCopyPrompt: () -> Void
    /// Import… was chosen; the card is already closed.
    var onImport: (() -> Void)?
    /// Done or Esc closed the card (not `close()`).
    var onClose: (() -> Void)?

    private var panel: TourCardPanel?
    private var copyButton: PixelButton?
    private var copiedGeneration = 0
    /// The paw's frame the card was placed under (nil: the fallback place).
    private var placedAnchor: NSRect?
    /// When the card opened; only right after that may it move from the fallback place to the paw.
    private var openedAt = Date.distantPast
    /// The language the card was laid out in; a settings change rebuilds it only when this differs.
    private var appliedLanguage = ""
    private var observers: [NSObjectProtocol] = []
    private static let copiedFeedback: Duration = .milliseconds(1500)
    private let logger = Logger(subsystem: "com.emreerim.ScreenPet", category: "tour")

    init(anchor: @escaping () -> NSRect?, onCopyPrompt: @escaping () -> Void) {
        self.anchor = anchor
        self.onCopyPrompt = onCopyPrompt
    }

    var isOpen: Bool { panel?.isVisible == true }

    /// Shows the card under the paw without making it key.
    func open() {
        guard panel == nil else { return }
        let panel = TourCardPanel()
        panel.onCancel = { [weak self] in self?.closeByUser() }
        self.panel = panel
        openedAt = Date()
        rebuild()
        panel.orderFrontRegardless()
        observe()
    }

    /// Closes the card without telling `onClose`.
    func close() {
        guard let panel else { return }
        for token in observers {
            NotificationCenter.default.removeObserver(token)
        }
        observers.removeAll()
        copiedGeneration += 1
        panel.orderOut(nil)
        panel.close()
        self.panel = nil
        copyButton = nil
    }

    // MARK: - Building

    /// Right after launch the status item may not be laid out yet, so the card opens at the fallback place; it
    /// moves under the paw once the paw has its place, within `settleTime` of opening. Otherwise the card stays
    /// where it opened while it is open (an auto-hidden menu bar showing or hiding does not move it). Cheap when
    /// nothing changes; the tour calls it on every step.
    func followAnchor() {
        guard panel != nil, placedAnchor == nil, Date().timeIntervalSince(openedAt) < Self.settleTime,
              menuBarAnchor() != nil else { return }
        rebuild()
    }

    private static let settleTime: TimeInterval = 2

    /// Lays the card out in the current language and places it under the paw.
    private func rebuild() {
        guard let panel else { return }
        placedAnchor = menuBarAnchor()
        appliedLanguage = L10n.currentLanguage
        let target = placedAnchor ?? Self.fallbackAnchor()
        let screen = NSScreen.screens.first { $0.frame.intersects(target) } ?? NSScreen.screens.first
        let backing = Int((screen?.backingScaleFactor ?? 2).rounded())
        let content = TourCardContent(target: self, copy: #selector(copyPrompt), importImage: #selector(importImage),
                                      done: #selector(done))
        copyButton = content.copyButton
        let size = content.size
        let visible = screen?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
        let x = min(max(target.midX - size.width / 2, visible.minX + 8), visible.maxX - size.width - 8).rounded()
        let top = min(target.minY - 2, visible.maxY).rounded()
        let tailX = Int(((target.midX - x) / TourCardArt.unit).rounded(.down))
        content.paint(tailX: tailX, backing: backing)
        panel.setFrame(NSRect(x: x, y: top - size.height, width: size.width, height: size.height), display: false)
        logger.debug("Tour card at x \(Double(x)), tail column \(tailX); paw at \(String(describing: target), privacy: .public)")
        panel.contentView = content.view
        panel.setAccessibilityLabel(L10n.string(.cardTitle))
    }

    /// The paw's frame when it sits in a menu bar (at the top edge of a screen); nil before the status item is laid
    /// out or while it is not shown.
    private func menuBarAnchor() -> NSRect? {
        guard let frame = anchor(), frame.width > 0, frame.height > 0 else { return nil }
        let onTop = NSScreen.screens.contains { screen in
            screen.frame.contains(NSPoint(x: frame.midX, y: frame.midY)) && abs(screen.frame.maxY - frame.maxY) <= 4
        }
        return onTop ? frame : nil
    }

    /// Without a visible paw: the top right of the main screen, where the paw usually is.
    private static func fallbackAnchor() -> NSRect {
        let visible = NSScreen.screens.first?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
        return NSRect(x: visible.maxX - 120, y: visible.maxY, width: 24, height: 22)
    }

    private func observe() {
        let center = NotificationCenter.default
        observers.append(center.addObserver(forName: Settings.changedNotification, object: nil,
                                            queue: .main) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, L10n.currentLanguage != self.appliedLanguage else { return }
                self.rebuild()
            }
        })
        observers.append(center.addObserver(forName: NSApplication.didChangeScreenParametersNotification,
                                            object: nil, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.rebuild() }
        })
    }

    // MARK: - Actions

    @objc private func copyPrompt() {
        onCopyPrompt()
        copiedGeneration += 1
        let generation = copiedGeneration
        copyButton?.title = L10n.string(.copied)
        copyButton?.needsDisplay = true
        Task { @MainActor [weak self] in
            try? await Task.sleep(for: Self.copiedFeedback)
            guard let self, self.copiedGeneration == generation else { return }
            self.copyButton?.title = L10n.string(L10n.TourKey.copyPrompt)
            self.copyButton?.needsDisplay = true
        }
    }

    @objc private func importImage() {
        close()
        onImport?()
    }

    @objc private func done() {
        closeByUser()
    }

    private func closeByUser() {
        guard panel != nil else { return }
        close()
        onClose?()
    }
}

/// Borderless, transparent, non-activating: it becomes key only when the user clicks it, so Esc reaches it then
/// and never before. Not in the window cycle, on every Space and over full-screen apps, like the menu bar.
final class TourCardPanel: NSPanel {
    var onCancel: (() -> Void)?

    init() {
        super.init(contentRect: NSRect(x: 0, y: 0, width: 1, height: 1),
                   styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        level = .statusBar
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle, .fullScreenAuxiliary]
        hidesOnDeactivate = false
        isMovable = false
        isReleasedWhenClosed = false
        animationBehavior = .none
        becomesKeyOnlyIfNeeded = false
        // The card keeps its own colors; light controls whatever the menu bar looks like.
        appearance = NSAppearance(named: .aqua)
        setAccessibilityRole(.popover)
    }

    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }

    override func cancelOperation(_ sender: Any?) {
        onCancel?()
    }
}

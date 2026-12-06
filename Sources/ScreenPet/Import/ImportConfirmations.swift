import AppKit
import ScreenPetCore

/// The import window's two confirmations, shown as sheets. Cancel is the default (Return) and answers
/// Escape in every language; the destructive button has no key equivalent and is marked as such.
///
/// Why Escape needs help: `NSAlert` gives Escape only to a button whose title is exactly the English "Cancel",
/// and a button has a single key equivalent. Here Cancel already holds Return, and in Turkish it is titled
/// "Vazgeç", so no button would answer Escape. While the sheet is up, a local key monitor ends it with
/// Cancel's response on Escape (and on Command-period).
enum ImportConfirmations {
    /// Asked before switching pets or action tabs, adding a pet, loading another file, closing or quitting.
    static func discard(_ loss: UnsavedChanges.Loss, petName: String) -> NSAlert {
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = L10n.string(.discardTitle)
        alert.informativeText = L10n.format(detailKey(for: loss), petName)
        addButtons(to: alert, proceed: .discardConfirm)
        return alert
    }

    /// Names the pet and says its files go to the Trash, where they can be put back.
    static func delete(petName: String) -> NSAlert {
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = L10n.format(.petDeleteTitle, petName)
        alert.informativeText = L10n.string(.petDeleteDetail)
        addButtons(to: alert, proceed: .petDeleteConfirm)
        return alert
    }

    /// The button that goes ahead (discard, or move to Trash).
    static let proceed = NSApplication.ModalResponse.alertSecondButtonReturn
    static let cancel = NSApplication.ModalResponse.alertFirstButtonReturn

    /// Shows `alert` as a sheet on `window`; Escape answers Cancel while it is up.
    @MainActor
    static func present(_ alert: NSAlert, on window: NSWindow,
                        completion: @escaping @MainActor (NSApplication.ModalResponse) -> Void) {
        let sheet = alert.window
        let monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            let isEscape = event.keyCode == escapeKeyCode
            let isCommandPeriod = event.modifierFlags.contains(.command) && event.charactersIgnoringModifiers == "."
            guard event.window === sheet, isEscape || isCommandPeriod else { return event }
            window.endSheet(sheet, returnCode: cancel)
            return nil
        }
        alert.beginSheetModal(for: window) { response in
            if let monitor { NSEvent.removeMonitor(monitor) }
            MainActor.assumeIsolated { completion(response) }
        }
    }

    private static let escapeKeyCode: UInt16 = 53

    private static func detailKey(for loss: UnsavedChanges.Loss) -> L10n.Key {
        switch loss {
        case .image: return .discardImageDetail
        case .frameMarks: return .discardMarksDetail
        case .scale: return .discardScaleDetail
        }
    }

    /// Cancel is added first and bound to Return; the destructive button gets no key equivalent, so Return can
    /// never trigger it, and AppKit's title-based defaults are replaced in every language.
    private static func addButtons(to alert: NSAlert, proceed: L10n.Key) {
        alert.addButton(withTitle: L10n.string(.discardCancel)).keyEquivalent = "\r"
        let destructive = alert.addButton(withTitle: L10n.string(proceed))
        destructive.keyEquivalent = ""
        destructive.hasDestructiveAction = true
    }
}

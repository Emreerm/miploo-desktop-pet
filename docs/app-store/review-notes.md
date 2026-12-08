# Notes for App Review

Paste the section below into App Store Connect > App Review Information > Notes. Sign-in required: **No**.

---

Thank you for reviewing Miploo.

MENU BAR APP, NO DOCK ICON
Miploo is a menu bar app (LSUIElement). It shows no Dock icon and no main window. All its commands are in the paw icon in the menu bar, at the top right of the screen next to the other status items.

NO LOGIN, NO NETWORK
There is no account and no sign-in. The app makes no network requests, collects no data and has no in-app purchases.

FIRST LAUNCH
On first launch a bundled sample pet named Boncuk (a pixel art curly poodle) lands at the bottom of the screen and gives a short tour in speech bubbles: it asks you to pet it, lift it and drop it, then points at the paw in the menu bar, where a small card explains how to make your own pet. Each action step moves on by itself after at most 20 seconds; the card closes when you close it or after two minutes. "Skip Tour" at the top of the paw menu ends the tour at once; "Show Tour" runs it again.

HOW TO TRY IT
- Petting: rest the mouse pointer on the pet for a moment, without clicking. It stops to be petted and says a short line.
- Lifting: drag the pet upward and release it. It falls back to the bottom of the screen.
- Pet Size, Speech Bubbles, Hide Pet and Language / Dil (English or Turkish) are in the paw menu.
- Importing: choose "Import Sprite Sheet…" in the paw menu. The window lists Boncuk at the top; "New Pet" adds a pet and the pencil renames it. No extra file is needed to review the app, because the sample pet is bundled. A sprite sheet is an image the user generates elsewhere from the text that "Copy Prompt" puts on the clipboard.

HOW TO QUIT
Paw menu > "Quit Miploo" (last item).

ENTITLEMENTS
- com.apple.security.app-sandbox.
- com.apple.security.files.user-selected.read-only: used only to read the sprite sheet image the user picks in the open panel or drops on the import window. Imported pets are saved only in the app's container.

The app reads the system's time since the last input event (CGEventSource) once a second while a pet is on screen, so pets can fall asleep while the user is away. It does not monitor keystrokes or clicks and asks for no permission.

# First-Run Tour Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task.

**Goal:** On the first launch a bundled guide pet lands on screen and walks the user through petting, lifting, dropping and making their own pet; the tour can be skipped and replayed.

**Architecture:** The tour's order, timing and lines live in `ScreenPetCore` as a pure state machine (`TourScript`) the app feeds once per tick, the same way `EncounterSession` works. The app adds the bundled sample pet, a sticky tour bubble on the guide pet, a card anchored to the status item, the menu items and the persisted "tour seen" setting.

**Tech Stack:** Swift 5.10, macOS 14+, AppKit (SwiftUI allowed inside the card), XCTest for Core. No third-party dependencies.

**Spec:** `docs/superpowers/specs/2026-12-07-first-run-tour-design.md` (Turkish, binding)

## Global Constraints

- `swift build` with zero warnings; full `swift test` green. Core is pure (no AppKit); the app target has no tests.
- Lines: one line, at most 26 characters (`SpeechLines.maxLength`), only characters in `Sources/ScreenPet/Resources/PixelifySans.ttf`; "…" is one character; Turkish and English.
- Exact values: step time limits 3 s, 20 s, 20 s, 20 s, 2 s, 120 s; pause after a completed action 1.5 s; sample pet name "Boncuk"; sample pet adds at most 1 MB to the app bundle.
- The tour starts by itself only when the library has no pets AND the tour was never seen. It never adds a pet to a library that has one.
- No permission prompts, no network, no new timer (the pets' shared ticker drives the tour), no window that takes focus by force or swallows clicks outside itself.
- Files stay under 400 lines; functions under 50; no force unwraps in new code.
- Verification never writes preferences, never touches the real library, `/Applications`, `~/.claude`, the repo's `dist/` or the owner's running app, never injects input, never opens the import window. Settings only as launch arguments; `--demo-tour` persists nothing.
- The root files `Minecraft.ttf`, `new-logo.png`, `readme-product.png` are the owner's: never touch, reference or commit them.

## Review Focus

1. The user never does what a step asks — the tour still reaches its end within the sum of the time limits and closes its bubble and card.
2. The guide pet is hidden, deleted or reloaded mid-tour, or speech bubbles are turned off — the tour ends cleanly, counted as seen, nothing left on screen.
3. An existing user with pets upgrades — no tour, no sample pet, no setting written until they choose "Show Tour".
4. The user goes away mid-tour and returns — the tour resumes at the same step; the pet does not sleep-talk over the tour bubble.
5. The user does things out of order (drags the pet during step 2, drops it during step 3, opens the import window from the menu) — the tour neither sticks nor shows a stale bubble.

---

### Task 1: Tour script in Core

**Files:**
- Create: `Sources/ScreenPetCore/TourScript.swift`, `Sources/ScreenPetCore/TourLines.swift`
- Test: `Tests/ScreenPetCoreTests/TourScriptTests.swift`, `Tests/ScreenPetCoreTests/TourLinesTests.swift`

**Interfaces — Produces:**

```swift
public enum TourStep: Int, CaseIterable, Sendable { case hello, petMe, liftMe, dropMe, lookUp, makeYourOwn }

public struct TourScript: Equatable, Sendable {
    public enum Command: Equatable, Sendable {
        case show(TourStep)            // put this step's sticky bubble on the guide pet (replaces any tour bubble)
        case cheer(TourStep)           // the user did it: say this step's cheer line once
        case openCard                  // open the card under the paw
        case closeCard
        case finished                  // close the tour bubble; mark the tour seen
    }
    /// What the app observed this tick.
    public struct Input: Equatable, Sendable {
        public var events: Set<SpeechEvent>   // this tick's .petted / .pickedUp / .landed of the guide pet
        public var guideIsPresent: Bool       // guide pet shown and not deleted
        public var bubblesEnabled: Bool
        public var isUserAway: Bool
        public var cardIsOpen: Bool
        public var skipRequested: Bool
        public init(...)
    }
    public static let limits: [TourStep: TimeInterval]   // 3, 20, 20, 20, 2, 120
    public static let cheerPause: TimeInterval = 1.5
    public init(start: TimeInterval, bubblesEnabled: Bool)
    public private(set) var step: TourStep?              // nil once finished
    public var isFinished: Bool { get }
    /// Commands to carry out now, in order. Call once per tick until `isFinished`.
    public mutating func step(now: TimeInterval, input: Input) -> [Command]
}

public enum TourLines {
    /// The step's bubble; `.hello` names the guide when the result fits 26 characters and `canDraw(name)`.
    public static func line(for step: TourStep, guideName: String, language: String, canDraw: (String) -> Bool) -> String
    /// Cheer lines for the three action steps (at least 3 each per language); empty for the others.
    public static func cheers(for step: TourStep, language: String) -> [String]
}
```

**Rules the tests pin:**
- First call emits `show(.hello)`. A step ends when its condition is met (`petMe`: `.petted`; `liftMe`: `.pickedUp`; `dropMe`: `.landed`; `lookUp`: its limit, then `openCard` is emitted together with `show(.makeYourOwn)`; `makeYourOwn`: the card was open and is now closed) or its limit passes.
- Completing `petMe`/`liftMe`/`dropMe` by the user's action emits `cheer(step)` and waits `cheerPause` before the next `show`. A step that timed out emits no cheer.
- `liftMe` timed out → `dropMe` is skipped. `.pickedUp` seen during `petMe` completes `petMe` without a cheer and goes to `dropMe` (the pet is in the air); `.landed` seen during `liftMe` goes to `lookUp`.
- While `isUserAway` the clock of the current step does not run (time away is not counted) and nothing is emitted; on return the current step's `show` is emitted again.
- `skipRequested`, `!guideIsPresent`, or `!bubblesEnabled` after the start → `closeCard` (only when the card is open) and `finished`. Started with `bubblesEnabled: false` → first call emits `openCard`, and the script finishes when the card closes or after 120 s.
- After `finished`, `step` returns `[]` and `isFinished` is true. `finished` is emitted exactly once. The whole tour ends within the sum of the limits plus three cheer pauses, whatever the input (tested with random inputs over 200 seeds at 30 Hz and at 4 Hz, away time excluded).
- Lines: every step and cheer in both languages is at most 26 characters, drawable in the font, no newline, no "..."; `.hello` with "Boncuk", "Tarçın", a 30-character name (falls back to "Merhaba!" / "Hi there!"), an undrawable name, a blank name. Step lines exactly as in the spec's table.

- [ ] **Step 1:** Write `TourScriptTests` and `TourLinesTests` for the rules above. Run: FAIL.
- [ ] **Step 2:** Implement. Run: PASS; full `swift test`; `swift build` with zero warnings.

### Task 2: App wiring, sample pet, card and README

**Files:**
- Create: `Sources/ScreenPet/TourController.swift` (feeds `TourScript`, carries out commands), `Sources/ScreenPet/TourCard.swift` (the card), `Sources/ScreenPet/SamplePet.swift` (installs the bundled pet), sample pet files under `Sources/ScreenPet/Resources/`, `scripts/derive-sample-pet.sh` (how the bundled files are produced from `Tests/ScreenPetCoreTests/Fixtures/sample-grid8.png`)
- Modify: `AppDelegate.swift` (launch decision, `--demo-tour`), `PetCoordinator.swift` (tour hook after each tick, guide choice), `PetController+Speech.swift` (sticky tour bubble; other lines of the guide silenced during the tour), `PetCoordinator+Encounters.swift` (guide not a candidate during the tour), `StatusMenu.swift` ("Show Tour" always; "Skip Tour" at the top while running), `Settings.swift` (`tourSeen`), localization strings, `scripts/build-app.sh` if resources need it, `README.md`

**Interfaces — Consumes:** Task 1's `TourScript`, `TourStep`, `TourLines`.

**Requirements:**
- Launch: library empty and `tourSeen` false (and no `--open-import`) → install the sample pet as a normal pet named "Boncuk" through the library's own API, show it, start the tour. Otherwise nothing. `--demo-tour` starts the tour regardless and never writes `tourSeen`.
- Menu "Show Tour": guide = first shown pet; none in the library → install the sample; pets hidden → show them first. Running tour → the item is "Skip Tour" at the top of the menu.
- The tour bubble is sticky: it stays until the script replaces or closes it, follows the pet, survives dragging, and is never replaced by the pet's other lines; a cheer replaces it briefly and the next `show` follows. During the tour the guide pet says nothing else and is not an encounter candidate; other pets behave as usual.
- The card: anchored to the status item's button; does not open the menu; three numbered steps as in the spec; "Copy Prompt" copies the same one-image prompt as the menu's *All Actions (One Image)* and shows "Copied" / "Kopyalandı"; "Import…" opens the import window and ends the tour; "Done" and Esc close it; clicking elsewhere does not. Readable in light and dark appearance; pixel look consistent with the speech bubble (bubble colors #2C183C, #F8ECD4, #C8B8E0; Pixelify Sans for the title, system font for body text). Rebuilds on language change.
- `tourSeen` is written when the script emits `finished` (not under `--demo-tour`).
- README: a short "First launch" section; mention the sample pet and that it can be deleted.
- Verification (strict rules in Global Constraints): launch the debug app with a temporary empty library and `--demo-tour`, capture single windows: the sample pet with the hello bubble, a later step, the card (light and dark), Turkish and English. The action steps cannot be exercised without input: say so; show they time out and the tour reaches the card. Confirm with a library that has a pet and no `--demo-tour` that nothing starts. Report bundle size added.

- [ ] **Step 1:** Sample pet resources and installer; launch decision.
- [ ] **Step 2:** Tour controller, sticky bubble, guide silencing, encounter exclusion.
- [ ] **Step 3:** Card and menu items, setting, localization.
- [ ] **Step 4:** README, verification captures, full `swift test`, `swift build` with zero warnings.

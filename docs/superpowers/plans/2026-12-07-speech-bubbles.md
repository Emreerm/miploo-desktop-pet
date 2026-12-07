# Speech Bubbles Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** At certain moments a pet shows a pixel speech bubble above itself with a short line in its own voice, set in a pixel font.

**Architecture:** All rules are pure and live in `ScreenPetCore` (which events happen, whether a pet may speak, which line, how long, where the bubble sits). The app adds one click-through bubble window per speaking pet, driven by the pets' shared 30 Hz tick, and draws a three-slice pixel bubble plus text. One arbiter in the coordinator allows a single bubble at a time across pets.

**Tech Stack:** Swift 5.10, macOS 14+, AppKit, CoreText, XCTest. No third-party dependencies. Font: Pixelify Sans (SIL OFL 1.1).

**Spec:** `docs/superpowers/specs/2026-12-07-speech-bubbles-design.md` (Turkish; binding)

## Global Constraints

- `swift build` with zero warnings; full `swift test` green (396 tests before this plan).
- Rules in Core, test-first; the app target has no tests, so anything decidable without AppKit goes in Core.
- Files 200–400 lines, 800 maximum; functions under 50 lines; comments and identifiers in English.
- Turkish copy says "pet", never "hayvan" (existing L10n test).
- Every line: at most 26 characters, one line, only characters present in the bundled font; per event at least 6 lines per language (`fellAsleep`: at least 3).
- Exact values: per-pet gap 20 s; ambient 90–240 s after the pet's last bubble, only during `idle` or `sit` in routine mode; probabilities petted 1.0, pickedUp 0.7, landed 1.0, fellAsleep 0.6, woke 0.7; typewriter 30 characters/s; hold 1.8 s + 0.05 s per character; whole life at most 5 s.
- One bubble at a time across all pets. No bubble for a hidden pet or while "Hide All Pets" is on or while Speech Bubbles is off.
- No timer and no drawing while no bubble shows. The bubble window always ignores mouse events and never activates the app.
- Pixel-sharp: nearest-neighbor scaling at an integer factor, text without antialiasing or font smoothing, frames aligned to device pixels.
- The font is registered for this process only (`CTFontManagerRegisterFontsForURL`, scope `.process`); never installed. `Minecraft.ttf` never enters the repo.
- Verification never injects mouse or keyboard events, never changes system settings, never touches the real pet library (`~/Library/Application Support/ScreenPet`), `/Applications`, `~/.claude` or the repo's `dist/`; the app is launched only with a temporary home, and the owner's running ScreenPet is left alone. Captures are window-only and stay outside the repo.
- Implementers do not commit.

## Review Focus

1. A bubble that outlives its pet (pet hidden, deleted, reloaded, "Hide All Pets", bubbles switched off mid-line) — it must close at once. Test: Core `SpeechSession` returns "closed" for each of those inputs; the controller's `stop()`/`clearPet()` paths close the window (reviewer reads them).
2. A pet at the screen edge or near the top — the bubble stays fully on screen and the tail stays over the pet. Test: `BubbleLayout` cases for left edge, right edge, pet wider than bubble, pet near the top, bubble wider than the screen.
3. A line the font cannot draw or that overflows — Test: every line in both languages is at most 26 characters, has no newline, and every scalar is in the bundled font's character set (the test loads the font file from the repo).
4. Chatter — Test: with one RNG seed, 1 hour of simulated time for one idle pet produces no two bubbles closer than 20 s, no ambient bubble sooner than 90 s after the previous bubble, and no line twice in a row.
5. Two pets triggering in the same tick — exactly one speaks. Test: `SpeechArbiter` grants the first claim and refuses the second until release; a released or expired claim frees it.

---

### Task 1: Speech rules in Core

**Files:**
- Create: `Sources/ScreenPetCore/SpeechEvent.swift`, `Sources/ScreenPetCore/SpeechLines.swift`, `Sources/ScreenPetCore/SpeechRules.swift`, `Sources/ScreenPetCore/SpeechSession.swift`, `Sources/ScreenPetCore/BubbleLayout.swift`
- Modify: `Sources/ScreenPetCore/L10n.swift` (menu item key `speechBubbles`: "Speech Bubbles" / "Konuşma Balonları")
- Test: `Tests/ScreenPetCoreTests/SpeechRulesTests.swift`, `SpeechLinesTests.swift`, `SpeechSessionTests.swift`, `BubbleLayoutTests.swift`
- Add: `Sources/ScreenPet/Resources/PixelifySans.ttf` and `Sources/ScreenPet/Resources/OFL.txt` (copy from the scratch paths given in the dispatch) — needed here because `SpeechLinesTests` reads the font file by repo-relative path from `#filePath`.

**Interfaces:**
- Consumes: `PetAction`, `BehaviorMode`, `L10n` (language is the same `String` language code `L10n.string(_:language:)` takes; Turkish when it starts with "tr", otherwise English — reuse L10n's own rule).
- Produces:

```swift
public enum SpeechEvent: String, CaseIterable, Sendable { case petted, pickedUp, landed, fellAsleep, woke, ambient }

/// What the controller observed this tick.
public struct SpeechObservation: Equatable, Sendable {
    public var mode: BehaviorMode
    public var action: PetAction
    public var isDragging: Bool
    public init(mode: BehaviorMode, action: PetAction, isDragging: Bool)
}

public enum SpeechTriggers {
    /// Events implied by going from `previous` to `current` (nil previous: none).
    /// petted: mode becomes .petted. pickedUp: isDragging becomes true. landed: mode leaves .falling.
    /// fellAsleep: action becomes .sleep in routine mode. woke: action leaves .sleep in routine mode
    /// (not when the pet was picked up or petted out of it).
    public static func events(from previous: SpeechObservation?, to current: SpeechObservation) -> [SpeechEvent]
}

public enum SpeechLines {
    public static let maxLength = 26
    public static func lines(for event: SpeechEvent, language: String) -> [String]
}

/// One pet's talk state. `now` is a monotonic time in seconds.
public struct SpeechRules<RNG: RandomNumberGenerator> {
    public static var minimumGap: TimeInterval { 20 }
    public static var ambientRange: ClosedRange<TimeInterval> { 90...240 }
    public init(now: TimeInterval, rng: RNG)
    /// The line to say for `event`, or nil (probability, gap, same line twice in a row).
    /// A returned line counts as spoken: it starts the gap and re-arms the ambient timer.
    public mutating func line(for event: SpeechEvent, now: TimeInterval, language: String) -> String?
    /// True when the ambient timer has run out and `observation` is idle or sit in routine mode, not dragging.
    public func ambientDue(now: TimeInterval, observation: SpeechObservation) -> Bool
}

/// One bubble at a time across pets.
public struct SpeechArbiter {
    public init()
    public mutating func claim(_ pet: String, now: TimeInterval, until: TimeInterval) -> Bool
    public mutating func release(_ pet: String)
}

/// The life of one shown line.
public struct SpeechSession: Equatable, Sendable {
    public enum Phase: Equatable, Sendable { case popIn, typing(visible: Int), holding, closed }
    public static let charactersPerSecond: Double = 30
    public static let popInDuration: TimeInterval = 0.08
    public static let maximumLife: TimeInterval = 5
    public let text: String
    public let event: SpeechEvent
    public init(text: String, event: SpeechEvent, start: TimeInterval)
    public var end: TimeInterval { get }
    public func phase(at now: TimeInterval) -> Phase
    /// False ends the bubble at once: bubbles off, pet hidden/unloaded, or a drag began for any event but pickedUp.
    public func survives(isEnabled: Bool, isPetShown: Bool, isDragging: Bool) -> Bool
}

public enum BubbleLayout {
    public struct Placement: Equatable, Sendable {
        public var origin: CGPoint      // bubble's bottom-left, tail included
        public var tailX: CGFloat       // tail's left edge, from the bubble's left edge
    }
    /// `petRect`: the pet's opaque area on screen. `bodyInset`: the cap width the tail must stay inside of.
    /// Centers the tail over the pet, keeps the bubble inside `screen`, lowers it when the pet is near the top.
    public static func place(petRect: CGRect, bubbleSize: CGSize, tailWidth: CGFloat, bodyInset: CGFloat,
                             gap: CGFloat, screen: CGRect) -> Placement
}
```

- [ ] **Step 1:** Write `SpeechRulesTests` (triggers table; probabilities with a seeded RNG — 1.0 events always speak outside the gap, 0.7/0.6 events land within ±0.1 of their rate over 2000 fresh rules; gap; no immediate repeat; ambient due only in idle/sit routine after 90–240 s; Review Focus 4 one-hour simulation; arbiter cases of Review Focus 5). Run: FAIL (types missing).
- [ ] **Step 2:** Implement `SpeechEvent.swift` (event, observation, triggers, arbiter) and `SpeechRules.swift`. Run: PASS.
- [ ] **Step 3:** Write `SpeechLinesTests` (Review Focus 3; counts per event per language; no duplicates within an event; Turkish lines contain no "hayvan"; English and Turkish lists differ). Copy the font and `OFL.txt` into `Sources/ScreenPet/Resources/`. Run: FAIL.
- [ ] **Step 4:** Write the lines in `SpeechLines.swift`: the pet's own voice, warm, short, a little cheeky; no insults, slang or brand names; "Zzz…" style allowed for `fellAsleep`. Run: PASS.
- [ ] **Step 5:** Write `SpeechSessionTests` (pop-in until 0.08 s; `typing(visible:)` grows at 30/s and counts Characters, not bytes — test with "Çok güzel!"; holding for 1.8 s + 0.05 s × count; `end - start` never above 5 s for a 26-character line; closed after end; `survives` table of Review Focus 1) and `BubbleLayoutTests` (Review Focus 2). Run: FAIL.
- [ ] **Step 6:** Implement `SpeechSession.swift` and `BubbleLayout.swift`; add the L10n key. Run the full suite: PASS, zero warnings.

### Task 2: Bubble window, assets, wiring, menu, docs

**Files:**
- Create: `Sources/ScreenPet/Resources/bubble.png` (derived, see Step 1), `Sources/ScreenPet/AppResources.swift`, `Sources/ScreenPet/BubbleArt.swift`, `Sources/ScreenPet/BubbleView.swift`, `Sources/ScreenPet/BubbleWindow.swift`, `Sources/ScreenPet/PetController+Speech.swift`, `docs/prototype/text-bubble.png` (the owner's source image, moved from the repo root)
- Modify: `Package.swift` (`resources: [.copy("Resources")]` on the `ScreenPet` target), `scripts/build-app.sh` (copy `Sources/ScreenPet/Resources/*` into `Contents/Resources/`), `Sources/ScreenPet/PetController.swift`, `PetController+Reactions.swift`, `PetCoordinator.swift`, `Settings.swift`, `StatusMenu.swift`, `AppDelegate.swift` (font registration at launch, `--demo-speech`), `README.md`, `.gitignore` (add `/Minecraft.ttf`)

**Interfaces:**
- Consumes: everything Task 1 produces.
- Produces: `Settings.speechBubbles: Bool` (default true, key `speechBubbles`, posts `Settings.changedNotification`); `AppResources.url(_ name: String) -> URL?` (looks in `Bundle.main.resourceURL` first, then in `ScreenPet_ScreenPet.bundle` beside the executable; never calls `Bundle.module`, which traps when the bundle is missing); launch argument `--demo-speech <text>` (the default pet says `<text>` 1 s after it loads, bypassing probability and gap but not the 26-character limit, the arbiter or the settings).

- [ ] **Step 1: Derive `bubble.png`.** The source is 1774×887, an upscaled pixel drawing with soft edges and transparent margins. Measure its pixel cell (the outline is one cell thick), sample one color per cell at cell centers, snap every sample to the nearest of: transparent, outline, fill, shadow (take the three colors from the source's dominant values), crop the transparent margin, and write the native-size PNG. Do it with a small Swift script kept in `scripts/derive-bubble.swift` so the result is reproducible. Check: the output has exactly 3 opaque colors plus transparency and, viewed at 8×, matches the source's shape (compare side by side).
- [ ] **Step 2: `BubbleArt`** loads `bubble.png` once and cuts it into left cap, a one-column middle, right cap and the tail (the tail columns are removed from the body's bottom edge and replaced by the plain bottom edge, so the tail can sit at any x). `image(textWidth:tailX:scale:) -> CGImage` composes a bubble wide enough for the text at an integer scale with nearest-neighbor drawing.
- [ ] **Step 3: `BubbleView` / `BubbleWindow`.** Borderless, non-activating, `ignoresMouseEvents = true` always, same level and collection behavior as `PetWindow`, no shadow. The view draws the composed bubble and the visible prefix of the text in the outline color with Pixelify Sans, antialiasing and font smoothing off, baseline snapped to the pixel grid. Pop-in draws the bubble at half size (anchored at the tail tip) with no text. Design direction: it must look like one object with the pet's pixel art — hard edges only, no fades, no blur, no system chrome; the typewriter reveal is the one flourish.
- [ ] **Step 4: Wiring.** `PetController+Speech.swift`: each `update(dt:)` builds a `SpeechObservation`, asks `SpeechTriggers` and `SpeechRules`, claims the coordinator's `SpeechArbiter`, starts a `SpeechSession`, and each tick places the window with `BubbleLayout` from `hitRect` and shows `phase(at:)`; redraw only when the phase or the visible count changes, move only when the frame changes. Close and release on `survives == false`, on session end, in `stop()`, `clearPet()`, and when the pet's window is ordered out. The arbiter is owned by `PetCoordinator` and handed to controllers the way the ticker is.
- [ ] **Step 5: Setting and menu.** "Speech Bubbles" / "Konuşma Balonları" item with a check mark below the size items; toggling off closes a showing bubble on the next tick.
- [ ] **Step 6: Resources.** `Package.swift`, `AppResources`, font registration at launch (log and carry on with the system monospaced font if registration fails — bubbles still work), `scripts/build-app.sh` copy step. Check both ways: `swift run`-style debug binary and an app bundle assembled into a scratch directory find the font and the bubble (the script must not write to `dist/` during verification; if it has no output-directory option, add `OUT_DIR` with the current path as default).
- [ ] **Step 7: Verify.** `swift build` zero warnings; full `swift test`. Then with a temporary home and a pet imported through the debug CLI (`--library` in the temporary home, `Tests/ScreenPetCoreTests/Fixtures/sample-grid8.png`): launch with `--demo-speech "Karnım acıktı…"` and capture the pet's and the bubble's windows (window-only) at pop-in, mid-typing and holding; again in English; with the pet started at the left edge, the right edge and after `--demo-drop` high on the screen; with two pets (one bubble only); with Speech Bubbles off (no bubble window exists). Confirm from the window list that no bubble window exists when nothing is said, and measure idle CPU for one pet over 30 s with bubbles on and no line showing against the same with bubbles off.
- [ ] **Step 8: Docs.** README: a short "Speech bubbles" section (what triggers them, the menu switch) and a credits line for Pixelify Sans with its license. Move the owner's `text-bubble.png` to `docs/prototype/`.

# Presence and Encounters Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Pets follow the time of day and whether the user is at the computer, and two pets that meet stop, face each other and exchange a greeting.

**Architecture:** Every rule is pure and lives in `ScreenPetCore`: the day part from an hour, away/back from seconds since the last input, what the engine does when the user is away or when a pet is asked to greet, which pair meets, and which lines are said. The app only samples the clock and the system idle time once a second, feeds the engines, and lets the coordinator run one encounter at a time through the existing speech arbiter.

**Tech Stack:** Swift 5.10, macOS 14+, AppKit, CoreGraphics (`CGEventSource.secondsSinceLastEventType`), XCTest. No third-party dependencies.

**Spec:** `docs/superpowers/specs/2026-12-07-presence-and-encounters-design.md` (Turkish; binding)

## Global Constraints

- `swift build` with zero warnings; full `swift test` green (489 tests before this plan).
- Rules in Core, test-first; the app target has no tests, so anything decidable without AppKit goes in Core.
- Files 200–400 lines, 800 maximum (`BehaviorEngine.swift` is at 405: new engine behavior goes into extensions in new files); functions under 50 lines; English identifiers and comments.
- Turkish copy says "pet", never "hayvan". Every line: at most 26 characters, one line, only characters in the bundled font (`Sources/ScreenPet/Resources/PixelifySans.ttf`).
- Exact values: day parts morning 06:00–11:00, day 11:00–18:00, evening 18:00–23:00, night 23:00–06:00; lunch lines 12:00–14:00; night nap weight 45 (else 15), night nap cooldown 60 s (else 120), night sleep step 60–180 s (else 20–60); away after 300 s without input, back when under 5 s; encounter gap under 24 pt between opaque areas, per-pet cooldown 60 s, per-pair cooldown 180 s, whole encounter at most 8 s of standing (raised from 4 s: two real bubbles do not fit in 4 s), wait for the floor at most 2 s.
- `facing` never changes while a pet moves (issue #40): an encounter brakes the pet first and turns it only once it stands. The two-hour simulation tests in `BehaviorTransitionTests` must still pass unchanged.
- No new permission prompt, no event taps or monitors, no new timer: presence and the clock are sampled once a second from the pets' shared tick (or one coordinator-owned 1 Hz source that exists only while pets are shown).
- A sleeping pet does not move its window. No per-tick allocation growth with five pets.
- Verification never injects mouse or keyboard events, never changes system settings, never touches the real pet library, `/Applications`, `~/.claude`, `dist/` or writes preferences (`CFFIXED_USER_HOME` does not isolate UserDefaults: pass settings through launch arguments only, and do not open the import window). The owner's running ScreenPet is left alone. Captures are window-only and stay outside the repo.
- Implementers do not commit.

## Review Focus

1. A user working with the keyboard only, or watching a video, for more than 300 s — input from any device counts; a film with no input does put the pets to sleep (accepted), but one key press brings them back. Test: `PresenceRules` transitions, including hysteresis (299 s → not away; 300 s → away; 6 s while away → still away; 4 s → back).
2. Midnight and day-part edges — Test: hours 5, 6, 10, 11, 17, 18, 22, 23, 0 map to the right part; a line pool for a part never contains another part's lines; "Günaydın"/"Morning" lines appear only in the morning pool.
3. Pets that never get anywhere — Test: a 2-hour simulation of two pets in a 600 pt range with encounters enabled: each pet still moves at least 30% of the awake time, no pair greets twice within 180 s, no pet greets twice within 60 s, and `facing` never changes on a tick after the pet moved.
4. An encounter interrupted — Test: `place`, `drop` or petting during the brake, the hold or the reply ends it cleanly for both sides (the partner resumes within one tick; no stale hold).
5. Away during a reaction and back during the stretch — Test: away while falling or petted waits for the reaction to end; back while still stretching into sleep, or one tick after falling asleep, wakes cleanly; coming back from away sleep starts the nap cooldown (changed after Task 3: pets napped right after welcoming); a pet with only `walk` imported stands (held first frame) while away and never moves its `x`.

---

### Task 1: Engine — day part, away sleep, encounter hold

**Files:**
- Create: `Sources/ScreenPetCore/DayPart.swift`, `Sources/ScreenPetCore/PresenceRules.swift`, `Sources/ScreenPetCore/BehaviorEngine+Presence.swift`, `Sources/ScreenPetCore/BehaviorEngine+Encounter.swift`
- Modify: `Sources/ScreenPetCore/BehaviorEngine.swift`, `BehaviorSnapshot.swift`, `Routine.swift`
- Test: `Tests/ScreenPetCoreTests/DayPartTests.swift`, `PresenceRulesTests.swift`, `BehaviorPresenceTests.swift`, `BehaviorEncounterTests.swift`

**Interfaces:**
- Consumes: `BehaviorEngine`, `Routine`, `RoutineStep`, `SpeedRamp`, `BehaviorSnapshot`, `BehaviorMode`.
- Produces:

```swift
public enum DayPart: String, CaseIterable, Sendable {
    case morning, day, evening, night
    public init(hour: Int)                       // hour 0...23; out-of-range values wrap
    public static func isLunch(hour: Int) -> Bool // 12 and 13
}

/// Away/back with hysteresis. `idleSeconds`: time since the last input from any device.
public struct PresenceRules: Equatable, Sendable {
    public static let awayAfter: TimeInterval = 300
    public static let backBelow: TimeInterval = 5
    public private(set) var isAway: Bool
    public init()
    public enum Change: Equatable, Sendable { case none, wentAway, cameBack }
    public mutating func update(idleSeconds: TimeInterval) -> Change   // non-finite or negative input: no change
}

public extension BehaviorEngine {
    /// Night changes nap weight, nap cooldown and sleep length; applies from the next routine pick.
    mutating func setDayPart(_ part: DayPart)
    /// Away: after the current step (and any reaction) the pet goes to sleep and stays asleep.
    /// Back: it wakes (stretch if imported), pauses 1–2 s, resumes routines.
    mutating func setUserAway(_ away: Bool)
    /// Asks the pet to greet: brake to a stop, then stand facing `facing` until `endEncounter()` or `maxHold`.
    /// Returns false (and changes nothing) unless `canEncounter`.
    mutating func beginEncounter(facing: Facing, maxHold: TimeInterval) -> Bool
    /// Ends the hold: pause 1–2 s, then a new routine whose first moving step heads `leave` when there is room.
    mutating func endEncounter(leave: Facing)
    /// Routine mode, user not away, standing idle or walking/running, not already in an encounter.
    var canEncounter: Bool { get }
}

// BehaviorSnapshot gains:
public var isAwaySleeping: Bool      // asleep (or holding its fallback pose) because the user is away
public var encounter: EncounterPhase? // nil outside an encounter
public enum EncounterPhase: Equatable, Sendable { case braking, facing }
```

- [ ] **Step 1:** `DayPartTests`, `PresenceRulesTests` (Review Focus 1 and 2 hour table). Run: FAIL. Implement `DayPart.swift`, `PresenceRules.swift`. Run: PASS.
- [ ] **Step 2:** `BehaviorPresenceTests`: night values (nap weight 45 measured over many picks with all actions imported; cooldown 60; sleep step within 60–180 before whole-cycle rounding); away sleep sequence with and without stretch/sleep/sit sprites; Review Focus 5; `x` constant while away-sleeping; back sequence; `isAwaySleeping` reported; speech-relevant fields (`mode`, `action`) are `.routine`/`.sleep` so existing `SpeechTriggers` still see `fellAsleep` and `woke`. Run: FAIL.
- [ ] **Step 3:** Implement `BehaviorEngine+Presence.swift`. Run: PASS; the existing engine tests unchanged.
- [ ] **Step 4:** `BehaviorEncounterTests`: `canEncounter` table; a walking pet brakes with the ramp's deceleration (never an instant stop from full speed), keeps `facing` until it stands, then faces as asked; a standing pet turns at once; `maxHold` ends it without `endEncounter`; after `endEncounter(leave:)` the first moving step heads `leave` unless the edge is within 160 pt that way; Review Focus 4; `beginEncounter` refused while away, sleeping, sitting, stretching, falling, petted. Run: FAIL.
- [ ] **Step 5:** Implement `BehaviorEngine+Encounter.swift`. Run the full suite: PASS, zero warnings.

### Task 2: Lines and encounter rules

**Files:**
- Create: `Sources/ScreenPetCore/EncounterRules.swift`, `Sources/ScreenPetCore/SpeechLines+DayPart.swift`, `Sources/ScreenPetCore/SpeechLines+Greeting.swift`
- Modify: `Sources/ScreenPetCore/SpeechEvent.swift`, `SpeechLines.swift`, `SpeechRules.swift`
- Test: `Tests/ScreenPetCoreTests/EncounterRulesTests.swift`, `SpeechDayPartTests.swift`, `SpeechGreetingTests.swift`; update `SpeechLinesTests.swift`, `SpeechRulesTests.swift`

**Interfaces:**
- Consumes: Task 1's `DayPart`, `canEncounter`; existing `SpeechEvent`, `SpeechRules`, `SpeechArbiter`, `SpeechLines`.
- Produces:

```swift
// SpeechEvent gains: case welcomedBack, greeting, greetingReply
//   probability 1.0; ignore the per-pet gap; never take the floor from another pet (not `isInteractive`).
public extension SpeechEvent { var ignoresGap: Bool { get } }   // interactive events + the three new ones

public extension SpeechLines {
    /// Lines for `event` at `hour` (0...23): woke and ambient depend on the day part and lunch;
    /// welcomedBack uses morning lines when `isFirstReturnToday` and the part is morning.
    static func lines(for event: SpeechEvent, language: String, hour: Int, isFirstReturnToday: Bool) -> [String]
    /// Greeting or reply naming `otherName` when the named line fits `maxLength` and `canDraw(name)`; else unnamed.
    static func greetingLines(reply: Bool, otherName: String?, language: String,
                              canDraw: (String) -> Bool) -> [String]
}

public extension SpeechRules {
    /// As `line(for:now:language:)` with the time of day; greeting events take their pool from `greetingLines`.
    mutating func line(for event: SpeechEvent, now: TimeInterval, language: String, hour: Int,
                       isFirstReturnToday: Bool, pool: [String]?) -> String?
}

public struct EncounterCandidate: Equatable, Sendable {
    public var id: String
    public var opaqueMinX: Double
    public var opaqueMaxX: Double
    public var canEncounter: Bool      // engine.canEncounter && shown && not dragging
    public init(id: String, opaqueMinX: Double, opaqueMaxX: Double, canEncounter: Bool)
}

public struct EncounterRules: Sendable {
    public static let maxGap: Double = 24
    public static let petCooldown: TimeInterval = 60
    public static let pairCooldown: TimeInterval = 180
    public init()
    /// The closest eligible pair, left pet first, or nil. Does not record anything.
    public func pair(among pets: [EncounterCandidate], now: TimeInterval, isUserAway: Bool) -> (left: String, right: String)?
    /// Records that `a` and `b` greeted at `now`.
    public mutating func record(_ a: String, _ b: String, now: TimeInterval)
    /// Forgets pets that no longer exist.
    public mutating func keep(only ids: Set<String>)
}
```

- [ ] **Step 1:** `EncounterRulesTests` (gap exactly 24 → no; 23.9 → yes; overlapping pets → no (changed after Task 3: overlapping pets looked turned away); cooldowns per pet and per pair, order-independent; closest pair wins among three; away → nil; `keep(only:)`). Run: FAIL. Implement. Run: PASS.
- [ ] **Step 2:** `SpeechDayPartTests` (Review Focus 2 pools; counts: at least 4 part-specific ambient lines per part per language, at least 2 lunch lines; morning-only greetings; general woke lines contain no morning greeting) and `SpeechGreetingTests` (at least 6 greetings and 6 replies per language; a named line appears when it fits and the name is drawable; a 20-character name or an undrawable name yields only unnamed lines; every produced line within 26 characters). Extend `SpeechLinesTests` so the font and length checks cover every pool at every hour and the named variants with a sample name. Run: FAIL.
- [ ] **Step 3:** Write the lines and implement. Voice as in the existing pools: the pet's own, warm, short, a little cheeky, natural Turkish. Run: PASS.
- [ ] **Step 4:** `SpeechRulesTests`: the three new events always speak, ignore the gap, start the gap for others, do not repeat a line consecutively; the old `line(for:now:language:)` keeps working (it forwards with the current hour unknown → general pools). Run the full suite: PASS, zero warnings.

### Task 3: App wiring and docs

**Files:**
- Create: `Sources/ScreenPet/PresenceMonitor.swift`, `Sources/ScreenPet/PetCoordinator+Encounters.swift`
- Modify: `Sources/ScreenPet/PetCoordinator.swift`, `PetController.swift`, `PetController+Speech.swift`, `PetController+Reactions.swift` (demo arguments), `AppDelegate.swift`, `README.md`

**Interfaces:**
- Consumes: everything Tasks 1 and 2 produce.
- Produces: launch arguments `--demo-away <seconds>` (the user counts as away from that many seconds after launch until `--demo-back <seconds>` after launch, default never back), `--demo-hour <0-23>` (fixed hour), `--demo-meet` (two pets spawn 300 pt apart facing each other).

- [ ] **Step 1: `PresenceMonitor`** samples once a second: `CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: <any input>)` (use the "any input event" constant; confirm it needs no permission and returns a sensible value in a background app) and the local hour; feeds `PresenceRules`; reports changes to the coordinator. No timer of its own while no pet is shown.
- [ ] **Step 2:** The coordinator pushes day part and away/back into every controller's engine; on back it picks one shown pet to say `welcomedBack` (tracks "first return today" by local calendar day).
- [ ] **Step 3: Encounters.** Each tick, after all controllers stepped: build `EncounterCandidate`s from the controllers' opaque rects, ask `EncounterRules.pair`, and run one encounter as a small state machine in `PetCoordinator+Encounters.swift`: both `beginEncounter` (facing each other), wait until both are in `.facing` (or 1 s), left pet says `greeting`, then right pet says `greetingReply`, then both `endEncounter(leave:)` away from each other and `record`. A refused floor waits up to 2 s, then the bubble is skipped; the whole thing ends within the engine's `maxHold` of 4 s. It ends at once if either controller stops, hides, is dragged or petted.
- [ ] **Step 4: Speech.** `PetController+Speech` passes the hour and first-return flag; greeting lines get the other pet's name and a `canDraw` backed by the bundled font's character set.
- [ ] **Step 5: Verify.** `swift build` zero warnings; full `swift test`. With a temporary library created through the debug CLI (two pets from the test fixture) and settings passed only as launch arguments: `--demo-meet` → window-only captures of both pets standing face to face with the greeting, then the reply; `--demo-away 3 --demo-back 12` → captures of the pets asleep and their windows' frames unchanged across 5 s (from the window list), then awake with the welcome line; `--demo-hour 8` and `--demo-hour 15` with `--demo-away`/`--demo-back` → morning vs general welcome. Measure idle CPU for two pets over 30 s against the build before this plan (release build), and with the pets away-sleeping.
- [ ] **Step 6: Docs.** README: short sections for time of day, away/back and greetings.

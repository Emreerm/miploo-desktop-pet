# Mac App Store Edition Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task.

**Goal:** Build a second, sandboxed edition of Miploo for the Mac App Store from the same code, plus the signed-package script and the store texts; the direct edition stays byte-for-byte equivalent in content.

**Architecture:** The sandbox is a signing entitlement, not a code path: `scripts/build-app.sh` gains an edition switch that changes what goes into the bundle and how it is signed. A new script wraps the store build into a signed `.pkg`. Store texts live under `docs/app-store/`.

**Tech Stack:** Bash (`set -euo pipefail`, as the existing scripts), `codesign`, `productbuild`, `plutil`/`PlistBuddy`; Swift 5.10 package unchanged unless a sandbox defect is found.

**Spec:** `docs/superpowers/specs/2026-12-08-app-store-edition-design.md` (Turkish, binding)

## Global Constraints

- `swift build` with zero warnings; full `swift test` green (685 tests at the start).
- With `EDITION` unset, `scripts/build-app.sh` produces a bundle with the same file list, the same Info.plist keys and values and the same signing as before; `scripts/release.sh` is not changed in behavior.
- The store bundle contains exactly one executable, `Contents/MacOS/ScreenPet`; no `screenpet-cli`.
- Exact values: entitlements `com.apple.security.app-sandbox = true`, `com.apple.security.files.user-selected.read-only = true` and nothing else; `ITSAppUsesNonExemptEncryption = false`; `BUILD` is a positive integer, default `1`, written to `CFBundleVersion` in the store edition only; `PROFILE` is copied to `Contents/embedded.provisionprofile`; package name `dist/Miploo-<version>.pkg`; bundle id stays `com.emreerim.ScreenPet` unless `BUNDLE_ID` is set.
- No certificate, provisioning profile, password or `.env` enters the repo. No script uploads anything.
- Visible name is Miploo; internal identifiers stay ScreenPet.
- Verification never writes to the owner's real container (`~/Library/Containers/com.emreerim.ScreenPet`), real pet folder, `~/Library/Preferences`, `/Applications`, `~/.claude` or the repo's `dist/`; never uses the real Trash; never injects input; never toggles Launch at Login; leaves the owner's running app alone. Store-edition launches use `BUNDLE_ID=com.emreerim.ScreenPet.storecheck` and `OUT_DIR` in a temporary directory; window-only captures, kept outside the repo.
- Implementers do not commit, push, run `scripts/release.sh`, or delete anything outside their own temporary directories.

## Review Focus

1. A store build signed ad-hoc (no identity) still carries the entitlements, so a local check really runs sandboxed.
2. `SIGN_IDENTITY` of the wrong kind (Developer ID for the store, Apple Distribution for `release.sh`) is refused with a clear message, before building.
3. `BUILD=0`, `BUILD=1.2`, an unreadable `PROFILE` path, an unknown `EDITION` value: refused before building.
4. An older `dist/Miploo.app` of the other edition is replaced, never mixed (no leftover `screenpet-cli` in a store bundle).
5. A store listing field over Apple's length limit (subtitle 30, keywords 100, promotional text 170, name 30) in either language.

---

### Task 1: Store edition build, package script, privacy manifest

**Files:**
- Modify: `scripts/build-app.sh`
- Create: `scripts/Miploo-store.entitlements`, `scripts/store-package.sh`, `Sources/ScreenPet/Resources/PrivacyInfo.xcprivacy`
- Modify only if a sandbox defect is found: files under `Sources/`

**Interfaces — Produces:**

```
EDITION=direct|store  VERSION=1.2.3  BUILD=<int>  SIGN_IDENTITY=…  PROFILE=<path>  BUNDLE_ID=…  OUT_DIR=…  scripts/build-app.sh
SIGN_IDENTITY="Apple Distribution: …" INSTALLER_IDENTITY="3rd Party Mac Developer Installer: …" PROFILE=<path> [BUILD=n] scripts/store-package.sh <version>
```

**Requirements:**
- `build-app.sh`: validate `EDITION`, `BUILD`, `PROFILE`, identity kind before building. `store`: only `ScreenPet` copied; Info.plist gets `ITSAppUsesNonExemptEncryption` and `CFBundleVersion = BUILD`; `BUNDLE_ID` override applies to either edition; signing passes `--entitlements scripts/Miploo-store.entitlements` (ad-hoc included; with an identity also `--options runtime --timestamp`); identity, when given, must start with `Apple Distribution` or `3rd Party Mac Developer Application`. `direct`: unchanged; a store-kind identity is refused.
- `PrivacyInfo.xcprivacy`: `NSPrivacyTracking` false, no tracking domains, no collected data types, accessed API types for UserDefaults (`CA92.1`) and file timestamp (`C617.1`). It ships in both editions (it is a resource); say so in the report, since it changes the direct bundle's file list by one file — this is the one allowed difference.
- `store-package.sh`: same style and checks as `release.sh` (version format, identities present and of the right kind, profile readable, clean tree check as `release.sh` does it); builds into `dist/`; `productbuild --component dist/Miploo.app /Applications --sign "$INSTALLER_IDENTITY" dist/Miploo-<version>.pkg`; verifies with `pkgutil --check-signature`; prints the next manual step (upload with Transporter). Never uploads.
- Verification (report evidence for each): file list and Info.plist of a direct build before and after the change (diff); store build ad-hoc with `BUNDLE_ID=com.emreerim.ScreenPet.storecheck` in a temp `OUT_DIR`: `ls Contents/MacOS`, `codesign -d --entitlements -`, launch with `--demo-tour`, one window-only capture of the sample pet, the container path it created; each refusal in Review Focus 2–4 shown with its message. `store-package.sh` cannot be run without certificates: show its refusals only. List what could not be exercised (file panel, drag and drop, Trash, Launch at Login). Report the container folder created so the owner can delete it.

- [ ] **Step 1:** Record the direct build's file list and Info.plist (baseline).
- [ ] **Step 2:** Entitlements, privacy manifest, edition switch; refusals.
- [ ] **Step 3:** `store-package.sh`.
- [ ] **Step 4:** Verification above; `swift build`, `swift test`.

### Task 2: Store texts and README

**Files:**
- Create: `docs/app-store/listing.md`, `docs/app-store/privacy.md`, `docs/app-store/review-notes.md`, `docs/app-store/checklist.md`
- Modify: `README.md`

**Interfaces — Consumes:** Task 1's commands (named in the checklist and README).

**Requirements:**
- `listing.md`, English and Turkish for each field, with the character count written next to every limited field: name (≤30) "Miploo"; subtitle (≤30); promotional text (≤170); description; keywords (≤100, comma separated, no spaces after commas, no "ChatGPT", no competitor or Apple names); category Entertainment; age rating answers (all "none"); support URL = the repository's issues page; marketing URL = the repository; copyright as in Info.plist. "ChatGPT" appears only in the description, as a third-party product the user brings their own image from; no claim of affiliation. Every claim must be true of the store edition (no CLI, no skill, no network, no account). Tone and wording consistent with README and the banner tagline "Little pixels. Real company."
- `privacy.md`: plain policy in English and Turkish: no data collected, no network requests, pets and settings stay on the Mac, how to delete them, contact = the repository's issues page. No personal email address.
- `review-notes.md` (English): menu bar app with no Dock icon; where the paw is; what happens at first launch (sample pet and tour); how to try petting, lifting, importing (the sample sheet is not needed: the sample pet is bundled); how to quit; no login needed; why `files.user-selected.read-only` is requested.
- `checklist.md` (Turkish): the owner's steps in order: Developer Program membership, register the bundle id, create the two certificates, provisioning profile, App Store Connect record and name, paste the listing fields, privacy answers ("Data Not Collected"), host the privacy policy, run `store-package.sh`, upload with Transporter, screenshots (sizes 1280×800, 1440×900, 2560×1600, 2880×1800; a separate job), submit. Mark what must be tested by hand in the sandboxed build first.
- README: a short "Mac App Store edition" section: what differs (no command-line tool, no Claude Code skill, pets live in the app's container), do not install both editions at once, how to build it locally.

- [ ] **Step 1:** Write the four documents; count limited fields with a script, not by eye.
- [ ] **Step 2:** README section; check links and that no claim contradicts the spec.

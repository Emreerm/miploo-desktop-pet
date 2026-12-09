# Building and releasing

For the Windows edition see [`windows/README.md`](../windows/README.md) and [`windows/packaging/README.md`](../windows/packaging/README.md).

## Building the Mac app

Requires macOS 14 or later and Xcode (or the Swift toolchain) with Swift 5.10 or later.

```sh
swift build                   # debug build
swift test                    # run the tests
scripts/build-app.sh          # universal dist/Miploo.app, ad-hoc signed
open dist/Miploo.app
```

The sample pet is `Sources/ScreenPet/Resources/sample-pet.webp`, made from `Tests/ScreenPetCoreTests/Fixtures/sample-grid8.png` by `scripts/derive-sample-pet.sh` (needs `cwebp`); the app imports it on first launch like any one-image sheet.

`scripts/build-app.sh` builds for arm64 and x86_64, assembles the app bundle, generates the icon from `assets/app-logo.png` and signs the result. Set `VERSION` to change the version (default `0.1.0`) and `SIGN_IDENTITY` to sign with a real identity and the hardened runtime.

## Mac App Store edition

A Mac App Store edition of Miploo is built from the same code. The app itself is meant to work the same way (first-launch tour, *Copy Prompt*, the import window, every pet behavior, both languages, *Launch at Login*), with these differences:

- **No command-line tool.** The bundle has no `screenpet-cli`, so the [command line](command-line.md) does not apply.
- **Pets live in the app's container.** The store edition runs in the App Sandbox, so its pets and settings are in `~/Library/Containers/com.emreerim.ScreenPet` instead of `~/Library/Application Support/ScreenPet`. The two editions do not see each other's pets.

**Install only one edition.** Both editions have the same bundle identifier and only one copy runs at a time; with both installed, *Launch at Login* and Finder may open the wrong one, and your pets seem to vanish when the other edition opens. To switch, quit the one you have (paw menu, *Quit*), turn off *Launch at Login* in it first if you use it, and move it to the Trash before installing the other.

To build the store edition locally, ad-hoc signed but sandboxed:

```sh
EDITION=store scripts/build-app.sh   # dist/Miploo.app without screenpet-cli, sandbox entitlements
```

Add `BUNDLE_ID=com.emreerim.ScreenPet.storecheck OUT_DIR=<folder>` to try it without touching the real container. The signed package for App Store Connect comes from `scripts/store-package.sh <version>` (needs `SIGN_IDENTITY`, `INSTALLER_IDENTITY` and `PROFILE`; it never uploads). The listing texts, privacy policy, review notes and the submission checklist are in [`docs/app-store/`](app-store/).

## Releasing

For the project owner. Releases need a **Developer ID Application** certificate; an Apple Development certificate is not enough for notarization.

1. Create a Developer ID Application certificate in your Apple Developer account and install it. Check that it is listed:
   ```sh
   security find-identity -v -p codesigning
   ```
2. Store notary credentials in the keychain once:
   ```sh
   xcrun notarytool store-credentials screenpet-notary
   ```
3. Build, notarize and publish:
   ```sh
   SIGN_IDENTITY="Developer ID Application: …" NOTARY_PROFILE=screenpet-notary scripts/release.sh 0.1.0
   ```

The script signs, notarizes and staples the app, then creates the GitHub release `v0.1.0` with `Miploo.zip` attached. It needs an authenticated `gh` CLI.

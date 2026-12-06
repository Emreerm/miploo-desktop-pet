<p align="center">
  <img src="assets/app-logo.png" alt="Screen Pet app icon" width="160">
</p>

<h1 align="center">Screen Pet</h1>

<p align="center">
  Your own pet, in pixel art, walking along the bottom of your Mac's screen.<br>
  A small menu bar app for macOS 14 and later.
</p>

<p align="center">
  <a href="https://github.com/Emreerm/screen-pet-skill/releases/latest">Download</a> ·
  <a href="#how-it-works">How it works</a> ·
  <a href="#command-line">Command line</a> ·
  <a href="#building-from-source">Build from source</a>
</p>

<p align="center">
  <img src="assets/walk.gif" alt="A pixel art cream tabby cat walking to the right, made from a ChatGPT sprite sheet" width="257">
</p>

---

## How it works

1. **Copy the prompt.** Open the paw icon in the menu bar and choose *Copy Prompt > Walk*.
2. **Generate the sprite sheet in ChatGPT.** Start a new ChatGPT chat, attach a photo of your pet and paste the prompt. ChatGPT draws a pixel art sprite sheet: one row of frames on a magenta background.
3. **Import it.** Save the image and choose *Import Sprite Sheet…*. Screen Pet removes the background, cuts the sheet into frames and starts animating your pet.

Screen Pet is free and needs no API key or account. The app makes no network requests. Your photo only goes where you send it yourself, in your own ChatGPT chat; the app only ever sees the finished sprite sheet.

## Install

Download `ScreenPet.zip` from the [latest release](https://github.com/Emreerm/screen-pet-skill/releases/latest), unzip it and move **ScreenPet.app** to `/Applications`. Release builds are signed with a Developer ID and notarized by Apple. If no release is listed yet, [build from source](#building-from-source).

Screen Pet has no Dock icon. Everything lives in the paw menu:

| Menu item | What it does |
| --- | --- |
| Import Sprite Sheet… | Opens the import window |
| Copy Prompt | Copies the ChatGPT prompt for an action. Hold Option for the full prompt |
| Pet Size | Small, Medium or Large |
| Hide Pet / Show Pet | Hides the pet without quitting |
| Launch at Login | Starts Screen Pet when you log in |

You can drag the pet with the mouse. The interface is in English and Turkish, following your system language.

## Actions

Your pet can have six actions. **Only Walk is required**; the pet appears as soon as Walk is imported. Every other action is optional, and the pet uses it once you import it.

| Action | Frames | Loops |
| --- | --- | --- |
| Walk | 8 | yes |
| Idle | 6 | yes |
| Sit | 6 | yes |
| Run | 8 | yes |
| Stretch | 8 | no |
| Sleep | 6 | yes |

For the first sheet, *Copy Prompt* copies the full prompt to send with the photo. After that it copies a short follow-up meant for the same ChatGPT chat, so the character stays consistent. Hold Option to copy the full prompt again.

## Importing a sprite sheet

The import window walks through three steps:

<p align="center">
  <img src="assets/import-window.png" alt="The Import Sprite Sheet window with a walk sheet loaded: the magenta sheet, its eight cut-out frames, and the size preview" width="560">
</p>

1. **Sprite sheet.** Drop the PNG on the window or choose it. Pick the action it belongs to.
2. **Check the frames.** Screen Pet shows the frames it found next to the count it expected. Click a frame to leave it out of the animation. If frames merged or broke apart, set the frame count and the sheet is cut into equal cells instead. At least two frames must stay in.
3. **Match the size.** Walk sets the pet's size. Other actions are drawn over a faded walk frame, with a suggested scale you can adjust, so the pet keeps the same size in every action.

Importing an action again replaces it.

## Command line

The app bundle includes `screenpet-cli`, which works on the same pet folder (`~/Library/Application Support/ScreenPet/pet`). A running app picks up changes immediately.

```sh
CLI=/Applications/ScreenPet.app/Contents/MacOS/screenpet-cli

$CLI prompt walk                       # print the full prompt for an action
$CLI prompt run --follow-up            # print the short follow-up prompt
$CLI import sheet.png --action walk    # import a sprite sheet
$CLI import sheet.png --action run --frames 8 --exclude 3 --scale 1.1 --preview check.png
$CLI exclude --action run --frames 2,7 # change which frames are left out (1-based)
$CLI status                            # print imported actions as JSON
$CLI remove --action sleep             # delete an action
```

`import` prints one JSON line with the frames found and the scale used. `--frames` sets the expected count, `--exclude` leaves frames out, `--scale` overrides the suggested scale (not allowed for `walk`, which is always 1.0; change the overall size with Pet Size in the menu) and `--preview` writes a contact sheet of the frames. Every command accepts `--root <dir>` to use another pet folder.

## Claude Code skill

If you use [Claude Code](https://claude.com/claude-code), the `screen-pet` skill takes you from a photo of your pet to a running desktop pet. Ask something like "turn my cat into a desktop pet" and Claude installs Screen Pet if it is missing (after asking you), gives you the ChatGPT prompt to paste next to your photo, imports the sprite sheet you bring back, looks at every frame for missing limbs, smears or merged frames, offers to leave the bad ones out, and launches the app. Walk comes first; the other actions follow one at a time in the same ChatGPT chat. You do the ChatGPT step yourself: the skill never uploads your photo and never asks for an API key.

Install it by copying the skill folder into your Claude Code skills folder:

```sh
git clone https://github.com/Emreerm/screen-pet-skill.git
mkdir -p ~/.claude/skills && cp -R screen-pet-skill/skill/screen-pet ~/.claude/skills/
```

Or download the repository and copy the `skill/screen-pet` folder to `~/.claude/skills/` by hand. Start a new Claude Code session to pick it up.

## Building from source

Requires macOS 14 or later and Xcode (or the Swift toolchain) with Swift 5.10 or later.

```sh
swift build                   # debug build
swift test                    # run the tests
scripts/build-app.sh          # universal dist/ScreenPet.app, ad-hoc signed
open dist/ScreenPet.app
```

`scripts/build-app.sh` builds for arm64 and x86_64, assembles the app bundle, generates the icon from `assets/app-logo.png` and signs the result. Set `VERSION` to change the version (default `0.1.0`) and `SIGN_IDENTITY` to sign with a real identity and the hardened runtime.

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

The script signs, notarizes and staples the app, then creates the GitHub release `v0.1.0` with `ScreenPet.zip` attached. It needs an authenticated `gh` CLI.

## License

License: TBD by the project owner.

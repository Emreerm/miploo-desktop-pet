<p align="center">
  <img src="assets/readme-banner.png" alt="Miploo for macOS: pixel desktop pets. Little pixels. Real company. Beside the text, the app icon: a pixel art ginger kitten resting its paws on a purple menu bar." width="800">
</p>

<h1 align="center">Miploo</h1>

<p align="center">
  <b>Pixel desktop pets for macOS. Little pixels. Real company.</b><br>
  Your own pet, in pixel art, walking along the bottom of your Mac's screen.<br>
  A small menu bar app for macOS 14 and later.
</p>

<p align="center">
  <a href="https://github.com/Emreerm/screen-pet-skill/releases/latest">Download</a> ·
  <a href="#how-it-works">How it works</a> ·
  <a href="#several-pets">Several pets</a> ·
  <a href="#command-line">Command line</a> ·
  <a href="#building-from-source">Build from source</a>
</p>

<p align="center">
  <img src="assets/walk.gif" alt="A pixel art cream tabby cat walking to the right, made from a ChatGPT sprite sheet" width="257">
</p>

---

## How it works

1. **Copy the prompt.** Open the paw icon in the menu bar and choose *Copy Prompt > All Actions (One Image)*.
2. **Generate one image in ChatGPT.** Start a new ChatGPT chat, attach a photo of your pet and paste the prompt. ChatGPT draws a pixel art sprite sheet on a magenta background: eight rows, one per action, six frames each. Download it at full size.
3. **Import it.** Choose *Import Sprite Sheet…* and drop the image on the window. Miploo finds the eight rows, removes the background, cuts every row into frames and lets you check them before saving.

One image covers every action, so a single ChatGPT generation is enough (the free plan has a daily image limit). If one action comes out damaged, you can redo just that action with its own prompt in the same chat; see [Fixing one action](#fixing-one-action).

Miploo is free and needs no API key or account. The app makes no network requests. Your photo only goes where you send it yourself, in your own ChatGPT chat; the app only ever sees the finished sprite sheet.

## First launch

The first time Miploo opens with no pets, a sample pet called **Boncuk**, a curly poodle, lands at the bottom of the screen and gives a short tour in its speech bubbles: it asks you to pet it, lift it and drop it, then points at the paw in the menu bar, where a small card explains the three steps to make your own pet, with *Copy Prompt* and *Import…* buttons. If you do nothing, each step moves on by itself after at most 20 seconds and the card closes after two minutes; *Done* on the card or *Skip Tour* at the top of the paw menu ends the tour at once. With *Speech Bubbles* off, *Show Tour* opens only the card. The tour starts by itself only once, and only with an empty library; *Show Tour* in the paw menu runs it again with the first pet on screen.

Boncuk is an ordinary pet: rename or delete it in the import window and hide it from the paw menu, like any other. Once deleted it does not come back.

## Install

Download `Miploo.zip` from the [latest release](https://github.com/Emreerm/screen-pet-skill/releases/latest), unzip it and move **Miploo.app** to `/Applications`. Release builds are signed with a Developer ID and notarized by Apple. If no release is listed yet, [build from source](#building-from-source).

Miploo was called Screen Pet before. The command-line tool `screenpet-cli`, the pet folder `~/Library/Application Support/ScreenPet` and the repository `screen-pet-skill` keep their old names, so your existing pets and settings keep working.

**Updating from Screen Pet:** quit Screen Pet (paw menu, *Quit*), move `ScreenPet.app` to the Trash (a copy moved to another folder stays registered and can still open at login), put `Miploo.app` in `/Applications` and open it; your pets and settings carry over. If you used *Launch at Login*, turn it off and on again once in Miploo's paw menu, so that the login item opens Miploo and not the old app. If the item is greyed out or Screen Pet still opens at login, remove Screen Pet under *System Settings > General > Login Items & Extensions*, then turn *Launch at Login* on in Miploo.

Miploo has no Dock icon. Everything lives in the paw menu:

| Menu item | What it does |
| --- | --- |
| Import Sprite Sheet… | Opens the import window |
| Copy Prompt | *All Actions (One Image)* copies the one-image prompt; below it, one prompt per action. Hold Option for an action's full prompt |
| Pet Size | Small, Medium or Large, for every pet |
| Speech Bubbles | Lets pets say a short line now and then (on by default; see [Speech bubbles](#speech-bubbles)) |
| Language / Dil | System, Türkçe or English; the change applies at once to the menu, the import window and the next speech bubble |
| Pets | With two or more pets (or a pet you hid), one item per pet: click a name to hide or show that pet. A check mark means the pet is not hidden on its own; while *Hide All Pets* is on, no pet is on screen, whatever the check marks show |
| Hide Pet / Show Pet | Hides the pet without quitting. With two or more pets it reads *Hide All Pets* / *Show All Pets* |
| Launch at Login | Starts Miploo when you log in |
| Show Tour | Runs the [first-launch tour](#first-launch) again. While it runs, *Skip Tour* at the top of the menu ends it |

The interface is in English and Turkish. It follows your system language until you pick one under *Language / Dil*; the ChatGPT prompts stay in English.

## Actions

Your pet can have eight actions, in this row order on the one-image sheet. **Only Walk is required**; the pet appears as soon as Walk is imported. Every other action is optional, and the pet uses it once you import it.

| Action | When the pet uses it | Loops |
| --- | --- | --- |
| Walk | Strolling along the bottom of the screen | yes |
| Run | Short sprints | yes |
| Idle | Standing and looking around, and between other actions | yes |
| Sit | Resting | yes |
| Stretch | Before and after a nap | no |
| Sleep | Napping | yes |
| Fall | Falling after you drop it | yes |
| Petted | While your mouse rests on it | yes |

## What your pet does

- **Routines.** Instead of picking one random action after another, the pet plays short routines: a stroll (walk, then a pause), looking around, a rest (sitting down, then standing up), a nap (stretch, sleep, stretch again) and a sprint (run, slow to a walk, then a pause). A routine is only chosen when its main action is imported (a nap needs Sleep, a sprint needs Run), so a pet with only Walk just strolls, pausing on its first walk frame. When there is a choice, the same routine doesn't play twice in a row, and after a nap (or after waking up when you come back) the next one waits at least two minutes, one minute at night.
- **Falling.** Drag the pet up and let go: it falls back down to the bottom of the screen. Without a Fall animation it falls in its Idle (or Walk) pose.
- **Petting.** Rest the mouse on the pet for a moment, without clicking, and it stops to be petted until shortly after you move away. Passing over it does not count, and neither does the pet walking under a mouse you left still; a sleeping pet is not woken. You can still click and drag it while it is being petted. Without a Petted animation it stops in its Sit (or Idle) animation instead.

### Time of day

Pets follow your Mac's local clock: morning is 06:00–11:00, day 11:00–18:00, evening 18:00–23:00 and night 23:00–06:00. At night they nap more often (with a shorter wait between naps) and sleep longer. Speech bubbles follow the clock too: "Good morning" only in the morning, lunch lines only between 12:00 and 14:00, "Good night" only in the evening and at night.

### When you are away

After five minutes without any keyboard, mouse or trackpad input, the pets finish what they are doing and fall asleep (with a stretch first, if they have one; without Sleep they sit or stand still), and they stay asleep, without moving, until you are back. The first input after that wakes them within a second; they stretch and go back to their routines, and one pet, the one closest to the mouse pointer, welcomes you back (in the morning, the first welcome of the day is a good-morning line). While you are away pets say nothing except a sleepy line as they doze off (touching a pet means you are back, so it answers), and they don't greet each other. Miploo only reads the system's "time since the last input", once a second while a pet is on screen; it asks for no permission and does not see what you type or where you click.

### Greetings

When two pets come close while both are standing or walking, they stop (a moving pet slows to a stop first), turn to face each other and say hello: the pet on the left greets, using the other pet's name when it fits in the bubble, and the other answers. Then both go on with their routines, heading away from each other. A pet greets at most once a minute and the same two pets at most once every three minutes, so they don't stand around chatting; a greeting takes at most eight seconds. Dragging or petting either pet, or hiding it, ends the greeting at once. With *Speech Bubbles* off they still stop and face each other, without the bubbles.

## Speech bubbles

Now and then a pet says a short line in its own voice, in a pixel speech bubble above its head, in English or Turkish, the app's language (see *Language / Dil* in the paw menu):

- every time you start petting it, pick it up, or drop it and it lands after a fall (a pet set down at floor height doesn't fall, so it has nothing to say on landing),
- often when it falls asleep or wakes up,
- and, while it stands or sits, once every few minutes on its own.

Bubbles stay rare: a pet waits at least 20 seconds between lines, never says the same line twice in a row, and only one pet talks at a time. Petting, picking up and landing are the exception: the pet always answers your touch, even seconds after its last line, replacing its own bubble at once and taking the word from any other pet that is talking. The welcome when you come back and the greetings between pets also skip the 20-second wait, but they never cut into another bubble: they wait up to two seconds for it to close, and are left out after that. The text types itself out, stays a few seconds (never more than five) and the bubble closes. Bubbles never catch clicks, so you can click whatever is under them. A hidden pet doesn't talk, and a bubble closes when its pet is hidden or removed. Turn bubbles off with *Speech Bubbles* in the paw menu; with them off no bubble window is made and nothing is drawn, and each pet only checks the switch as it moves.

The tour's bubble (see [First launch](#first-launch)) is the exception to these rules: it stays up until the tour moves on (no five-second limit, no 20-second wait) and does not keep other pets from talking.

## Several pets

You can keep up to five pets, for example your dog and your cat, and they all walk along the bottom of the screen at the same time. Each pet has its own actions and plays its own routines; they start spread out across the screen, may walk past or over each other, and say hello when they meet (see [Greetings](#greetings)). *Pet Size* applies to all of them.

Pets are managed at the top of the import window (*Import Sprite Sheet…*), in a strip with one entry per pet: its first walk frame and its name.

- **Choose a pet** by clicking it. Everything below the strip, including *Save*, applies to that pet; with two or more pets the window shows *Saves to* and the pet's name next to *Save*.
- **New Pet** adds an empty pet with the first free name "Pet 1", "Pet 2" and so on, selects it and lets you type its name. With five pets the button is turned off; delete one to add another.
- **Rename** (the pencil) edits the selected pet's name in place: 1 to 30 characters, different from every other pet's name ignoring case. Line breaks and tabs become spaces, and invisible control characters (including text-direction marks) can't be used.
- **Delete** (the trash can) asks first, then moves that pet's sprite sheets and frames to the Trash. You can put the folder back from the Trash; a running Miploo notices within a moment, and the pet returns as the next free "Pet N", which you can rename.

If you have unsaved changes (a loaded image, frames you left out or put back, or a changed scale), switching pets, adding a pet, loading another image or closing the window asks before discarding them. A pet you hid from the menu stays hidden when you import into it; the strip marks it as hidden.

**Updating from a version with one pet:** quit the old copy first (paw menu, *Quit*), replace the copy in `/Applications` (and any other copy you open, for example one set to open at login) with the new one, then open the new one. Your existing pet becomes "Pet 1" with all of its actions and frames. Nothing is deleted. Only one copy runs at a time, old ones called Screen Pet included: if another copy is already running, the one you open quits right away. An old copy opened after the update can no longer save a pet; its saves fail instead of starting a second pet.

## Importing a sprite sheet

Choose *Import Sprite Sheet…*, select the pet at the top of the window and drop the image on the window, or choose it. Miploo tells whether it holds every action or a single one.

<p align="center">
  <img src="assets/import-window.png" alt="The Import Sprite Sheet window with a pet strip at the top listing two pets, Rex and Mia, and New Pet; below it an eight-row sheet of a curly brown dog loaded: a tab per action, the six walk frames, and a review of all eight actions" width="560">
</p>

**One image with every action.** The window shows *8 rows found, one action per row* and a tab per action. Click an action to see its frames and click a frame to leave it out of the animation; at least two frames must stay in. If ChatGPT drew a different number of frames in a row, that row is cut into equal cells, and the window says so: check it closely. A row that can't be used is marked *Won't be saved*; *Save* stores all the other actions at the size they were drawn. Actions from an earlier import that the image does not replace are kept (resized to match the new Walk when Walk is saved) and listed after saving. If the image doesn't have exactly eight rows, nothing is saved and the window tells you how many rows it found.

### Fixing one action

If one action came out wrong, stay in the same ChatGPT chat, copy that action's prompt from *Copy Prompt* and paste it there. ChatGPT draws a single row for that action. Import it and pick the action at the top of the window; the steps are:

1. **Sprite sheet.** The image and the action it belongs to.
2. **Check the frames.** The frames found next to the count expected (8 for Walk, Run and Stretch, 6 for the others). Click a frame to leave it out. If frames merged or broke apart, set the frame count and the sheet is cut into equal cells instead.
3. **Match the size.** Walk sets the pet's size. Other actions are drawn over a faded walk frame, with a suggested scale you can adjust, so the pet keeps the same size in every action.

Importing an action again replaces it. If the old ChatGPT chat is gone, hold Option in *Copy Prompt* for the action's full prompt and send it with the photo in a new chat.

## Command line

The app bundle includes `screenpet-cli`, which works on the same pets as the app (`~/Library/Application Support/ScreenPet`). A running app picks up changes immediately.

```sh
CLI=/Applications/Miploo.app/Contents/MacOS/screenpet-cli

$CLI prompt --sheet                    # print the one-image prompt (all eight actions)
$CLI import-sheet pet.png --preview-dir previews   # import every action from one image
$CLI import-sheet pet.png --exclude walk:5,6 --exclude fall:2
$CLI prompt walk                       # print the full prompt for one action
$CLI prompt run --follow-up            # print the short follow-up prompt
$CLI import sheet.png --action walk    # import a single-action sprite sheet
$CLI import sheet.png --action run --frames 8 --exclude 3 --scale 1.1 --preview check.png
$CLI exclude --action run --frames 2,7 # change which frames are left out (1-based)
$CLI status                            # print imported actions as JSON
$CLI remove --action sleep             # delete an action
$CLI pets                              # list the pets, one JSON line each
$CLI add-pet "Mia"                     # add an empty pet
$CLI import-sheet mia.png --pet "Mia"  # import into a pet other than the first
```

`import-sheet` reads an image with eight rows in the order walk, run, idle, sit, stretch, sleep, fall, petted and saves every row as its action, at the size it was drawn (if the walk row is not saved but a walk was imported before, the other rows are sized to that walk). It prints one JSON line per row: `saved`, then the frames kept, the frames `detected` and `usedEqualSplit` (true when the row was cut into six equal cells because ChatGPT drew a different number of frames), or the `reason` a row was skipped. After the rows it prints `{"action":"sleep","kept":true}` for each action imported earlier that this image did not replace: it stays in use, resized to match the new walk when the walk row was saved. `--exclude <action>:<frames>` leaves frames of one action out and can be repeated; `--preview-dir` writes one contact sheet per action, named after it. If the image does not have exactly eight rows, it prints `found <n> rows, expected 8; pass --rows to name them`, saves nothing and exits 1; `--rows walk,run,idle` names the rows top to bottom for a sheet with a different set of actions.

`import` prints one JSON line with the frames found and the scale used. `--frames` sets the expected count, `--exclude` leaves frames out, `--scale` overrides the suggested scale (not allowed for `walk`, which is always 1.0; change the overall size with Pet Size in the menu) and `--preview` writes a contact sheet of the frames.

**Choosing a pet.** `import`, `import-sheet`, `exclude`, `status` and `remove` work on the first pet in the list unless you pass `--pet <name>`; the exact name wins, otherwise the name matches ignoring case. A name that matches more than one pet ignoring case prints `the name '<name>' matches more than one pet: <names>; type the name exactly` and exits 1. A pet deleted in the app while a command runs is not re-created: the command prints `the pet '<name>' was removed; nothing was saved` and exits 1. Importing with no pets at all creates "Pet 1". An unknown name prints `no pet named '<name>'; pets: <names>` and exits 1 before anything is read or written. `prompt` is the same for every pet and takes no `--pet`. Quote names with spaces or apostrophes for your shell:

```sh
$CLI status --pet "Kedi'm Şans"
```

`pets` prints one line per pet in list order, `{"name":"Mia","hidden":false,"actions":["walk","run"]}`, and nothing when there are no pets. `add-pet <name>` adds an empty pet and prints `{"name":"Mia","added":true}`; it exits 1 with `the name must be 1-30 characters`, `a pet named '<name>' already exists`, `the name contains characters that cannot be used` or `at most 5 pets`. A command that waits more than about five seconds for the app or another command to finish with the pet list exits 1 with `the pet library is busy; try again`. Renaming, deleting, hiding and showing pets are done in the app, not on the command line. Importing into a hidden pet does not show it.

`--library <dir>` uses another pet library instead of `~/Library/Application Support/ScreenPet`, and `--root <dir>` uses a single pet folder with no library; `--root` cannot be combined with `--pet` or `--library`.

## Claude Code skill

If you use [Claude Code](https://claude.com/claude-code), the `screen-pet` skill takes you from a photo of your pet to a running desktop pet. Ask something like "turn my cat into a desktop pet" and Claude installs Miploo if it is missing (after asking you), gives you the one-image ChatGPT prompt to paste next to your photo, imports the image you bring back, looks at every frame of all eight actions for missing limbs, smears or merged frames, offers to leave the bad ones out, and launches the app. If one action came out damaged, Claude gives you that action's prompt for the same ChatGPT chat and imports the redo. With several pets, Claude asks which one the image is for, or adds a new pet with a name you choose; it never deletes, renames or unhides a pet. You do the ChatGPT step yourself: the skill never uploads your photo and never asks for an API key.

Install it by copying the skill folder into your Claude Code skills folder:

```sh
git clone https://github.com/Emreerm/screen-pet-skill.git
mkdir -p ~/.claude/skills && cp -R screen-pet-skill/skill/screen-pet ~/.claude/skills/
```

Or download the repository and copy the `skill/screen-pet` folder to `~/.claude/skills/` by hand. Start a new Claude Code session to pick it up.

## Mac App Store edition

A Mac App Store edition of Miploo is built from the same code. The app itself is meant to work the same way (first-launch tour, *Copy Prompt*, the import window, every pet behavior, both languages, *Launch at Login*), with these differences:

- **No command-line tool.** The bundle has no `screenpet-cli`, so the [Command line](#command-line) section does not apply.
- **No Claude Code skill.** The [skill](#claude-code-skill) needs the command-line tool; with the store edition you make pets in the app (*Copy Prompt*, then *Import Sprite Sheet…*).
- **Pets live in the app's container.** The store edition runs in the App Sandbox, so its pets and settings are in `~/Library/Containers/com.emreerim.ScreenPet` instead of `~/Library/Application Support/ScreenPet`. The two editions do not see each other's pets.

**Install only one edition.** Both editions have the same bundle identifier and only one copy runs at a time; with both installed, *Launch at Login* and Finder may open the wrong one, and your pets seem to vanish when the other edition opens. To switch, quit the one you have (paw menu, *Quit*), turn off *Launch at Login* in it first if you use it, and move it to the Trash before installing the other.

To build the store edition locally, ad-hoc signed but sandboxed:

```sh
EDITION=store scripts/build-app.sh   # dist/Miploo.app without screenpet-cli, sandbox entitlements
```

Add `BUNDLE_ID=com.emreerim.ScreenPet.storecheck OUT_DIR=<folder>` to try it without touching the real container. The signed package for App Store Connect comes from `scripts/store-package.sh <version>` (needs `SIGN_IDENTITY`, `INSTALLER_IDENTITY` and `PROFILE`; it never uploads). The listing texts, privacy policy, review notes and the submission checklist are in [`docs/app-store/`](docs/app-store/).

## Building from source

Requires macOS 14 or later and Xcode (or the Swift toolchain) with Swift 5.10 or later.

```sh
swift build                   # debug build
swift test                    # run the tests
scripts/build-app.sh          # universal dist/Miploo.app, ad-hoc signed
open dist/Miploo.app
```

The sample pet is `Sources/ScreenPet/Resources/sample-pet.webp`, made from `Tests/ScreenPetCoreTests/Fixtures/sample-grid8.png` by `scripts/derive-sample-pet.sh` (needs `cwebp`); the app imports it on first launch like any one-image sheet.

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

The script signs, notarizes and staples the app, then creates the GitHub release `v0.1.0` with `Miploo.zip` attached. It needs an authenticated `gh` CLI.

## License

License: TBD by the project owner.

### Credits

The sample pet Boncuk is the project owner's own image.

The speech bubble text uses [Pixelify Sans](https://github.com/eifetx/Pixelify-Sans), Copyright 2021 The Pixelify Sans Project Authors, licensed under the SIL Open Font License 1.1 (see `Sources/ScreenPet/Resources/OFL.txt`). The font is bundled with the app and loaded for Miploo only; it is not installed on your Mac.

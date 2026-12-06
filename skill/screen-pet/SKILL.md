---
name: screen-pet
description: Use when the user wants to turn a photo of their pet (cat, dog, any animal) into an animated pixel art desktop pet on macOS, wants to use Screen Pet to make, import, fix or update their pet's animations, or has a ChatGPT sprite sheet on a magenta background to import as a walking, sitting, sleeping, falling or petted pet.
---

# Screen Pet

Screen Pet is a macOS 14+ menu bar app that animates a pet along the bottom of the screen. Its frames come from a sprite sheet the user generates in ChatGPT: pixel art on a magenta (#FF00FF) background, one row per action. The main path is **one image with eight rows** (walk, run, idle, sit, stretch, sleep, fall, petted). A single-row sheet for one action is the fallback for repairing a damaged action. You guide the user through install, the ChatGPT step, import and a frame check.

**Talk to the user in their language.** Commands and prompts stay as written; the ChatGPT prompts are English on purpose.

**Privacy rules, no exceptions:** never upload, send or copy the user's pet photo anywhere, and never ask for an API key or account. The user does the ChatGPT step themselves, in their own browser. You only ever handle the finished sprite sheet.

## Reference

The CLI ships inside the app. Shell variables do not persist between your commands, so use the full path every time:

```sh
/Applications/ScreenPet.app/Contents/MacOS/screenpet-cli <command>
```

**Work folder.** Before step 1, run `mktemp -d` once and note the path it prints. Below, `<work>` means that literal path: write it out in full in every command and when you read an image. Never put it in a shell variable.

| Command | Output / effect |
|---|---|
| `status` | `{"actions":{"walk":{"frames":6,"excluded":[5],"scale":1.0}}}` (excluded is 1-based) |
| `prompt --sheet` | ChatGPT prompt for the one image with all eight actions |
| `prompt <action>` / `prompt <action> --follow-up` | Single-action prompt / short version for the same chat |
| `import-sheet <png> --preview-dir <dir>` | Imports all eight rows. One JSON line per row: `{"action":"run","saved":true,"frames":6,"detected":6,"usedEqualSplit":false}` or `{"action":"fall","saved":false,"reason":"…"}`; `frames` is the number kept after exclusions. Then `{"action":"sleep","kept":true}` per action from an earlier import that the sheet did not replace. Writes `<dir>/<action>.png` for each saved row |
| `import <png> --action <a> --preview <out.png> [--frames N]` | One single-row sheet: `{"action":"run","frames":8,"detected":8,"expected":8,"usedEqualSplit":false,"scale":1.0}` |
| `exclude --action <a> --frames 2,5 [--preview <out.png>]` | Replaces the whole excluded set (1-based). `--frames ""` clears it |
| `remove --action <a>` | Deletes an action |

Only `walk` is required; the pet appears as soon as walk is imported, and every other action is used once it exists. Every command updates a running app within about a second. Errors print one line on stderr and exit 1. Use `import-sheet` for the one image with all actions and `import` only for a single-action image; `import` refuses a multi-row image with `'<path>' has <n> rows; use import-sheet for a sheet with all actions`. Never pass `--scale` for walk.

## 1. Install the app (only if missing)

Check `ls -d /Applications/ScreenPet.app`. If it exists, use it and go to step 2. If the user asks to update an existing copy, ask before removing it.

If it is missing, tell the user exactly this before doing anything, and wait for a yes: you will download `ScreenPet.zip` (the signed, notarized release) from `https://github.com/Emreerm/screen-pet-skill/releases/latest`, check its signature with Gatekeeper, and copy `ScreenPet.app` into `/Applications`. Never use `sudo`.

Run it as one command, exactly as chained: each step runs only if the previous one succeeded, so a failed download or a rejected signature stops before anything reaches `/Applications`, and the last guard refuses to overwrite an existing app.

```sh
curl -fL -o "<work>/ScreenPet.zip" https://github.com/Emreerm/screen-pet-skill/releases/latest/download/ScreenPet.zip && ditto -x -k "<work>/ScreenPet.zip" "<work>/unzipped" && spctl -a -vv "<work>/unzipped/ScreenPet.app" && [ ! -e /Applications/ScreenPet.app ] && ditto "<work>/unzipped/ScreenPet.app" /Applications/ScreenPet.app
```

- **Verify before copying.** `spctl` must print `accepted` and `source=Notarized Developer ID`. If it rejects the app, the chain stops: do not copy or launch it by other means; show the user the output.
- **Download fails (curl 404 or similar):** say plainly that no release is published yet. Offer to build from source, only if the user agrees and has the Xcode command line tools with Swift 5.10+ (`xcode-select -p` succeeds; otherwise they can install them with `xcode-select --install`). Run as one command:
  ```sh
  xcode-select -p && git clone https://github.com/Emreerm/screen-pet-skill.git "<work>/screen-pet-skill" && cd "<work>/screen-pet-skill" && bash scripts/build-app.sh && [ ! -e /Applications/ScreenPet.app ] && ditto dist/ScreenPet.app /Applications/ScreenPet.app
  ```
  A source build is ad-hoc signed, so `spctl` rejects it by design. Skip the `spctl` check for a source build; it applies only to the downloaded release.

## 2. See what already exists

Run `status`. If it is empty, go to step 3. If actions exist, the user may only want to repair one (go to step 5), or start over: importing the one image replaces every action it contains, so say that and ask before step 3.

## 3. Hand over the one-image prompt

Run `prompt --sheet`. Print the output to the user verbatim in one fenced code block so they can copy it, then tell them:

1. Open a new ChatGPT chat, attach a clear side photo of the pet and paste the prompt.
2. Download the generated image at full size (not a screenshot or a thumbnail) and tell you the file path. Dragging the file into the terminal pastes its path.
3. Keep that chat open: if one action comes out damaged, it is fixed in the same chat.

One generation covers all eight actions, which matters because the free ChatGPT plan has a daily image limit.

## 4. Import and check every action

```sh
/Applications/ScreenPet.app/Contents/MacOS/screenpet-cli import-sheet "<path>" --preview-dir "<work>/previews"
```

This saves every usable row at once. Errors (exit 1, nothing saved):

- `found <n> rows, expected 8; pass --rows to name them`: ChatGPT drew a different number of rows (merged, missing or extra). Explain that and ask the user to regenerate in the same chat. `found 1 rows` usually means a single-action sheet: import it with `import --action` (step 5). Use `--rows walk,run,…` (the actions top to bottom, comma separated) only when the user knows the sheet holds a different set of rows, such as an older sheet without some actions.
- `has too little magenta (#FF00FF) background`: not a sprite sheet, or the background drifted. Ask the user to regenerate.
- `cannot read image`: wrong path or not an image. Ask for the path again.
- `no action was saved`, after JSON lines that all say `"saved":false`: no row was usable. Tell the user the reasons and ask them to regenerate the sheet.

**Read each JSON line.** `"saved":false` means that row was skipped (its `reason` says why); tell the user and repair that action in step 5. A `"kept":true` line names an action from an earlier import that stays in use (resized to the new walk when the walk row was saved): tell the user, and if it was drawn from another sheet, offer to repair it in step 5. If `usedEqualSplit` is true or `detected` is not 6, ChatGPT drew a different number of frames in that row and it was cut into six equal cells, which can slice an animal in half or put parts of two animals in one frame: tell the user and check that preview especially carefully.

**Look at every frame.** Read the preview of every action reported `"saved":true`, `<work>/previews/<action>.png`, with your image-reading tool (skipped rows have none). Each shows the action's frames left to right on a dark background, without numbers: count from 1 on the left. Excluded frames appear dimmed. Check each frame for:

- a missing, faded or semi-transparent limb, or a leg that turns pink
- smeared or blurred pixels, or a stray line or shape that is not part of the animal
- a body part clipped at the frame edge, or parts of two animals in one frame
- leftover magenta or pink fringes
- a frame that does not fit the action (fall must hang in the air with legs down, not run; petted sits with eyes closed)

The previews are wide and short, so small damage is easy to miss. When a frame looks suspicious, zoom in. Get the size with `sips -g pixelWidth -g pixelHeight "<work>/previews/<action>.png"`; frames are about width / 6 wide, frame n starts near x = (n - 1) * width / 6. Run `sips -c <height> <cellWidth> --cropOffset 0 <x> "<work>/previews/<action>.png" --out "<work>/zoom.png" && sips -Z 1200 "<work>/zoom.png"` and read `<work>/zoom.png`.

Report per action and frame number (for example "sit, frame 4: the front leg is faded"), propose which frames to leave out, and apply only after the user agrees, one command per action:

```sh
/Applications/ScreenPet.app/Contents/MacOS/screenpet-cli exclude --action <action> --frames 4 --preview "<work>/previews/<action>.png"
```

`--frames` replaces the previous list, so always pass the complete set. Keep at least 2 frames in each action. If more frames of an action are bad than good, or the whole row is damaged, repair that action in step 5 instead. If everything looks clean, say so and exclude nothing. Finish with `status` and summarize what each action has.

If the user prefers to check frames visually: `open -a ScreenPet --args --open-import "<path>"` opens the app's import window with the image loaded, one tab per action, where they click frames to leave them out and save. Launch arguments only reach an app that is not running yet, so quit Screen Pet from the paw menu first if it is open.

## 5. Repair one action (fallback)

If walk itself is badly damaged or was skipped, ask the user to regenerate the whole one-image sheet (step 3) instead: the other actions are sized relative to the sheet's walk, so a separately drawn walk can leave them mismatched.

For any other action that was skipped or came out damaged, run `prompt <action> --follow-up` and print it verbatim in a code block. The user pastes it into the **same** ChatGPT chat, which keeps the character consistent, and downloads the single-row image. If that chat is gone, use `prompt <action>` (the full prompt) with the photo in a new chat. Then:

```sh
/Applications/ScreenPet.app/Contents/MacOS/screenpet-cli import "<path>" --action <action> --preview "<work>/preview.png"
```

If `import` says `'<path>' has <n> rows; use import-sheet for a sheet with all actions`, the repair image holds a caption or a stray band besides the row: ask the user to regenerate it. Never answer that error with `import-sheet --rows`.

Single-row sheets have 8 frames for walk, run and stretch and 6 for the others (`expected` in the output). If `detected` differs, frames merged or broke apart: explain, re-import with `--frames <expected>` to cut equal cells, and read the new preview. If frames are still cut through the body or hold parts of two animals, ask the user to regenerate. Check the frames exactly as in step 4 and exclude with the same `exclude` command, using `<work>/preview.png`. Importing an action again replaces it, so a bad sheet can always be redone.

## 6. Launch

Run `open -a ScreenPet`. The paw icon appears in the menu bar and the pet walks along the bottom of the screen. If the app was already running, it has already picked up the changes. Tell the user what the pet now does: it strolls, looks around, sits, naps (stretching before and after) and sprints, depending on which actions exist; dragged up and released, it falls back down; moving the mouse onto it and holding it still there (without clicking) pets it, except while it sleeps.

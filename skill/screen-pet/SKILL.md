---
name: screen-pet
description: Use when the user wants to turn a photo of their pet (cat, dog, any animal) into an animated pixel art desktop pet on macOS, wants to use Miploo (formerly Screen Pet) to make, import, fix or update their pet's animations or add another animal, or has a ChatGPT sprite sheet on a magenta background to import as a walking, sitting, sleeping, falling or petted pet.
---

# Miploo

Miploo (called Screen Pet before) is a macOS 14+ menu bar app that animates a pet along the bottom of the screen. Its frames come from a sprite sheet the user generates in ChatGPT: pixel art on a magenta (#FF00FF) background, one row per action. The main path is **one image with eight rows** (walk, run, idle, sit, stretch, sleep, fall, petted). A single-row sheet for one action is the fallback for repairing a damaged action. The user can keep up to five pets, all walking at once, each with its own actions. You guide the user through install, the ChatGPT step, import and a frame check.

**Talk to the user in their language.** Commands and prompts stay as written; the ChatGPT prompts are English on purpose.

**Privacy rules, no exceptions:** never upload, send or copy the user's pet photo anywhere, and never ask for an API key or account. The user does the ChatGPT step themselves, in their own browser. You only ever handle the finished sprite sheet.

## Reference

The CLI ships inside the app. Shell variables do not persist between your commands, so use the full path every time:

```sh
<app>/Contents/MacOS/screenpet-cli <command>
```

**The app path.** `<app>` means the app that step 1 found: `/Applications/Miploo.app` if it exists, otherwise `/Applications/ScreenPet.app` (the same app under its earlier name). Like `<work>`, write it out in full in every command; never put it in a shell variable. After you install or update the app in step 1, `<app>` is `/Applications/Miploo.app`.

**Work folder.** Before step 1, run `mktemp -d` once and note the path it prints. Below, `<work>` means that literal path: write it out in full in every command and when you read an image. Never put it in a shell variable.

| Command | Output / effect |
|---|---|
| `status --pet '<name>'` | `{"actions":{"walk":{"frames":6,"excluded":[5],"scale":1.0}}}` (excluded is 1-based) |
| `prompt --sheet` | ChatGPT prompt for the one image with all eight actions |
| `prompt <action>` / `prompt <action> --follow-up` | Single-action prompt / short version for the same chat |
| `import-sheet <png> --pet '<name>' --preview-dir <dir>` | Imports all eight rows. One JSON line per row: `{"action":"run","saved":true,"frames":6,"detected":6,"usedEqualSplit":false}` or `{"action":"fall","saved":false,"reason":"…"}`; `frames` is the number kept after exclusions. Then `{"action":"sleep","kept":true}` per action from an earlier import that the sheet did not replace. Writes `<dir>/<action>.png` for each saved row |
| `import <png> --pet '<name>' --action <a> --preview <out.png> [--frames N]` | One single-row sheet: `{"action":"run","frames":8,"detected":8,"expected":8,"usedEqualSplit":false,"scale":1.0}` |
| `exclude --pet '<name>' --action <a> --frames 2,5 [--preview <out.png>]` | Replaces the whole excluded set (1-based). `--frames ""` clears it |
| `remove --pet '<name>' --action <a>` | Deletes an action of that pet |
| `pets` | One line per pet, in order: `{"name":"Rex","hidden":false,"actions":["walk","run"]}`. Prints nothing when there are no pets |
| `add-pet '<name>'` | Adds an empty pet: `{"name":"Mia","added":true}` (line breaks and tabs in the name become spaces). Fails with `a pet named '<name>' already exists`, `the name must be 1-30 characters`, `the name contains characters that cannot be used` or `at most 5 pets` |

`--pet` is matched exactly first, then ignoring case; without it these commands use the first pet that `pets` lists (an import into an empty list creates "Pet 1"). An unknown name fails with `no pet named '<name>'; pets: <names>` before anything is read or written. A name that matches several pets ignoring case (such as `ISIK` with pets `isik` and `ısık`) fails with `the name '<name>' matches more than one pet: <names>; type the name exactly`: pass the name exactly as `pets` printed it. `prompt` takes no pet.

Only `walk` is required; the pet appears as soon as walk is imported, and every other action is used once it exists. Every command updates a running app within about a second. Errors print one line on stderr and exit 1. `the pet library is busy; try again` means the app or another command held the pet list for more than about five seconds: run the same command once more. Use `import-sheet` for the one image with all actions and `import` only for a single-action image; `import` refuses a multi-row image with `'<path>' has <n> rows; use import-sheet for a sheet with all actions`. Never pass `--scale` for walk.

## 1. Install the app (only if missing)

Run `ls -d /Applications/Miploo.app /Applications/ScreenPet.app`. If `Miploo.app` exists, it is `<app>`; otherwise, if `ScreenPet.app` exists (the app's earlier name), that is `<app>`. Run its `pets` command (step 2 needs it anyway):

```sh
<app>/Contents/MacOS/screenpet-cli pets
```

- If it prints pet lines or nothing and exits 0, use this app and go to step 2.
- If it fails with `screenpet-cli: unknown command 'pets'; usage: screenpet-cli <import|import-sheet|exclude|prompt|status|remove> [options] [--root <dir>]` (or any `unknown command 'pets'` line), the installed app is **older than this skill**: it keeps a single pet in a different place, and anything imported with it would land outside the pets this skill manages. Stop here and run **no** `import`, `import-sheet`, `exclude`, `remove` or `status` with it. Tell the user their copy of the app is out of date and offer to update it as described under *Updating an older copy* below.

If the user asks to update an existing copy, ask before removing it.

If both are missing, tell the user exactly this before doing anything, and wait for a yes: you will download `Miploo.zip` (the signed, notarized release) from `https://github.com/Emreerm/screen-pet-skill/releases/latest`, check its signature with Gatekeeper, and copy `Miploo.app` into `/Applications`. Never use `sudo`.

Run it as one command, exactly as chained: each step runs only if the previous one succeeded, so a failed download or a rejected signature stops before anything reaches `/Applications`, and the last guard refuses to overwrite an existing app.

```sh
curl -fL -o "<work>/Miploo.zip" https://github.com/Emreerm/screen-pet-skill/releases/latest/download/Miploo.zip && ditto -x -k "<work>/Miploo.zip" "<work>/unzipped" && spctl -a -vv "<work>/unzipped/Miploo.app" && [ ! -e /Applications/Miploo.app ] && [ ! -e /Applications/ScreenPet.app ] && ditto "<work>/unzipped/Miploo.app" /Applications/Miploo.app
```

- **Verify before copying.** `spctl` must print `accepted` and `source=Notarized Developer ID`. If it rejects the app, the chain stops: do not copy or launch it by other means; show the user the output.
- **Download fails (curl 404 or similar):** say plainly that no release is published yet. Offer to build from source, only if the user agrees and has the Xcode command line tools with Swift 5.10+ (`xcode-select -p` succeeds; otherwise they can install them with `xcode-select --install`). Run as one command:
  ```sh
  xcode-select -p && git clone https://github.com/Emreerm/screen-pet-skill.git "<work>/screen-pet-skill" && cd "<work>/screen-pet-skill" && bash scripts/build-app.sh && [ ! -e /Applications/Miploo.app ] && [ ! -e /Applications/ScreenPet.app ] && ditto dist/Miploo.app /Applications/Miploo.app
  ```
  A source build is ad-hoc signed, so `spctl` rejects it by design. Skip the `spctl` check for a source build; it applies only to the downloaded release.

**Updating an older copy.** Tell the user what will happen and wait for a yes: you will download `Miploo.zip` from the same release page (or, if no release is published, build it from source as above, which needs their agreement and the Xcode command line tools), check the download with `spctl`, move their current `<app>` into `<work>` (the temporary work folder; nothing is deleted, but the system clears that folder eventually) and copy the new app into `/Applications` as `Miploo.app`. Never use `sudo`. Ask the user to quit the app first (paw menu, *Quit*): a copy left running keeps the new one from starting. Then run, as one command (for a source build, replace the first three steps with the build command above up to and including `bash scripts/build-app.sh` (without its `[ ! -e … ]` checks and final copy), follow it with `&& [ -d dist/Miploo.app ]` so nothing is moved unless the build produced `Miploo.app`, and use `dist/Miploo.app` as the source):

```sh
curl -fL -o "<work>/Miploo.zip" https://github.com/Emreerm/screen-pet-skill/releases/latest/download/Miploo.zip && ditto -x -k "<work>/Miploo.zip" "<work>/unzipped" && spctl -a -vv "<work>/unzipped/Miploo.app" && mv "<app>" "<work>/previous.app" && [ ! -e /Applications/Miploo.app ] && ditto "<work>/unzipped/Miploo.app" /Applications/Miploo.app
```

From here on `<app>` is `/Applications/Miploo.app`. If the old copy was `ScreenPet.app` and the user had turned on *Launch at Login*, tell them to turn it off and on again once in the new app's paw menu, so the login item opens the new app; if the item is greyed out or Screen Pet still opens at login, they remove Screen Pet under System Settings > General > Login Items & Extensions, then turn *Launch at Login* on in Miploo. Then run `pets` again. The pet the old version kept becomes "Pet 1", with all of its actions; nothing is deleted. If `pets` still fails with `unknown command 'pets'`, stop and show the user the output.

## 2. Choose the pet and see what it has

Run `pets`, then settle which pet this session works on **before importing anything**:

- **No pets:** the first import creates "Pet 1".
- **One pet, and the user is clearly talking about that same pet** (fixing, checking or redoing it): use it.
- **Anything else** (two or more pets; or one pet and the user says "another", "too", "also", "my other …", uses a different name, or you cannot tell whether it is the same animal): ask once which pet this is for, offering the names from `pets` and "a new pet". Never import over an existing pet just because it is the only one. For a new pet, ask for a name (suggest one from what they call the animal) and run `add-pet` with it. If it fails as taken, too long or with characters that cannot be used, say so and ask for another. Suggest names that do not start with a dash: a name starting with `--` cannot be passed on the command line (`missing value for --pet`, or `unknown option …` from `add-pet`); if an existing pet has one, the user can rename it in the import window. If `add-pet` prints `at most 5 pets`, or `pets` lists five or more, explain that five is the limit and that they can delete a pet in the app's import window (paw menu, *Import Sprite Sheet…*, pet strip at the top, *Delete Pet…*; it goes to the Trash). You never delete a pet.

**Every** `import`, `import-sheet`, `exclude`, `status` and `remove` command below shows `--pet '<name>'`. Leave it out only when `pets` listed zero or one pet and the work is for that pet; otherwise always pass it. Write the name exactly as `pets` or `add-pet` printed it, fully decoded from JSON (every `\` escape: `\"`, `\\`, `\n`, `\u00e9` and so on), in single quotes, writing each `'` inside it as `'\''`. This is safe for spaces, apostrophes and any letters:

```sh
<app>/Contents/MacOS/screenpet-cli status --pet 'Kedi'\''m Şans'
```

If a command fails with `no pet named …` or `the pet '<name>' was removed; nothing was saved` (the user may have renamed or deleted the pet in the app), run `pets` again and ask which pet to use; never take the names from the error line.

If the pet you will work on shows `"hidden":true` in `pets`, tell the user it is hidden and that they can show it by clicking its name in the Pets section of the paw menu; do not try to unhide it. Renaming and deleting pets happen only in the import window (*Rename*, *Delete Pet…*); say so if asked.

Run `status --pet '<name>'`. If it is empty, go to step 3. If actions exist, the user may only want to repair one (go to step 5), or start over: importing the one image replaces every action it contains, so say that and ask before step 3.

## 3. Hand over the one-image prompt

Run `prompt --sheet`. Print the output to the user verbatim in one fenced code block so they can copy it, then tell them:

1. Open a new ChatGPT chat, attach a clear side photo of the pet and paste the prompt.
2. Download the generated image at full size (not a screenshot or a thumbnail) and tell you the file path. Dragging the file into the terminal pastes its path.
3. Keep that chat open: if one action comes out damaged, it is fixed in the same chat.

One generation covers all eight actions, which matters because the free ChatGPT plan has a daily image limit.

## 4. Import and check every action

```sh
<app>/Contents/MacOS/screenpet-cli import-sheet "<path>" --pet '<name>' --preview-dir "<work>/previews"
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
<app>/Contents/MacOS/screenpet-cli exclude --pet '<name>' --action <action> --frames 4 --preview "<work>/previews/<action>.png"
```

`--frames` replaces the previous list, so always pass the complete set. Keep at least 2 frames in each action. If more frames of an action are bad than good, or the whole row is damaged, repair that action in step 5 instead. If everything looks clean, say so and exclude nothing. Finish with `status --pet '<name>'` and summarize what each action has.

If the user prefers to check frames visually: `open "<app>" --args --open-import "<path>"` opens the app's import window with the image loaded, one tab per action, where they click frames to leave them out and save. With several pets, they first click the pet in the strip at the top; the footer names the pet it saves to. Launch arguments only reach an app that is not running yet, so quit the app from the paw menu first if it is open.

## 5. Repair one action (fallback)

If walk itself is badly damaged or was skipped, ask the user to regenerate the whole one-image sheet (step 3) instead: the other actions are sized relative to the sheet's walk, so a separately drawn walk can leave them mismatched.

For any other action that was skipped or came out damaged, run `prompt <action> --follow-up` and print it verbatim in a code block. The user pastes it into the **same** ChatGPT chat, which keeps the character consistent, and downloads the single-row image. If that chat is gone, use `prompt <action>` (the full prompt) with the photo in a new chat. Then:

```sh
<app>/Contents/MacOS/screenpet-cli import "<path>" --pet '<name>' --action <action> --preview "<work>/preview.png"
```

If `import` says `'<path>' has <n> rows; use import-sheet for a sheet with all actions`, the repair image holds a caption or a stray band besides the row: ask the user to regenerate it. Never answer that error with `import-sheet --rows`.

Single-row sheets have 8 frames for walk, run and stretch and 6 for the others (`expected` in the output). If `detected` differs, frames merged or broke apart: explain, re-import with `--frames <expected>` to cut equal cells, and read the new preview. If frames are still cut through the body or hold parts of two animals, ask the user to regenerate. Check the frames exactly as in step 4 and exclude with the same `exclude` command, using `<work>/preview.png`. Importing an action again replaces it, so a bad sheet can always be redone.

## 6. Launch

Run `open "<app>"`. The paw icon appears in the menu bar and the pet walks along the bottom of the screen. If the app was already running, it has already picked up the changes; every pet that has a walk and is not hidden walks at the same time. Tell the user what the pet now does: it strolls, looks around, sits, naps (stretching before and after) and sprints, depending on which actions exist; dragged up and released, it falls back down; moving the mouse onto it and holding it still there (without clicking) pets it, except while it sleeps.

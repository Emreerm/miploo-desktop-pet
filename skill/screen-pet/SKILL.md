---
name: screen-pet
description: Use when the user wants to turn a photo of their pet (cat, dog, any animal) into an animated pixel art desktop pet on macOS, mentions Screen Pet or screenpet-cli, or has a ChatGPT sprite sheet on a magenta background to import as a walking, sitting or sleeping pet.
---

# Screen Pet

Screen Pet is a macOS 14+ menu bar app that animates a pet along the bottom of the screen. Its frames come from sprite sheets the user generates in ChatGPT: one row of pixel art frames on a magenta (#FF00FF) background, one sheet per action. You guide the user through install, the ChatGPT step, import and a frame check.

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
| `status` | `{"actions":{"walk":{"frames":8,"excluded":[7],"scale":1.0}}}` (excluded is 1-based) |
| `prompt <action>` / `prompt <action> --follow-up` | Full ChatGPT prompt / short prompt for the same chat |
| `import <png> --action <a> --preview <out.png> [--frames N]` | `{"action":"walk","frames":8,"detected":8,"expected":8,"usedEqualSplit":false,"scale":1.0}` |
| `exclude --action <a> --frames 2,7 [--preview <out.png>]` | Replaces the whole excluded set (1-based). `--frames ""` clears it |
| `remove --action <a>` | Deletes an action |

Actions and expected frame counts: `walk` 8, `idle` 6, `sit` 6, `run` 8, `stretch` 8, `sleep` 6. Only `walk` is required; the pet appears as soon as walk is imported. Every command updates a running app within about a second. Errors print one line on stderr and exit 1. Do not pass `--scale` for walk: walk is always 1.0 (the CLI rejects `--scale` with walk) and other actions are scaled to match it.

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

Run `status`. Walk missing means walk is next. Otherwise ask which of the missing actions the user wants next, suggesting the order idle, sit, run, stretch, sleep.

## 3. Hand over the ChatGPT prompt

Run `prompt <action>`, adding `--follow-up` if **any** action is already imported (status not empty). Print the output to the user verbatim in one fenced code block so they can copy it, then tell them:

1. First sheet: open a new ChatGPT chat, attach a clear side photo of the pet and paste the prompt.
2. Later sheets: use the **same** ChatGPT chat and paste the follow-up prompt. That keeps the character consistent across actions. If the old chat is gone, use the full prompt (`prompt <action>` without `--follow-up`) with the photo in a new chat.
3. Download the generated image at full size (not a screenshot or a thumbnail) and tell you the file path. Dragging the file into the terminal pastes its path.

If the user wants all six actions at once, mention that the free ChatGPT plan has a daily image limit, so it can take more than one day. One sheet at a time works best.

## 4. Import and check the frames

Import with a preview in the work folder; this also installs the action:

```sh
/Applications/ScreenPet.app/Contents/MacOS/screenpet-cli import "<path>" --action <action> --preview "<work>/preview.png"
```

- `has too little magenta (#FF00FF) background`: the file is not a sprite sheet (or the background drifted). Ask the user to regenerate with the prompt from step 3.
- `cannot read image`: wrong path or not an image. Ask for the path again.

**Count mismatch** (`detected` differs from `expected`, so frames merged or a frame broke apart): explain this to the user, then re-import with `--frames <expected>`, which cuts the sheet into equal cells. Read the new preview. If frames are still cut through the body or hold parts of two animals, ask the user to regenerate the sheet in ChatGPT.

**Look at every frame.** Read `<work>/preview.png` with your image-reading tool. It shows the frames left to right, numbered from 1, each cell being image width divided by the frame count; excluded frames appear dimmed. Check each frame for:

- a missing, faded or semi-transparent limb, or a leg that turns pink
- smeared or blurred pixels
- a body part clipped at the cell edge
- two animals merged into one frame
- leftover magenta or pink fringes

The preview is wide and short, so small damage is easy to miss. When a frame looks suspicious, zoom in on it. Get the size with `sips -g pixelWidth -g pixelHeight "<work>/preview.png"`; cell width is width divided by the frame count, and frame n starts at x = (n - 1) * cell width. Then run `sips -c <height> <cellWidth> --cropOffset 0 <x> "<work>/preview.png" --out "<work>/zoom.png" && sips -Z 1200 "<work>/zoom.png"` and read `<work>/zoom.png`.

Report what you see per frame number (for example "frame 7: the back leg is faded and pink"), propose which frames to leave out, and apply only after the user agrees:

```sh
/Applications/ScreenPet.app/Contents/MacOS/screenpet-cli exclude --action <action> --frames 7 --preview "<work>/preview.png"
```

`--frames` replaces the previous list, so always pass the complete set. Keep at least 2 frames in; if more frames are bad than good, suggest regenerating instead. If everything looks clean, say so and exclude nothing.

If the user prefers to check frames visually themselves: `open -a ScreenPet --args --open-import "<path>"` opens the app's import window with the sheet loaded, where they click frames to leave them out. Launch arguments only reach an app that is not running yet, so quit Screen Pet from the paw menu first if it is open.

## 5. Launch and continue

Run `open -a ScreenPet`. The paw icon appears in the menu bar and, once walk is imported, the pet walks along the bottom of the screen. If the app was already running, it has already picked up the change.

Then offer the next missing action and repeat from step 3. Importing an action again replaces it, so a bad sheet can always be redone.

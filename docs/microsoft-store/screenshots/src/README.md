# Microsoft Store screenshots and listing art: generator

These files make the ten Store screenshots in `../en` and `../tr` (2880 × 1800 PNG, five per language) and the
Store listing art in `../../art` (see "Listing art" below). The screenshots' design is the Mac App Store set's
(`docs/app-store/screenshots`), rebuilt from those images: same background, grid, badge, headlines, sub-lines and
layout, with a Windows 11 style desktop instead of the Mac's.

## Re-run

```sh
sh docs/microsoft-store/screenshots/src/render.sh
```

It opens `frames.html?frame=<frame>&lang=<en|tr>` in headless Google Chrome at 2880 × 1800, scale 1, and writes
`../<lang>/<frame>.png`, then renders the listing art from `art.html` and makes the tile icon with macOS `sips`.
Chrome is expected at `/Applications/Google Chrome.app`; set `CHROME=/path/to/chrome` otherwise. Nothing is installed or downloaded.

| File | What it is |
|---|---|
| `frames.html`, `frames.js`, `frames.css` | The page; `frames.js` builds one frame from the URL. Positions are output pixels measured from the Mac set. |
| `art.html`, `art.js` | The listing art page; `art.js` builds one piece from the URL and reuses `frames.css`. |
| `copy.js` | Every text of the frames and the art, English and Turkish. |
| `render.sh` | Renders the ten screenshots and all the listing art. |
| `captures/` | The app's own pixels, captured as described below. |
| `capture/StoreCapture.cs` | The capture code (an xUnit test class for `windows/tests/Miploo.App.Tests`). |

Images are read by path from the repository, never copied into the page: `assets/app-logo.png` (badge icon) and
`docs/prototype/sample-grid8-chatgpt.png` (the tilted sprite sheet in 2-make).

## Fonts

- Headlines, step numbers and feature-card titles: **Pixelify Sans**, read from
  `Sources/ScreenPet/Resources/PixelifySans.ttf`, bold. Its letterforms and stroke weight are the ones in the Mac
  frames' headlines, and it has every Turkish letter (ı İ ş ğ ç ö ü). `Minecraft.ttf` is not used: it has none of
  ı İ ş ğ ç ö, and its letters differ from the Mac frames'. It stays out of the repository.
- Badge, sub-lines and card text: **SF Pro Display**, as installed on the Mac that renders (falling back to the
  system sans), chosen because it reads like the Mac frames' body text; sizes and weights were matched by
  measuring the Mac frames' text widths.
- Speech bubbles are not text in the page: they are PNGs drawn by the app (below), in the app's own pixel font.

## How the app's pixels were captured

Everything under `captures/` comes from the Windows edition's real code, run on Avalonia's headless platform with
Skia (the same setup as `windows/tests/Miploo.App.Tests/HeadlessApp.cs`), in a private copy of the repository, never
in the shared tree:

1. `rsync -a --exclude bin --exclude obj <repo>/ <scratch>/repo/`
2. Copy `capture/StoreCapture.cs` into `<scratch>/repo/windows/tests/Miploo.App.Tests/`.
3. In `<scratch>/repo/windows`, with `AVALONIA_TELEMETRY_OPTOUT=1`:
   `dotnet build tests/Miploo.App.Tests --no-incremental`, then
   `MIPLOO_CAPTURE_OUT=<scratch>/capture MIPLOO_REPO=<scratch>/repo dotnet test tests/Miploo.App.Tests --no-build --filter "FullyQualifiedName~StoreCapture"`.
   Without the two variables the class does nothing.
4. Copy into `captures/`: `import-window-en@2x.png`, `import-window-tr@2x.png`, `paw-icon.png`, `bubbles/*.png`, and
   from `sprites/` the five files the page uses (`dog-idle-1`, `dog-petted-1`, `dog-fall-1`, `dog-sleep-1`,
   `cat-walk-1`).

What each capture is:

- **Import window** (`import-window-<lang>@2x.png`, 1440 × 1638): the real `ImportWindow` with the real
  `ImportWindowController`, at its ideal size (720 × 819 DIPs), render scale 2. Two pets, Rex and Mia (as in the
  Mac frame), each saved from `docs/prototype/sample-grid8-chatgpt.png`. Rex is selected and the same sheet is
  chosen again, so the window shows the grid import of eight rows. The window's texts come from the core's `L10n` in
  the language given. Only the client area is captured; the title bar (paw icon, the window's own title, minimise,
  maximise and close) is drawn by the page, as Windows draws it.
  Two macOS limits: the window's text uses the Mac's default sans, not Segoe UI. The three Segoe Fluent Icons glyphs
  shown (New Pet's plus, Rename's pencil, Delete's bin) would draw as empty boxes on macOS, so the capture swaps them
  for small outline paths of the same size and colour (`ReplaceIconGlyphs`).
- **Speech bubbles** (`bubbles/<lang>-<line>.png`): `BubbleDump.Write`, the code behind `--dump-bubble`, at display
  scale 1 for a small pet, so one PNG pixel is one bubble pixel. The page scales them by whole numbers, nearest
  neighbour. The lines are from the core's pools: landed, petted, the "hi" greeting, fell asleep.
- **Pets** (`sprites/`): the app's importer (`GridSheetProcessor`, `SpriteSheetProcessor`) cutting the sheets the Mac
  frames use: `Sources/ScreenPet/Resources/sample-pet.webp` (the bundled sample pet) and
  `docs/prototype/sample-walk-chatgpt.png` (the cat). Scaled nearest neighbour; a pet facing left is mirrored, as
  the app does.
- **Tray icon** (`paw-icon.png`): `PawIcon.CreateImage()`, the icon the app puts by the clock and on its windows.

## Differences from the Mac set, and why

- Badge: "Miploo for Windows" / "Windows için Miploo".
- The device is a plain laptop without a notch. The desktop has no menu bar. It has a centred taskbar with a search
  pill, neutral placeholder squares, and the tray (chevron, Miploo's paw, generic network, volume and battery glyphs,
  clock). Placeholder windows have minimise, maximise and close on the right. No Microsoft or Windows logo, no real
  app icon, no Windows wallpaper. Pets stand on top of the taskbar. In 3-touch and 4-meet the screen is cut at the
  frame's bottom edge, so the taskbar shows there.
- Step 1 in 2-make: "From the paw by the clock" / "Saatin yanındaki patiden". Feature card in 5-quiet: "System tray:
  No taskbar button, no window in your way" / "Sistem tepsisi: Görev çubuğu düğmesi yok, önünde pencere yok"
  (`listing.md`: no window and no taskbar button).
- One speech bubble per frame. The app shows one bubble at a time across all pets (`SpeechFloor`), and in a
  meeting the reply waits for the greeting to end (`EncounterSession`). The Mac's 3-touch shows two bubbles and two
  pointers, and its 4-meet shows two bubbles. Here, 3-touch shows the petted pet with the pointer resting on it and
  its bubble, and a second pet falling back down after being dropped. 4-meet shows the left pet's greeting only.
- The pointer is the Windows arrow (white, dark outline).

## Listing art

Microsoft's rules, read on 2026-12-09 from "Screenshots and images"
(learn.microsoft.com/windows/apps/publish/publish-your-app/msix/screenshots-and-images, sections "Store logos" and
"Trailers and additional assets"): every image is a PNG of at most 50 MB.

| File (`docs/microsoft-store/art/`) | Slot | Size | Rules followed |
|---|---|---|---|
| `poster-1440x2160-<lang>.png` | Store logos > 2:3 Poster art | 1440 × 2160 (720 × 1080 also allowed) | May carry the app name, 4.5:1 contrast; the Store may overlay text on the bottom third, so the name, the line and the pet stay above y = 1440. |
| `box-2160x2160-<lang>.png` | Store logos > 1:1 Box art | 2160 × 2160 (1080 × 1080 also allowed) | Same bottom-third rule. |
| `tile-300x300.png` | Store logos > 1:1 App tile icon | 300 × 300 | Used instead of the package's icon. `assets/app-logo.png` resampled by `sips`, nothing redrawn; transparent corners kept. |
| `super-hero-3840x2160.png` | Trailers and additional assets > 16:9 Super hero art | 3840 × 2160 (1920 × 1080 also allowed) | No title or other text, nothing key in the bottom third, the subject in the centre, no app UI, no device imagery. |

Poster and box art: the indigo background and grid of the screenshots, "Miploo" in Pixelify Sans bold, one line
(`COPY.<lang>.art.line`, the 1-hero headline as one line) in the body font, and the sample dog at 5× with its "hi"
greeting bubble at 7× (whole-number scales, nearest neighbour), standing on a soft light. The super hero art has the
cat and the dog meeting on the indigo field at 6×, without a bubble because a bubble is text.

Skipped: the Xbox images (branded key art, titled hero art, promotional square), the 2:1 Holographic image and the
trailers with their thumbnails. Miploo is not published to Xbox or HoloLens and has no trailer.

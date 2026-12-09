# Tour card art fixtures

Drawn on macOS by the Mac app's own tour card code, for `TourCardArtTests`: each PNG must equal the C# drawing
RGBA-exact.

## Remaking them

Run `generator/generate.sh` on a Mac with `swiftc` (Xcode or the Command Line Tools). Remake them whenever the Mac's
`TourCardArt.swift`, `TourCardContent.swift` (its `paint`), `BubbleText.swift` or `PixelifySans.ttf` change. The script:

- builds `generator/main.swift` with the unmodified `Sources/ScreenPet/TourCardArt.swift`, `BubbleText.swift`,
  `BubbleArt.swift` and `BubbleView.swift`;
- replaces every PNG and `cases.json` here.

The generator is not built by dotnet (the test project excludes `generator/**`) or by the Swift package (its targets
are under `Sources/`). `main.swift` stubs `AppResources.url` to the resources folder, registers the pixel font for the
process as the app does, and checks that `PixelFont.shared` is `PixelifySans-Regular`. The font is read from
`Sources/ScreenPet/Resources`; it is never copied here (the Windows app embeds the same file by a link, as for the
bubbles).

## What is here

- **`card-<width>x<bodyHeight>-tail<tailX>`**: `TourCardArt.card(width:bodyHeight:tailX:)`. It covers tails inside,
  at and past both clamps, a negative tail, narrow cards whose clamps cross, and bodies shorter than the stepped corners
  (5, 9 and 10 rows, and 2 and 1). The 172 × 40 card with its tail at 86 is written at scales 1–6; the others at 1 and
  3.
- **`paw`, `paw-clipped`, `badge`, `badge-clipped`, `rule`**: `drawPaw`, `drawBadge` and `drawRule` on small clear
  canvases, the clipped ones partly off the canvas.
- **`layer-en`, `layer-tr`**: the whole pixel layer as `TourCardContent.paint(tailX:backing:)` draws it, with the same
  calls in the same order: the card, the paw, the rules, the number squares, then the title in the pixel font and the
  step digits in paper. It uses given rows, because on the Mac the rows come from the system-font layout, which
  Windows does itself (`TourCardLayout`, tested on its own). Scales 1–6.

The scale is device pixels per card pixel. The Mac's own scales are 2, 4 and 6 (`TourCardArt.unit` × backing 1, 2 and
3). Windows uses round-half-up(2 × display scale): 2, 3, 4, 5 and 6. `PixelCanvas.image(scale:)` and
`BubbleText(scale:)` take any whole scale, so 1, 3 and 5 come from the same calls.

`cases.json` holds the art's constants (tail height, unit, badge and paw sizes, colours) and, for each case, its kind,
its parameters and its files. The PNGs are 8-bit palette images with a tRNS chunk, written and read back byte for byte
as for the bubbles.

The tails on the other three sides (Windows only: the card points at the taskbar) have no Mac counterpart. The tests
check them against the top card turned, coloured by the Mac's rule.

# Bubble parity fixtures

Rendered on macOS by the Mac app's own bubble code, for `BubbleParityTests` (each PNG must equal the C# render
RGBA-exact; the sizes and advances in `cases.json` must match exactly).

Produced 2026-12-08 by a scratch generator (`main.swift`, not kept in the repository) built with

    swiftc -O -o gen main.swift Sources/ScreenPet/BubbleArt.swift Sources/ScreenPet/BubbleText.swift BubbleView.swift
    ./gen Sources/ScreenPet/Resources <out>

`BubbleArt.swift` and `BubbleText.swift` are compiled unmodified. `BubbleView.swift` is a copy whose only change is
`private func textOrigin` → `func textOrigin`, so the generator can place the text at scale 1 (the app's smallest
scale is 2). `main.swift` stubs `AppResources.url` to the resources folder, registers `PixelifySans.ttf` for the
process (`CTFontManagerRegisterFontsForURL(.process)`, as the app), checks that `PixelFont.shared` is
`PixelifySans-Regular`, and writes:

- `<name>@1.png`: `BubbleArt.image(scale: 1)` with `BubbleText(scale: 1).draw` at `BubbleDrawing.textOrigin`, in
  the art's ink colour: one image pixel per bubble pixel.
- `<name>@2.png`, `<name>@4.png`: `BubbleDrawing.image(art:text:backing:)` at backing 1 and 2 (the Mac's real
  scales), stage `.text(visible:)`, the width from `BubbleText(scale:)` at that scale as in `PetController`.
- `<name>-popin@2.png`, `<name>-popin@4.png`: the same call, stage `.popIn`.
- `cases.json`: the art's metrics and `capHeight`, and per case the text, requested and clamped tail x
  (`tailCentred`: the tail was centred, `(width − tailWidth) / 2`, at each scale's own width), visible
  characters, bubble width/height (bubble pixels), ink width and advance (font pixels), the bubble and ink widths of
  the layout at scales 1–4 (`widths`, `inkWidths`: the app sizes a bubble from the layout at the device scale, and a
  half-pixel detail can widen it, see `slash`), character count and
  `canDraw` (`CTFontCopyCharacterSet`, as `PetController.canDraw`).
- `charset.txt`: every scalar in `CTFontCopyCharacterSet` of the font (hex, one per line).

To regenerate, rebuild the generator from those sources and replace every file here.

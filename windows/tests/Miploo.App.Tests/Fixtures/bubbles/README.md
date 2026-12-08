# Bubble parity fixtures

Rendered on macOS by the Mac app's own bubble code, for `BubbleParityTests`: each PNG must equal the C# render
RGBA-exact, and the sizes and advances in `cases.json` must match exactly.

## Remaking them

Run `generator/generate.sh` on a Mac with `swiftc` (Xcode or the Command Line Tools). Remake them whenever
`Sources/ScreenPet/Resources/bubble.png`, `PixelifySans.ttf` or the Mac's `BubbleArt.swift`, `BubbleText.swift` or
`BubbleView.swift` change. The script:

- builds `generator/main.swift` with the unmodified `Sources/ScreenPet/BubbleArt.swift` and `BubbleText.swift`;
- builds it with a temporary copy of `BubbleView.swift` whose only change is `private func textOrigin` → `func
  textOrigin`. The script checks that exactly one line changed. The change is needed to place the text at the
  scales the Mac's `BubbleDrawing.image` cannot make;
- replaces every PNG, `cases.json` and `charset.txt` here.

The generator is not built by dotnet (the test project excludes `generator/**`) or by the Swift package (its targets
are under `Sources/`).

`main.swift` stubs `AppResources.url` to the resources folder. It registers the font for the process, as the app
does, and checks that `PixelFont.shared` is `PixelifySans-Regular`.

## What is here

Cases:

- **Named cases** (52): short lines, 26-character lines, every Turkish letter, punctuation, `{name}` lines, curly
  quotes, a slash line, combining marks, undrawable emoji and CJK, tail positions from −50 to 1000, and partial
  reveals.
- **`charset-01` … `charset-22`**: every scalar of the font's character set (`CTFontCopyCharacterSet`, 582) in
  order, cut into lines of at most 26 characters, with none left out. Any of them can reach a bubble through a pet's
  name. The Mac draws all of them; tab, line feed, carriage return and U+2028/U+2029 come out as the space glyph.

Images:

- `<name>@<scale>.png` for scales 1–6, where the scale is device pixels per bubble pixel:
  - **2, 4 and 6** are written from `BubbleDrawing.image(art:text:backing:)` at backing 1, 2 and 3, the Mac's own
    function.
  - **1, 3 and 5** cannot come from that function, because its scale is 2 × backing and backing is a whole number.
    They are made from the same calls as its `.text` branch: `BubbleArt.image(scale:)`, then
    `BubbleText(scale:).draw` at `BubbleDrawing.textOrigin`, in the ink colour.
  - For every case at 2, 4 and 6, the generator checks that this composition equals `BubbleDrawing.image`
    byte for byte.
  - Windows uses 3 (125 % and 150 %) and 5 (250 %).
- `<name>-popin@<scale>.png` at 2, 4 and 6: stage `.popIn` of `BubbleDrawing.image`. The pop-in's arithmetic lives
  only inside that function, so there are no Mac pop-ins at 1, 3 or 5.

The PNGs are 8-bit palette images with a tRNS chunk. Every pixel is fully opaque or fully clear, with fewer than 256
colours. The generator reads each one back with ImageIO and compares every byte.

`cases.json` holds the art's metrics and `capHeight`. For each case it holds:

- the text;
- the requested tail x and the clamped tail x. `tailCentred` means the tail sits at `(width − tailWidth) / 2`,
  using each scale's own width;
- the number of visible characters;
- the width and height at scale 1, in bubble pixels;
- the bubble widths and ink widths at every scale (`widths`, `inkWidths`). The app sizes a bubble from the layout
  at the device scale, and a half-pixel detail can widen it (see `slash`);
- the ink width and advance at scale 1, in font pixels;
- the character count;
- `canDraw`, from `CTFontCopyCharacterSet`, as in `PetController.canDraw`.

`charset.txt` lists every scalar in `CTFontCopyCharacterSet` (hex, one per line).

#!/usr/bin/env bash
# Derives the bundled sample pet (the first-run tour's guide, "Boncuk") from the owner's grid sheet.
#
# Usage: scripts/derive-sample-pet.sh
#   reads  Tests/ScreenPetCoreTests/Fixtures/sample-grid8.png
#   writes Sources/ScreenPet/Resources/sample-pet.webp
#
# The app imports the bundled sheet on first launch with the same grid import a user's sheet goes through
# (GridSheetProcessor + GridImporter, as `screenpet-cli import-sheet` and the import window use), so the sample is
# exactly what a user import of this sheet produces. The sheet must add at most 1 MB to the app, and the original
# PNG is 2.5 MB, so it is re-encoded in two steps that the import cannot tell apart from the original:
#   1. every pixel the keyer treats as background (min(r, b) - g >= 70, ChromaKey's default threshold) becomes
#      pure #FF00FF, so the noisy magenta compresses to almost nothing; the pet's pixels are untouched;
#   2. WebP near-lossless (level 60): the pet's pixels move by a few levels at most, no chroma subsampling, so the
#      magenta never bleeds into the fur.
# Then the result is imported with the debug CLI into a scratch folder, and the script fails unless all eight
# actions are saved with six frames each.
#
# Needs: swift, cwebp (Homebrew `webp`). Writes nothing outside the output file and a temporary folder.
set -euo pipefail

die() {
    printf 'derive-sample-pet: %s\n' "$1" >&2
    exit 1
}

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SOURCE="$REPO_ROOT/Tests/ScreenPetCoreTests/Fixtures/sample-grid8.png"
OUTPUT="$REPO_ROOT/Sources/ScreenPet/Resources/sample-pet.webp"
MAX_BYTES=1000000

command -v swift >/dev/null 2>&1 || die "required tool 'swift' not found"
command -v cwebp >/dev/null 2>&1 || die "required tool 'cwebp' not found (brew install webp)"
[[ -f "$SOURCE" ]] || die "missing source sheet $SOURCE"

WORK_DIR="$(mktemp -d)"
trap 'rm -rf "$WORK_DIR"' EXIT

cat > "$WORK_DIR/flatten.swift" <<'SWIFT'
import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers

// Usage: flatten.swift <in.png> <out.png> — background pixels become pure magenta; the rest is copied.
let arguments = CommandLine.arguments
guard arguments.count == 3,
      let source = CGImageSourceCreateWithURL(URL(fileURLWithPath: arguments[1]) as CFURL, nil),
      let image = CGImageSourceCreateImageAtIndex(source, 0, nil),
      let space = CGColorSpace(name: CGColorSpace.sRGB) else {
    FileHandle.standardError.write(Data("flatten: cannot read \(arguments.dropFirst().first ?? "")\n".utf8))
    exit(1)
}
let width = image.width, height = image.height
var pixels = [UInt8](repeating: 0, count: width * height * 4)
let written: CGImage? = pixels.withUnsafeMutableBytes { buffer in
    guard let context = CGContext(data: buffer.baseAddress, width: width, height: height, bitsPerComponent: 8,
                                  bytesPerRow: width * 4, space: space,
                                  bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
    context.interpolationQuality = .none
    context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
    let bytes = buffer.bindMemory(to: UInt8.self)
    for p in stride(from: 0, to: bytes.count, by: 4) {
        let r = Int(bytes[p]), g = Int(bytes[p + 1]), b = Int(bytes[p + 2])
        if min(r, b) - g >= 70 || bytes[p + 3] < 128 {
            bytes[p] = 255; bytes[p + 1] = 0; bytes[p + 2] = 255; bytes[p + 3] = 255
        }
    }
    return context.makeImage()
}
guard let flat = written,
      let destination = CGImageDestinationCreateWithURL(URL(fileURLWithPath: arguments[2]) as CFURL,
                                                        UTType.png.identifier as CFString, 1, nil) else {
    FileHandle.standardError.write(Data("flatten: cannot write \(arguments[2])\n".utf8))
    exit(1)
}
CGImageDestinationAddImage(destination, flat, nil)
guard CGImageDestinationFinalize(destination) else { exit(1) }
SWIFT

echo "==> Flattening the magenta background"
swift "$WORK_DIR/flatten.swift" "$SOURCE" "$WORK_DIR/flat.png"

echo "==> Encoding WebP (near-lossless 60) with cwebp $(cwebp -version | head -n 1)"
cwebp -quiet -near_lossless 60 -z 9 -metadata none "$WORK_DIR/flat.png" -o "$WORK_DIR/sample-pet.webp"

bytes="$(stat -f %z "$WORK_DIR/sample-pet.webp")"
(( bytes <= MAX_BYTES )) || die "encoded sheet is $bytes bytes, over the $MAX_BYTES byte budget"

echo "==> Checking it with the CLI's own grid import"
swift build --package-path "$REPO_ROOT" --product screenpet-cli >/dev/null
CLI="$(swift build --package-path "$REPO_ROOT" --show-bin-path)/screenpet-cli"
"$CLI" import-sheet "$WORK_DIR/sample-pet.webp" --root "$WORK_DIR/pet" > "$WORK_DIR/import.log"
# One JSON object per action; read the fields by name (plutil), not by their order in the line.
saved=0
while IFS= read -r line; do
  [[ "$(plutil -extract saved raw -o - - <<<"$line" 2>/dev/null)" == true ]] || continue
  [[ "$(plutil -extract frames raw -o - - <<<"$line" 2>/dev/null)" == 6 ]] || continue
  saved=$((saved + 1))
done < "$WORK_DIR/import.log"
[[ "$saved" == 8 ]] || die "expected 8 actions with 6 frames each, got: $(cat "$WORK_DIR/import.log")"

cp "$WORK_DIR/sample-pet.webp" "$OUTPUT"
echo "==> Done: $OUTPUT ($bytes bytes; 8 actions, 6 frames each)"

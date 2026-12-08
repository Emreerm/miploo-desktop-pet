#!/bin/sh
# Remakes the bubble parity fixtures (Fixtures/bubbles) from the Mac app's own bubble code. macOS only (Core Text,
# Core Graphics, AppKit); needs swiftc (Xcode or the Command Line Tools). Run from anywhere:
#
#     windows/tests/Miploo.App.Tests/Fixtures/bubbles/generator/generate.sh
#
# Compiles Sources/ScreenPet/BubbleArt.swift and BubbleText.swift unmodified, and a temporary copy of
# Sources/ScreenPet/BubbleView.swift with one access change (`private func textOrigin` -> `func textOrigin`, so the
# generator can place the text at scales the Mac's BubbleDrawing.image cannot make: 1, 3 and 5). Writes every PNG,
# cases.json and charset.txt into Fixtures/bubbles, replacing the old ones. Nothing here is built by dotnet or by
# the Swift package (Package.swift's targets are under Sources/).
set -eu
here=$(cd "$(dirname "$0")" && pwd)
fixtures=$(dirname "$here")
repo=$(cd "$here/../../../../../.." && pwd)
sources="$repo/Sources/ScreenPet"
work=$(mktemp -d "${TMPDIR:-/tmp}/bubble-fixtures.XXXXXX")
trap 'rm -rf "$work"' EXIT

sed 's/^    private func textOrigin(/    func textOrigin(/' "$sources/BubbleView.swift" > "$work/BubbleView.swift"
changed=$(diff "$sources/BubbleView.swift" "$work/BubbleView.swift" | grep -c '^>' || true)
if [ "$changed" != 1 ]; then
    echo "expected exactly one changed line in the BubbleView.swift copy, got $changed" >&2
    exit 1
fi

swiftc -O -o "$work/gen" "$here/main.swift" "$sources/BubbleArt.swift" "$sources/BubbleText.swift" \
    "$work/BubbleView.swift"
mkdir "$work/out"
"$work/gen" "$sources/Resources" "$work/out"

rm -f "$fixtures"/*.png "$fixtures/cases.json" "$fixtures/charset.txt"
cp "$work/out"/* "$fixtures/"
echo "fixtures written to $fixtures: $(ls "$work/out" | wc -l | tr -d ' ') files, $(du -sh "$fixtures" | cut -f1)"

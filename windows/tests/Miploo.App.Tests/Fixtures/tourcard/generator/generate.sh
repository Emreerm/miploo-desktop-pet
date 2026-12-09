#!/bin/sh
# Remakes the tour card art fixtures (Fixtures/tourcard) from the Mac app's own drawing code. macOS only (Core Text,
# Core Graphics, AppKit); needs swiftc (Xcode or the Command Line Tools). Run from anywhere:
#
#     windows/tests/Miploo.App.Tests/Fixtures/tourcard/generator/generate.sh
#
# Compiles Sources/ScreenPet/TourCardArt.swift, BubbleText.swift, BubbleArt.swift and BubbleView.swift unmodified with
# main.swift, and writes every PNG and cases.json into Fixtures/tourcard, replacing the old ones. Nothing here is built
# by dotnet (the test project excludes generator/**) or by the Swift package (Package.swift's targets are under
# Sources/).
set -eu
here=$(cd "$(dirname "$0")" && pwd)
fixtures=$(dirname "$here")
repo=$(cd "$here/../../../../../.." && pwd)
sources="$repo/Sources/ScreenPet"
work=$(mktemp -d "${TMPDIR:-/tmp}/tourcard-fixtures.XXXXXX")
trap 'rm -rf "$work"' EXIT

swiftc -O -o "$work/gen" "$here/main.swift" "$sources/TourCardArt.swift" "$sources/BubbleText.swift" \
    "$sources/BubbleArt.swift" "$sources/BubbleView.swift"
mkdir "$work/out"
"$work/gen" "$sources/Resources" "$work/out"

rm -f "$fixtures"/*.png "$fixtures/cases.json"
cp "$work/out"/* "$fixtures/"
echo "fixtures written to $fixtures: $(ls "$work/out" | wc -l | tr -d ' ') files, $(du -sh "$fixtures" | cut -f1)"

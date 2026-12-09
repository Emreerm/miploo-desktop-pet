#!/bin/sh
# Renders the ten Microsoft Store screenshots (2880 x 1800 PNG) with headless Chrome into ../en and ../tr, and the
# Store listing art into docs/microsoft-store/art (poster and box art per language, super hero art, 300 x 300 tile).
# Usage: sh docs/microsoft-store/screenshots/src/render.sh   (CHROME=/path/to/chrome to use another browser binary)
set -eu
SRC=$(cd "$(dirname "$0")" && pwd)
OUT=$(dirname "$SRC")
ART=$(dirname "$OUT")/art
REPO=$(cd "$SRC/../../../.." && pwd)
CHROME=${CHROME:-"/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"}
if [ ! -x "$CHROME" ]; then
  echo "Chrome not found at $CHROME; set CHROME=..." >&2
  exit 1
fi
PROFILE=$(mktemp -d)
trap 'rm -rf "$PROFILE"' EXIT
for lang in en tr; do
  mkdir -p "$OUT/$lang"
  for frame in 1-hero 2-make 3-touch 4-meet 5-quiet; do
    "$CHROME" --headless=new --disable-gpu --hide-scrollbars --no-first-run --no-default-browser-check \
      --user-data-dir="$PROFILE" --allow-file-access-from-files --force-device-scale-factor=1 \
      --window-size=2880,1800 --virtual-time-budget=4000 --default-background-color=1d1268ff \
      --screenshot="$OUT/$lang/$frame.png" "file://$SRC/frames.html?frame=$frame&lang=$lang" 2>/dev/null
    echo "$lang/$frame.png"
  done
done

# Listing art: shot(file, width, height, query).
shot() {
  "$CHROME" --headless=new --disable-gpu --hide-scrollbars --no-first-run --no-default-browser-check \
    --user-data-dir="$PROFILE" --allow-file-access-from-files --force-device-scale-factor=1 \
    --window-size="$2,$3" --virtual-time-budget=4000 --default-background-color=1d1268ff \
    --screenshot="$ART/$1" "file://$SRC/art.html?$4" 2>/dev/null
  echo "art/$1"
}
mkdir -p "$ART"
for lang in en tr; do
  shot "poster-1440x2160-$lang.png" 1440 2160 "art=poster&lang=$lang"
  shot "box-2160x2160-$lang.png" 2160 2160 "art=box&lang=$lang"
done
shot "super-hero-3840x2160.png" 3840 2160 "art=hero"
# App tile icon: assets/app-logo.png (1024 x 1024) resampled to 300 x 300, nothing redrawn. Uses macOS sips.
sips -z 300 300 "$REPO/assets/app-logo.png" --out "$ART/tile-300x300.png" >/dev/null
echo "art/tile-300x300.png"

#!/bin/sh
# Renders the ten Microsoft Store screenshots (2880 x 1800 PNG) with headless Chrome into ../en and ../tr.
# Usage: sh docs/microsoft-store/screenshots/src/render.sh   (CHROME=/path/to/chrome to use another browser binary)
set -eu
SRC=$(cd "$(dirname "$0")" && pwd)
OUT=$(dirname "$SRC")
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

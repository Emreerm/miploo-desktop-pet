#!/usr/bin/env bash
# Builds dist/Miploo.app (universal arm64 + x86_64) from the Swift package.
#
# Environment:
#   OUT_DIR        Folder that receives Miploo.app (default: dist/ in the repository).
#   VERSION        Bundle version (default 0.1.0).
#   SIGN_IDENTITY  Code signing identity, e.g. "Developer ID Application: …".
#                  When set, binaries and bundle are signed with the hardened
#                  runtime and a secure timestamp. When unset, ad-hoc signed.
set -euo pipefail

die() {
    printf 'build-app: %s\n' "$1" >&2
    exit 1
}

require_tool() {
    command -v "$1" >/dev/null 2>&1 || die "required tool '$1' not found"
}

for tool in swift sips iconutil codesign plutil lipo; do
    require_tool "$tool"
done

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VERSION="${VERSION:-0.1.0}"
SIGN_IDENTITY="${SIGN_IDENTITY:-}"

[[ "$VERSION" =~ ^[0-9]+(\.[0-9]+){0,2}$ ]] || die "VERSION must look like 1.2.3, got '$VERSION'"

ICON_SOURCE="$REPO_ROOT/assets/app-logo.png"
PLIST_TEMPLATE="$REPO_ROOT/scripts/Info.plist"
DIST="${OUT_DIR:-$REPO_ROOT/dist}"
RESOURCES_SOURCE="$REPO_ROOT/Sources/ScreenPet/Resources"
APP="$DIST/Miploo.app"
CONTENTS="$APP/Contents"
# Helper first: signing the main executable seals the bundle, which needs the helper signed.
BINARIES=("screenpet-cli" "ScreenPet")

[[ -f "$ICON_SOURCE" ]] || die "missing icon source $ICON_SOURCE"
[[ -f "$PLIST_TEMPLATE" ]] || die "missing Info.plist template $PLIST_TEMPLATE"
for resource in bubble.png PixelifySans.ttf OFL.txt sample-pet.webp; do
    [[ -f "$RESOURCES_SOURCE/$resource" ]] || die "missing app resource $RESOURCES_SOURCE/$resource"
done

echo "==> Building release binaries (arm64 + x86_64)"
swift build --package-path "$REPO_ROOT" -c release --arch arm64 --arch x86_64
BIN_DIR="$(swift build --package-path "$REPO_ROOT" -c release --arch arm64 --arch x86_64 --show-bin-path)"

for binary in "${BINARIES[@]}"; do
    [[ -x "$BIN_DIR/$binary" ]] || die "build product $BIN_DIR/$binary not found"
done

echo "==> Assembling $APP"
rm -rf "$APP"
mkdir -p "$CONTENTS/MacOS" "$CONTENTS/Resources"
for binary in "${BINARIES[@]}"; do
    cp "$BIN_DIR/$binary" "$CONTENTS/MacOS/$binary"
done

sed "s/__VERSION__/$VERSION/g" "$PLIST_TEMPLATE" > "$CONTENTS/Info.plist"
plutil -lint "$CONTENTS/Info.plist" >/dev/null || die "generated Info.plist is invalid"
printf 'APPL????' > "$CONTENTS/PkgInfo"

echo "==> Copying app resources (speech bubble, font and its license, sample pet)"
# Flat in Contents/Resources/, where AppResources looks first.
cp -R "$RESOURCES_SOURCE"/* "$CONTENTS/Resources/"

echo "==> Generating AppIcon.icns"
WORK_DIR="$(mktemp -d)"
trap 'rm -rf "$WORK_DIR"' EXIT
SQUARE="$WORK_DIR/square.png"
ICONSET="$WORK_DIR/AppIcon.iconset"
mkdir -p "$ICONSET"

width="$(sips -g pixelWidth "$ICON_SOURCE" | awk '/pixelWidth/ {print $2}')"
height="$(sips -g pixelHeight "$ICON_SOURCE" | awk '/pixelHeight/ {print $2}')"
[[ -n "$width" && -n "$height" ]] || die "cannot read icon dimensions"
side=$(( width > height ? width : height ))
# Pad to a centered square canvas (no stretching), then scale down. sips fills the
# padding with transparent pixels when the source has an alpha channel.
sips --padToHeightWidth "$side" "$side" "$ICON_SOURCE" --out "$SQUARE" >/dev/null

for size in 16 32 128 256 512; do
    sips -z "$size" "$size" "$SQUARE" --out "$ICONSET/icon_${size}x${size}.png" >/dev/null
    double=$(( size * 2 ))
    sips -z "$double" "$double" "$SQUARE" --out "$ICONSET/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$CONTENTS/Resources/AppIcon.icns"

echo "==> Signing"
if [[ -n "$SIGN_IDENTITY" ]]; then
    for binary in "${BINARIES[@]}"; do
        codesign --force --options runtime --timestamp --sign "$SIGN_IDENTITY" "$CONTENTS/MacOS/$binary"
    done
    codesign --force --options runtime --timestamp --sign "$SIGN_IDENTITY" "$APP"
else
    echo "    SIGN_IDENTITY not set: ad-hoc signing"
    for binary in "${BINARIES[@]}"; do
        codesign --force --sign - "$CONTENTS/MacOS/$binary"
    done
    codesign --force --sign - "$APP"
fi
codesign --verify --deep --strict "$APP" || die "signature verification failed"

echo "==> Done: $APP (version $VERSION)"
# The app was called ScreenPet.app before; this script never deletes a copy it did not just build.
if [[ -e "$DIST/ScreenPet.app" ]]; then
    echo "    Note: $DIST/ScreenPet.app is an older build under the previous name; open $APP instead."
fi

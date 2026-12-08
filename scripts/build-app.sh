#!/usr/bin/env bash
# Builds dist/Miploo.app (universal arm64 + x86_64) from the Swift package.
#
# Environment:
#   EDITION        direct (default): the app plus screenpet-cli, for GitHub releases.
#                  store: the sandboxed Mac App Store edition, only the app executable.
#   OUT_DIR        Folder that receives Miploo.app (default: dist/ in the repository).
#   VERSION        Bundle version (default 0.1.0).
#   BUILD          Store edition only: CFBundleVersion, a positive integer (default 1).
#   BUNDLE_ID      Overrides the bundle identifier (default com.emreerim.ScreenPet).
#   PROFILE        Store edition only: provisioning profile copied to
#                  Contents/embedded.provisionprofile.
#   SIGN_IDENTITY  Code signing identity. direct: e.g. "Developer ID Application: …";
#                  store: "Apple Distribution: …" or "3rd Party Mac Developer Application: …".
#                  When set, binaries and bundle are signed with the hardened
#                  runtime and a secure timestamp. When unset, ad-hoc signed.
#                  The store edition is always signed with scripts/Miploo-store.entitlements,
#                  ad-hoc too, so a local build really runs sandboxed. With SIGN_IDENTITY it
#                  needs PROFILE, and the profile's application and team identifiers are
#                  added to a temporary copy of those entitlements for signing.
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
EDITION="${EDITION:-direct}"
VERSION="${VERSION:-0.1.0}"
BUILD="${BUILD:-1}"
BUNDLE_ID="${BUNDLE_ID:-}"
PROFILE="${PROFILE:-}"
SIGN_IDENTITY="${SIGN_IDENTITY:-}"
ENTITLEMENTS="$REPO_ROOT/scripts/Miploo-store.entitlements"

[[ "$EDITION" == "direct" || "$EDITION" == "store" ]] \
    || die "EDITION must be 'direct' or 'store', got '$EDITION'"
[[ "$VERSION" =~ ^[0-9]+(\.[0-9]+){0,2}$ ]] || die "VERSION must look like 1.2.3, got '$VERSION'"
[[ "$EDITION" != "store" || "$BUILD" =~ ^[1-9][0-9]*$ ]] || die "BUILD must be a positive integer, got '$BUILD'"
if [[ -n "$BUNDLE_ID" ]]; then
    [[ "$BUNDLE_ID" =~ ^[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+$ ]] \
        || die "BUNDLE_ID must look like com.example.App, got '$BUNDLE_ID'"
fi

is_store_identity() {
    [[ "$1" == Apple\ Distribution* || "$1" == 3rd\ Party\ Mac\ Developer\ Application* ]]
}

if [[ "$EDITION" == "store" ]]; then
    [[ -f "$ENTITLEMENTS" ]] || die "missing store entitlements $ENTITLEMENTS"
    if [[ -n "$SIGN_IDENTITY" ]] && ! is_store_identity "$SIGN_IDENTITY"; then
        die "the store edition needs an 'Apple Distribution' or '3rd Party Mac Developer Application' identity, got '$SIGN_IDENTITY'"
    fi
    if [[ -n "$PROFILE" ]]; then
        [[ -f "$PROFILE" && -r "$PROFILE" ]] || die "PROFILE is not a readable file: '$PROFILE'"
    fi
    # Without the profile's identifiers in the signature the build cannot be uploaded.
    [[ -z "$SIGN_IDENTITY" || -n "$PROFILE" ]] \
        || die "a store build signed with '$SIGN_IDENTITY' needs PROFILE (the Mac App Store provisioning profile)"
    # The helper is not part of the store edition: the sandboxed app ships alone.
    BINARIES=("ScreenPet")
else
    if [[ -n "$SIGN_IDENTITY" ]] && is_store_identity "$SIGN_IDENTITY"; then
        die "'$SIGN_IDENTITY' is an App Store identity; the direct edition needs e.g. a 'Developer ID Application' identity (or EDITION=store)"
    fi
    [[ -z "$PROFILE" ]] || die "PROFILE is only used by the store edition (EDITION=store)"
    # Helper first: signing the main executable seals the bundle, which needs the helper signed.
    BINARIES=("screenpet-cli" "ScreenPet")
fi

ICON_SOURCE="$REPO_ROOT/assets/app-logo.png"
PLIST_TEMPLATE="$REPO_ROOT/scripts/Info.plist"
DIST="${OUT_DIR:-$REPO_ROOT/dist}"
RESOURCES_SOURCE="$REPO_ROOT/Sources/ScreenPet/Resources"
APP="$DIST/Miploo.app"
CONTENTS="$APP/Contents"

[[ -f "$ICON_SOURCE" ]] || die "missing icon source $ICON_SOURCE"
[[ -f "$PLIST_TEMPLATE" ]] || die "missing Info.plist template $PLIST_TEMPLATE"
for resource in bubble.png PixelifySans.ttf OFL.txt sample-pet.webp PrivacyInfo.xcprivacy; do
    [[ -f "$RESOURCES_SOURCE/$resource" ]] || die "missing app resource $RESOURCES_SOURCE/$resource"
done

WORK_DIR="$(mktemp -d)"
trap 'rm -rf "$WORK_DIR"' EXIT

# Reads the application and team identifiers from a decoded provisioning profile,
# checks them against the bundle id, and writes the signing entitlements:
# the repository's two keys plus those identifiers.
# Usage: merge_profile_identifiers <decoded-profile.plist> <bundle-id> <out.entitlements>
merge_profile_identifiers() {
    local decoded="$1" bundle_id="$2" out="$3" app_id team_id
    app_id="$(/usr/libexec/PlistBuddy -c 'Print :Entitlements:com.apple.application-identifier' "$decoded" 2>/dev/null)" \
        || die "PROFILE has no com.apple.application-identifier entitlement; is it a Mac App Store profile?"
    team_id="$(/usr/libexec/PlistBuddy -c 'Print :Entitlements:com.apple.developer.team-identifier' "$decoded" 2>/dev/null)" \
        || die "PROFILE has no com.apple.developer.team-identifier entitlement; is it a Mac App Store profile?"
    [[ -n "$team_id" && "$app_id" == "$team_id.$bundle_id" ]] \
        || die "PROFILE is for '$app_id', but this build is '$team_id.$bundle_id'; use the profile for $bundle_id (or unset BUNDLE_ID)"
    cp "$ENTITLEMENTS" "$out"
    /usr/libexec/PlistBuddy -c "Add :com.apple.application-identifier string $app_id" "$out" >/dev/null
    /usr/libexec/PlistBuddy -c "Add :com.apple.developer.team-identifier string $team_id" "$out" >/dev/null
    plutil -lint "$out" >/dev/null || die "generated signing entitlements are invalid"
}

SIGN_ENTITLEMENTS="$ENTITLEMENTS"
if [[ "$EDITION" == "store" && -n "$SIGN_IDENTITY" ]]; then
    require_tool security
    echo "==> Reading the application identifier from PROFILE"
    security cms -D -i "$PROFILE" > "$WORK_DIR/profile.plist" 2>/dev/null \
        || die "cannot decode PROFILE '$PROFILE' (security cms -D failed)"
    BUILT_BUNDLE_ID="${BUNDLE_ID:-$(/usr/libexec/PlistBuddy -c 'Print :CFBundleIdentifier' "$PLIST_TEMPLATE")}"
    SIGN_ENTITLEMENTS="$WORK_DIR/store.entitlements"
    merge_profile_identifiers "$WORK_DIR/profile.plist" "$BUILT_BUNDLE_ID" "$SIGN_ENTITLEMENTS"
fi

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
if [[ -n "$BUNDLE_ID" ]]; then
    plutil -replace CFBundleIdentifier -string "$BUNDLE_ID" "$CONTENTS/Info.plist"
fi
if [[ "$EDITION" == "store" ]]; then
    plutil -replace CFBundleVersion -string "$BUILD" "$CONTENTS/Info.plist"
    plutil -insert ITSAppUsesNonExemptEncryption -bool NO "$CONTENTS/Info.plist"
fi
plutil -lint "$CONTENTS/Info.plist" >/dev/null || die "generated Info.plist is invalid"
printf 'APPL????' > "$CONTENTS/PkgInfo"
if [[ -n "$PROFILE" ]]; then
    # Not cp: a downloaded profile carries com.apple.quarantine, and cp would copy that attribute into the
    # bundle, where App Store Connect rejects it (error 91109).
    cat "$PROFILE" > "$CONTENTS/embedded.provisionprofile"
fi

echo "==> Copying app resources (speech bubble, font and its license, sample pet, privacy manifest)"
# Flat in Contents/Resources/, where AppResources looks first.
cp -R "$RESOURCES_SOURCE"/* "$CONTENTS/Resources/"

echo "==> Generating AppIcon.icns"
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

echo "==> Signing ($EDITION edition)"
SIGN_ARGS=(--force)
if [[ -n "$SIGN_IDENTITY" ]]; then
    SIGN_ARGS+=(--options runtime --timestamp --sign "$SIGN_IDENTITY")
else
    echo "    SIGN_IDENTITY not set: ad-hoc signing"
    SIGN_ARGS+=(--sign -)
fi
if [[ "$EDITION" == "store" ]]; then
    echo "    with the sandbox entitlements"
    SIGN_ARGS+=(--entitlements "$SIGN_ENTITLEMENTS")
fi
for binary in "${BINARIES[@]}"; do
    codesign "${SIGN_ARGS[@]}" "$CONTENTS/MacOS/$binary"
done
codesign "${SIGN_ARGS[@]}" "$APP"
codesign --verify --deep --strict "$APP" || die "signature verification failed"

if [[ "$EDITION" == "store" ]]; then
    echo "==> Done: $APP (store edition, version $VERSION, build $BUILD)"
else
    echo "==> Done: $APP (version $VERSION)"
fi
# The app was called ScreenPet.app before; this script never deletes a copy it did not just build.
if [[ -e "$DIST/ScreenPet.app" ]]; then
    echo "    Note: $DIST/ScreenPet.app is an older build under the previous name; open $APP instead."
fi

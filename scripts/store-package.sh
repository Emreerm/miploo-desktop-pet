#!/usr/bin/env bash
# Builds the sandboxed Mac App Store edition of Miploo.app and wraps it in a signed
# installer package, ready to upload with Transporter. Never uploads anything.
#
# Usage: SIGN_IDENTITY="Apple Distribution: …" \
#          INSTALLER_IDENTITY="3rd Party Mac Developer Installer: …" \
#          PROFILE=/path/to/Miploo.provisionprofile [BUILD=n] \
#          scripts/store-package.sh <version>
#
# SIGN_IDENTITY       An "Apple Distribution" (or "3rd Party Mac Developer Application")
#                     identity from `security find-identity -v -p codesigning`.
# INSTALLER_IDENTITY  A "3rd Party Mac Developer Installer" identity from
#                     `security find-identity -v`.
# PROFILE             The Mac App Store provisioning profile for the bundle id.
# BUILD               CFBundleVersion, a positive integer that grows with every
#                     upload (default 1).
# Certificates and the profile stay outside the repository; this script never copies
# them into it.
set -euo pipefail

die() {
    printf 'store-package: %s\n' "$1" >&2
    exit 1
}

require_tool() {
    command -v "$1" >/dev/null 2>&1 || die "required tool '$1' not found"
}

[[ $# -eq 1 ]] || die "usage: scripts/store-package.sh <version>  (for example 0.1.0)"
VERSION="$1"
[[ "$VERSION" =~ ^[0-9]+\.[0-9]+(\.[0-9]+)?$ ]] || die "version must look like 1.2 or 1.2.3, got '$VERSION'"
BUILD="${BUILD:-1}"
[[ "$BUILD" =~ ^[1-9][0-9]*$ ]] || die "BUILD must be a positive integer, got '$BUILD'"

[[ -n "${SIGN_IDENTITY:-}" ]] || die "SIGN_IDENTITY is not set (an Apple Distribution identity)"
[[ -n "${INSTALLER_IDENTITY:-}" ]] \
    || die "INSTALLER_IDENTITY is not set (a 3rd Party Mac Developer Installer identity)"
[[ -n "${PROFILE:-}" ]] || die "PROFILE is not set (the Mac App Store provisioning profile)"
[[ -z "${BUNDLE_ID:-}" ]] || die "BUNDLE_ID is set to '$BUNDLE_ID'; the store package keeps the real bundle id, so unset BUNDLE_ID first"
[[ "$SIGN_IDENTITY" == Apple\ Distribution* || "$SIGN_IDENTITY" == 3rd\ Party\ Mac\ Developer\ Application* ]] \
    || die "SIGN_IDENTITY must be an 'Apple Distribution' or '3rd Party Mac Developer Application' identity, got '$SIGN_IDENTITY'"
[[ "$INSTALLER_IDENTITY" == 3rd\ Party\ Mac\ Developer\ Installer* ]] \
    || die "INSTALLER_IDENTITY must be a '3rd Party Mac Developer Installer' identity, got '$INSTALLER_IDENTITY'"
[[ -f "$PROFILE" && -r "$PROFILE" ]] || die "PROFILE is not a readable file: '$PROFILE'"

for tool in git swift security codesign productbuild pkgutil; do
    require_tool "$tool"
done

CODESIGN_IDS="$(security find-identity -v -p codesigning)"
grep -qF "\"$SIGN_IDENTITY" <<<"$CODESIGN_IDS" \
    || die "SIGN_IDENTITY '$SIGN_IDENTITY' is not a valid code signing identity in the keychain"
ALL_IDS="$(security find-identity -v)"
grep -qF "\"$INSTALLER_IDENTITY" <<<"$ALL_IDS" \
    || die "INSTALLER_IDENTITY '$INSTALLER_IDENTITY' is not a valid identity in the keychain"

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DIST="$REPO_ROOT/dist"
APP="$DIST/Miploo.app"
PKG="$DIST/Miploo-$VERSION.pkg"

cd "$REPO_ROOT"

# The uploaded build must come from exactly a commit that is pushed.
echo "==> Checking that the working tree is clean and pushed"
[[ -z "$(git status --porcelain)" ]] \
    || die "working tree has uncommitted or untracked changes; commit or remove them first"
git rev-parse --abbrev-ref --symbolic-full-name '@{u}' >/dev/null 2>&1 \
    || die "current branch has no upstream; push it with 'git push -u' first"
git fetch --quiet || die "git fetch failed; cannot check that HEAD is pushed"
COMMIT="$(git rev-parse HEAD)"
[[ "$COMMIT" == "$(git rev-parse '@{u}')" ]] \
    || die "HEAD ($COMMIT) is not the same as its upstream; push or pull first"

echo "==> Running tests"
swift build
swift test

echo "==> Building the store edition $VERSION ($BUILD) from $COMMIT"
EDITION=store OUT_DIR="$DIST" VERSION="$VERSION" BUILD="$BUILD" \
    SIGN_IDENTITY="$SIGN_IDENTITY" PROFILE="$PROFILE" "$REPO_ROOT/scripts/build-app.sh"

echo "==> Checking the signed entitlements"
SIGNED_ENTITLEMENTS="$(codesign -d --entitlements - --xml "$APP" 2>/dev/null)" \
    || die "cannot read the entitlements of $APP"
for key in com.apple.security.app-sandbox com.apple.security.files.user-selected.read-only \
    com.apple.application-identifier com.apple.developer.team-identifier; do
    grep -qF "<key>$key</key>" <<<"$SIGNED_ENTITLEMENTS" || die "$APP is signed without the $key entitlement"
done

if xattr -r "$APP" 2>/dev/null | grep -q "com.apple.quarantine"; then
    die "$APP contains files with the com.apple.quarantine attribute; App Store Connect rejects them"
fi

echo "==> Packaging $PKG"
rm -f "$PKG"
productbuild --component "$APP" /Applications --sign "$INSTALLER_IDENTITY" "$PKG"

echo "==> Checking the package signature"
pkgutil --check-signature "$PKG"

echo "==> Done: $PKG"
echo "    Next step (manual): open Transporter, sign in with the App Store Connect account,"
echo "    add $PKG and press Deliver. This script never uploads anything."
echo "    Note: dist/Miploo.app is now the sandboxed store edition (its own container, no pets of the direct edition)."

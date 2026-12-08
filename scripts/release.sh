#!/usr/bin/env bash
# Builds, signs, notarizes and publishes Miploo.app as a GitHub release.
#
# Usage: SIGN_IDENTITY="Developer ID Application: …" NOTARY_PROFILE=screenpet-notary \
#          scripts/release.sh <version>
#
# SIGN_IDENTITY   A "Developer ID Application" identity from
#                 `security find-identity -v -p codesigning`.
# NOTARY_PROFILE  A keychain profile created once with
#                 `xcrun notarytool store-credentials <name>`.
# Credentials stay in the keychain; this script never reads or prints them.
set -euo pipefail

die() {
    printf 'release: %s\n' "$1" >&2
    exit 1
}

require_tool() {
    command -v "$1" >/dev/null 2>&1 || die "required tool '$1' not found"
}

[[ $# -eq 1 ]] || die "usage: scripts/release.sh <version>  (for example 0.1.0)"
VERSION="$1"
[[ "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "version must look like 1.2.3, got '$VERSION'"

[[ -n "${SIGN_IDENTITY:-}" ]] || die "SIGN_IDENTITY is not set (a Developer ID Application identity)"
[[ -n "${NOTARY_PROFILE:-}" ]] || die "NOTARY_PROFILE is not set (see xcrun notarytool store-credentials)"
[[ -z "${BUNDLE_ID:-}" ]] || die "BUNDLE_ID is set to '$BUNDLE_ID'; a release keeps the real bundle id, so unset BUNDLE_ID first"
[[ "$SIGN_IDENTITY" == Developer\ ID\ Application* ]] \
    || die "SIGN_IDENTITY must be a 'Developer ID Application' identity for notarization"

for tool in git swift xcrun ditto gh codesign spctl; do
    require_tool "$tool"
done

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DIST="$REPO_ROOT/dist"
APP="$DIST/Miploo.app"
ZIP="$DIST/Miploo.zip"
TAG="v$VERSION"

cd "$REPO_ROOT"
gh auth status >/dev/null 2>&1 || die "gh is not authenticated; run 'gh auth login'"
if gh release view "$TAG" >/dev/null 2>&1; then
    die "release $TAG already exists"
fi

# The release must be built from exactly the commit the tag will point at.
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

echo "==> Building $TAG from $COMMIT"
OUT_DIR="$DIST" VERSION="$VERSION" SIGN_IDENTITY="$SIGN_IDENTITY" "$REPO_ROOT/scripts/build-app.sh"

echo "==> Zipping for notarization"
rm -f "$ZIP"
ditto -c -k --keepParent "$APP" "$ZIP"

echo "==> Submitting to the notary service (this can take a few minutes)"
xcrun notarytool submit "$ZIP" --keychain-profile "$NOTARY_PROFILE" --wait

echo "==> Stapling the notarization ticket"
xcrun stapler staple "$APP"
xcrun stapler validate "$APP"
spctl -a -vv "$APP"

echo "==> Re-zipping the stapled app"
rm -f "$ZIP"
ditto -c -k --keepParent "$APP" "$ZIP"

echo "==> Creating GitHub release $TAG"
gh release create "$TAG" "$ZIP" --target "$COMMIT" --title "Miploo $VERSION" --generate-notes

echo "==> Released $TAG"

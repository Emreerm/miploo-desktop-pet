#!/usr/bin/env bash
# Draws the MSIX tile and logo images in windows/packaging/images/ from the Mac app's icon (assets/app-logo.png).
# The drawing code is PackageImages.cs next to this script; it runs inside the app tests, whose
# PackageImagesTests.TheCommittedImagesAreTheGeneratorsOutput writes the images when MIPLOO_WRITE_PACKAGE_IMAGES
# names a folder and otherwise checks that the committed files match. Needs only the .NET SDK from
# windows/global.json; runs on macOS, Linux and Windows (Git Bash).
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
windows="$(cd "$here/.." && pwd)"

cd "$windows"
export AVALONIA_TELEMETRY_OPTOUT=1
export MIPLOO_WRITE_PACKAGE_IMAGES="$here/images"
dotnet test tests/Miploo.App.Tests -c Release \
  --filter "FullyQualifiedName~Miploo.App.Tests.Packaging.PackageImagesTests.TheCommittedImagesAreTheGeneratorsOutput"
echo "Images written to windows/packaging/images/"

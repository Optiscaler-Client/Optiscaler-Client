#!/usr/bin/env bash
#
# Builds a standalone .flatpak bundle of Optiscaler-Client from a linux-x64 publish output.
#
# Requires `flatpak` and `flatpak-builder`, plus the org.freedesktop.Platform/Sdk 26.08
# runtimes from Flathub (one-time setup, see packaging/flatpak/README.md).
#
# The app is self-contained (bundles its own .NET runtime), so this bundle only needs
# the base libs org.freedesktop.Platform already ships (fontconfig, libX11, mesa/GL).
#
# Usage: packaging/flatpak/build.sh
# Output: dist/OptiscalerClient-<version>-x86_64.flatpak (single dist/ for all artifacts).

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
APP_NAME="OptiscalerClient"
APP_ID="io.github.optiscaler_client.OptiscalerClient"
VERSION="$(grep -oPm1 '(?<=<Version>)[^<]+' "$REPO_ROOT/OptiscalerClient.csproj")"

BUILD_DIR="$SCRIPT_DIR/build"
REPO_DIR="$BUILD_DIR/repo"
BUILDDIR="$BUILD_DIR/builddir"
DIST_DIR="$REPO_ROOT/dist"
OUT_FILE="$DIST_DIR/${APP_NAME}-${VERSION}-x86_64.flatpak"

# CI points PUBLISH_DIR at the linux-x64 publish produced by the release workflow so
# the self-contained publish isn't repeated. Without an explicit path, always publish
# fresh: an old build/publish directory must never be packaged as the current version.
if [ -n "${PUBLISH_DIR:-}" ] && [ -d "$PUBLISH_DIR" ]; then
    echo "==> Reusing published output at $PUBLISH_DIR"
else
    PUBLISH_DIR="$BUILD_DIR/publish"
    echo "==> Publishing ${APP_NAME} v${VERSION} for linux-x64"
    rm -rf "$PUBLISH_DIR"
    dotnet publish "$REPO_ROOT/OptiscalerClient.csproj" \
        -c Release -r linux-x64 --self-contained true \
        -p:PublishSingleFile=true -p:PublishReadyToRun=true \
        -o "$PUBLISH_DIR"
    printf '%s\n' "$VERSION" > "$PUBLISH_DIR/optiscaler-client.version"
fi

# Refuse to package a directory that lacks the expected binary or carries a
# version marker from another build (see PACKAGING.md).
bash "$REPO_ROOT/scripts/verify-publish-dir.sh" "$PUBLISH_DIR" "$VERSION" "$APP_NAME"

echo "==> Staging desktop file and icon"
sed -e "s/^Exec=.*/Exec=${APP_NAME}/" -e "s/^Icon=.*/Icon=${APP_ID}/" \
    "$REPO_ROOT/packaging/aur/optiscaler-client.desktop" \
    > "$BUILD_DIR/optiscaler-client.desktop"
# ImageMagick 7 ships `magick`, ImageMagick 6 (Debian/Ubuntu) only `convert`.
if command -v magick >/dev/null 2>&1; then
    IM=(magick)
elif command -v convert >/dev/null 2>&1; then
    IM=(convert)
else
    echo "error: ImageMagick is required (install 'imagemagick')" >&2
    exit 1
fi
"${IM[@]}" "$REPO_ROOT/assets/icon.png" -resize 512x512 -background none -gravity center -extent 512x512 "$BUILD_DIR/icon.png"

echo "==> Running flatpak-builder"
rm -rf "$BUILDDIR" "$REPO_DIR"
flatpak-builder --force-clean --repo="$REPO_DIR" "$BUILDDIR" \
    "$SCRIPT_DIR/${APP_ID}.yml"

echo "==> Bundling"
mkdir -p "$DIST_DIR"
rm -f "$OUT_FILE"
flatpak build-bundle "$REPO_DIR" "$OUT_FILE" "$APP_ID"

echo "==> Done: $OUT_FILE"

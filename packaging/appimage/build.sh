#!/usr/bin/env bash
#
# Builds a self-contained AppImage of Optiscaler-Client from a linux-x64 publish output.
#
# Must run on Linux (or WSL) — appimagetool is itself a Linux ELF binary, it won't run
# under plain Git Bash on Windows. `dotnet` must be installed in whatever environment
# runs this script (e.g. `nix develop` from the repo's flake.nix, or a distro package).
#
# The app is self-contained (bundles its own .NET runtime), so this AppImage only needs
# the native libs already listed as PKGBUILD deps (fontconfig, libx11, libice, libsm) to
# be present on the host — see packaging/aur/PKGBUILD. It does not bundle them itself.
#
# Usage: packaging/appimage/build.sh
# Output: dist/OptiscalerClient-<version>-x86_64.AppImage (single dist/ for all artifacts).

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
APP_NAME="OptiscalerClient"
DESKTOP_ID="optiscaler-client"
VERSION="$(grep -oPm1 '(?<=<Version>)[^<]+' "$REPO_ROOT/OptiscalerClient.csproj")"

BUILD_DIR="$SCRIPT_DIR/build"
APPDIR="$BUILD_DIR/${APP_NAME}.AppDir"
DIST_DIR="$REPO_ROOT/dist"
OUT_FILE="$DIST_DIR/${APP_NAME}-${VERSION}-x86_64.AppImage"
APPIMAGETOOL="$BUILD_DIR/appimagetool-x86_64.AppImage"

# Pin the tool to a fixed AppImageKit release instead of the rolling "continuous"
# asset, and verify its SHA256 before use (including on cache hits).
APPIMAGETOOL_TAG="12"
APPIMAGETOOL_URL="https://github.com/AppImage/AppImageKit/releases/download/${APPIMAGETOOL_TAG}/appimagetool-x86_64.AppImage"
APPIMAGETOOL_SHA256="d918b4df547b388ef253f3c9e7f6529ca81a885395c31f619d9aaf7030499a13"

verify_appimagetool() {
    local tool="$1"
    local actual
    actual="$(sha256sum "$tool" | awk '{print $1}')"
    if [ "$actual" != "$APPIMAGETOOL_SHA256" ]; then
        echo "error: appimagetool SHA256 mismatch (expected $APPIMAGETOOL_SHA256, got $actual)" >&2
        return 1
    fi
}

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

echo "==> Assembling AppDir"
rm -rf "$APPDIR"
install -dm755 "$APPDIR/usr/bin"
cp -r "$PUBLISH_DIR"/. "$APPDIR/usr/bin/"
# The version marker is a build-time guard, not part of the shipped application.
rm -f "$APPDIR/usr/bin/optiscaler-client.version"
chmod +x "$APPDIR/usr/bin/${APP_NAME}"

# Reuse the AUR .desktop file as the single source of truth for Name/Comment/Categories —
# only Exec needs overriding, since inside the AppImage the binary keeps its C# assembly
# name (OptiscalerClient) rather than the AUR package's lowercase /usr/bin symlink name.
sed "s/^Exec=.*/Exec=${APP_NAME}/" "$REPO_ROOT/packaging/aur/optiscaler-client.desktop" \
    > "$APPDIR/${DESKTOP_ID}.desktop"

install -Dm644 "$REPO_ROOT/assets/icon.png" "$APPDIR/${DESKTOP_ID}.png"
ln -sf "${DESKTOP_ID}.png" "$APPDIR/.DirIcon"

cat > "$APPDIR/AppRun" <<EOF
#!/usr/bin/env bash
HERE="\$(dirname "\$(readlink -f "\${0}")")"
exec "\$HERE/usr/bin/${APP_NAME}" "\$@"
EOF
chmod +x "$APPDIR/AppRun"

if [ -x "$APPIMAGETOOL" ] && ! verify_appimagetool "$APPIMAGETOOL"; then
    echo "==> Cached appimagetool failed verification; downloading again"
    rm -f "$APPIMAGETOOL"
fi

if [ ! -x "$APPIMAGETOOL" ]; then
    echo "==> Downloading appimagetool ${APPIMAGETOOL_TAG} (SHA256 verified)"
    mkdir -p "$BUILD_DIR"
    curl -fL -o "$APPIMAGETOOL.tmp" "$APPIMAGETOOL_URL"
    chmod +x "$APPIMAGETOOL.tmp"
    verify_appimagetool "$APPIMAGETOOL.tmp"
    mv -f "$APPIMAGETOOL.tmp" "$APPIMAGETOOL"
fi

echo "==> Building AppImage"
mkdir -p "$DIST_DIR"
rm -f "$OUT_FILE"
ARCH=x86_64 "$APPIMAGETOOL" --appimage-extract-and-run "$APPDIR" "$OUT_FILE"

echo "==> Done: $OUT_FILE"

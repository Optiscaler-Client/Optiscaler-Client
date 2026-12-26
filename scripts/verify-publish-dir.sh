#!/usr/bin/env bash
# Validate that a publish directory really contains the current self-contained
# linux-x64 build before a packaging script wraps it into an AppImage/flatpak.
#
# The version marker is written by the packaging script when it publishes locally,
# and by .github/workflows/release.yml right after its own dotnet publish. This
# prevents an old build/ or publish/ directory from ever being packaged as the
# current version.
#
# Usage: scripts/verify-publish-dir.sh <publish_dir> <expected_version> [binary_name]
set -euo pipefail

publish_dir="${1:-}"
expected_version="${2:-}"
binary_name="${3:-OptiscalerClient}"

if [[ -z "$publish_dir" || -z "$expected_version" ]]; then
  echo "error: usage: verify-publish-dir.sh <publish_dir> <expected_version> [binary_name]" >&2
  exit 1
fi

if [[ ! -d "$publish_dir" ]]; then
  echo "error: publish directory does not exist: $publish_dir" >&2
  exit 1
fi

binary="$publish_dir/$binary_name"
if [[ ! -f "$binary" || ! -x "$binary" ]]; then
  echo "error: expected executable '$binary_name' is missing or not executable in $publish_dir" >&2
  exit 1
fi

marker="$publish_dir/optiscaler-client.version"
if [[ ! -f "$marker" ]]; then
  echo "error: missing version marker '$marker'; the publish output cannot be verified" >&2
  exit 1
fi

actual_version="$(tr -d '[:space:]' < "$marker")"
if [[ "$actual_version" != "$expected_version" ]]; then
  echo "error: stale publish output in $publish_dir (marker says $actual_version, expected $expected_version)" >&2
  exit 1
fi

if command -v file >/dev/null 2>&1; then
  binary_info="$(file -b "$binary")"
  case "$binary_info" in
    *ELF*|*"PE32"*|*Mach-O*) ;;
    *)
      echo "error: '$binary_name' is not a recognized executable binary ($binary_info)" >&2
      exit 1
      ;;
  esac
fi

echo "==> Verified $binary is version $expected_version"

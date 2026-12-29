#!/usr/bin/env bash
# Warn about drift between the human-maintained version strings in the repo.
# This is intentionally non-failing: the release gate uses <Version> in the
# csproj as the single source of truth, and the other values are maintained by
# hand (AUR, Flathub, README badge). Warnings tell a maintainer what to update;
# a stale value must never block a release on its own.
set -uo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
csproj="$repo_root/OptiscalerClient.csproj"
flake="$repo_root/flake.nix"
pkgbuild="$repo_root/packaging/aur/PKGBUILD"
flathub="$repo_root/packaging/flatpak/flathub/io.github.optiscaler_client.Optiscaler_Client.yml"
readme="$repo_root/README.md"

warn() {
  echo "::warning::$*"
}

xml_version() {
  local tag="$1"
  sed -n "s:.*<${tag}>\([^<]*\)</${tag}>.*:\1:p" "$csproj" | head -n 1
}

version="$(xml_version Version)"
if [[ -z "$version" ]]; then
  warn "Could not read <Version> from OptiscalerClient.csproj; skipping version-drift check."
  exit 0
fi

compare() {
  local label="$1"
  local found="$2"
  if [[ -z "$found" ]]; then
    warn "Could not read $label; version drift could not be verified."
  elif [[ "$found" != "$version" ]]; then
    warn "Version drift: csproj <Version> is $version but $label is $found. Update it before the next release."
  fi
}

file_version="$(xml_version FileVersion)"
assembly_version="$(xml_version AssemblyVersion)"
if [[ -n "$file_version" && "$file_version" != "$version" ]]; then
  warn "Version drift: csproj <FileVersion> is $file_version but <Version> is $version."
fi
if [[ -n "$assembly_version" && "$assembly_version" != "$version" ]]; then
  warn "Version drift: csproj <AssemblyVersion> is $assembly_version but <Version> is $version."
fi

if [[ -f "$flake" ]]; then
  flake_version="$(sed -n 's/^[[:space:]]*version[[:space:]]*=[[:space:]]*"\([^"]*\)".*/\1/p' "$flake" | head -n 1)"
  compare "flake.nix packages.default version" "$flake_version"
else
  warn "Missing flake.nix; Nix version could not be verified."
fi

if [[ -f "$pkgbuild" ]]; then
  pkgver="$(sed -n 's/^pkgver=//p' "$pkgbuild" | head -n 1)"
  compare "packaging/aur/PKGBUILD pkgver" "$pkgver"
else
  warn "Missing packaging/aur/PKGBUILD; AUR version could not be verified."
fi

if [[ -f "$flathub" ]]; then
  flathub_tag="$(sed -n 's/^[[:space:]]*tag:[[:space:]]*OptiscalerClient-\([^[:space:]]*\).*/\1/p' "$flathub" | head -n 1)"
  compare "Flathub manifest tag" "$flathub_tag"
  if grep -Eq '^[[:space:]]*commit:[[:space:]]*0{40}[[:space:]]*$' "$flathub"; then
    warn "Flathub manifest still has the placeholder commit 0000...; Flathub's update bot must fill in the real tagged commit before submission."
  fi
else
  warn "Missing Flathub manifest; Flathub tag could not be verified."
fi

metainfo="$repo_root/packaging/flatpak/flathub/io.github.optiscaler_client.Optiscaler_Client.metainfo.xml"
if [[ -f "$metainfo" ]]; then
  metainfo_version="$(sed -n 's:.*<release version="\([^"]*\)".*:\1:p' "$metainfo" | head -n 1)"
  compare "Flathub metainfo latest release" "$metainfo_version"
else
  warn "Missing Flathub metainfo; AppStream version could not be verified."
fi

if [[ -f "$readme" ]]; then
  badge_version="$(sed -n 's|.*releases/tag/OptiscalerClient-\([0-9][^)]*\)).*|\1|p' "$readme" | head -n 1)"
  compare "README release badge version" "$badge_version"
else
  warn "Missing README.md; release badge version could not be verified."
fi

echo "Version-drift check complete for $version (warnings only; this script always succeeds)."
exit 0

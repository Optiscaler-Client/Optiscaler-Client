#!/usr/bin/env bash
# Validate the CHANGELOG.md block for a release version.
#
# Usage: scripts/check-changelog.sh [version]
#
# With no argument, the version is read from OptiscalerClient.csproj. Both the PR
# check and the release workflow call this script so they enforce the same rules.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
changelog="$repo_root/CHANGELOG.md"
version="${1:-}"

if [[ -z "$version" ]]; then
  version="$(grep -oPm1 '(?<=<Version>)[^<]+' "$repo_root/OptiscalerClient.csproj")"
fi

marker="#### [$version] ####"

if ! grep -qxF "$marker" "$changelog"; then
  echo "::error::Missing '$marker' in CHANGELOG.md for version $version. Add the block before opening the PR."
  exit 1
fi

block="$(awk -v m="$marker" '
  $0 == m { found=1; next }
  found && /^#### \[/ { exit }
  found { print }
' "$changelog")"

status=0

# Accept both the typographic and the straight apostrophe used by older blocks.
if ! grep -qE "^# What['’]s Changed\$" <<< "$block"; then
  echo "::error::The CHANGELOG.md block for $version must contain a '# What's Changed' line."
  status=1
fi

if ! grep -qxF '# Changelog' <<< "$block"; then
  echo "::error::The CHANGELOG.md block for $version must contain a '# Changelog' line."
  status=1
fi

exit "$status"

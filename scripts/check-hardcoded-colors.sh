#!/usr/bin/env bash
# Style lint: keep hardcoded hex colors in Views/ from creeping back in.
#
# Phase 6 migrated all direct XAML color/border/shadow literals and the priority
# views (ManageGameWindow.axaml, GamesView.axaml) to shared Br* tokens in
# App.axaml. Baseline was 235 occurrences in Views/; the remaining 53 are C#
# code-behind Color.Parse/BoxShadows.Parse calls tracked below as TODO debt.
#
# Threshold: fail if the total count in Views/ exceeds MAX_HARDCODED_COLORS,
# or if either priority view has any hardcoded color at all.
#
# TODO (remaining C# code-behind occurrences; migrate to resource lookups):
#   14  Views/CacheManagementWindow.axaml.cs
#    7  Views/ManageGameWindow.Versions.cs
#    5  Views/BulkInstallWindow.Versions.cs
#    4  Views/MainWindow.Profiles.cs
#    4  Views/MainWindow.Games.cs
#    4  Views/MainWindow.axaml.cs
#    4  Views/BulkInstallWindow.Features.cs
#    2  Views/ManageGameWindow.Gamepad.cs
#    2  Views/ManageGameWindow.DllSwap.cs
#    2  Views/ConfirmDialog.axaml.cs
#    1  Views/ManageGameWindow.HelixSR.cs
#    1  Views/ManageDefaultVersionsWindow.axaml.cs
#    1  Views/MainWindow.HelpDetails.cs
#    1  Views/MainWindow.Help.cs
#    1  Views/MainWindow.Chrome.cs
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
views_dir="$repo_root/Views"

readonly MAX_HARDCODED_COLORS=55
readonly PRIORITY_FILES=(
  "Views/ManageGameWindow.axaml"
  "Views/Presentation/GamesView.axaml"
)

if [[ ! -d "$views_dir" ]]; then
  echo "::error::Views directory not found: $views_dir" >&2
  exit 1
fi

count_hex_in_views() {
  { grep -rhoE '#[0-9A-Fa-f]{6,8}' "$views_dir" --include='*.axaml' --include='*.cs' || true; } \
    | wc -l | tr -d '[:space:]'
}

priority_failed=0
for rel_path in "${PRIORITY_FILES[@]}"; do
  file_path="$repo_root/$rel_path"
  if [[ ! -f "$file_path" ]]; then
    echo "::error::Priority view not found: $rel_path" >&2
    priority_failed=1
    continue
  fi
  priority_count="$({ grep -oE '#[0-9A-Fa-f]{6,8}' "$file_path" || true; } | wc -l | tr -d '[:space:]')"
  if (( priority_count > 0 )); then
    echo "::error::Priority view $rel_path still has $priority_count hardcoded color(s); use Br* tokens from App.axaml." >&2
    priority_failed=1
  fi
done

if (( priority_failed != 0 )); then
  exit 1
fi

count="$(count_hex_in_views)"
if (( count > MAX_HARDCODED_COLORS )); then
  echo "::error::Found $count hardcoded hex colors in Views/ (threshold: $MAX_HARDCODED_COLORS)." >&2
  echo "Replace new literals with shared Br* tokens from App.axaml." >&2
  echo "Current per-file occurrences:" >&2
  { grep -roE '#[0-9A-Fa-f]{6,8}' "$views_dir" --include='*.axaml' --include='*.cs' \
    | cut -d: -f1 | sort | uniq -c | sort -rn | head -20 >&2; } || true
  exit 1
fi

echo "Hardcoded color lint passed: $count/$MAX_HARDCODED_COLORS occurrences remain in Views/ (priority views clean)."

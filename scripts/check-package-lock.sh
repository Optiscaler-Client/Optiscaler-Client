#!/usr/bin/env bash
# Fail when the committed offline dependency locks (Nix and Flathub) fall out of
# sync with the direct PackageReference versions in OptiscalerClient.csproj.
# A stale lockfile breaks `nix build` and the Flathub offline restore at release time.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
csproj="$repo_root/OptiscalerClient.csproj"
nix_deps="$repo_root/nix-deps.json"
flatpak_deps="$repo_root/packaging/flatpak/flathub/nuget-sources.json"

python3 - "$csproj" "$nix_deps" "$flatpak_deps" <<'PY'
import json
import re
import sys

csproj, nix_deps, flatpak_deps = sys.argv[1:4]
csproj_text = open(csproj, encoding="utf-8").read()
refs = dict(re.findall(r'PackageReference Include="([^"]+)" Version="([^"]+)"', csproj_text))

nix = {item["pname"].lower(): item["version"] for item in json.load(open(nix_deps, encoding="utf-8"))}

flatpak = {}
for source in json.load(open(flatpak_deps, encoding="utf-8")):
    url = source.get("url", "")
    match = re.search(r"/([^/]+)/([^/]+)/[^/]+\.nupkg$", url)
    if match:
        flatpak[match.group(1).lower()] = match.group(2)

errors = []
for name, version in sorted(refs.items()):
    key = name.lower()
    if key not in nix:
        errors.append(f"nix-deps.json is missing {name} {version}")
    elif nix[key] != version:
        errors.append(f"nix-deps.json has {name} {nix[key]}, csproj wants {version}")
    if key not in flatpak:
        errors.append(f"nuget-sources.json is missing {name} {version}")
    elif flatpak[key] != version:
        errors.append(f"nuget-sources.json has {name} {flatpak[key]}, csproj wants {version}")

if errors:
    print("Package lock drift detected:", file=sys.stderr)
    for error in errors:
        print(f"  - {error}", file=sys.stderr)
    print("Regenerate nix-deps.json via `nix build .#default.passthru.fetch-deps` and "
          "nuget-sources.json via packaging/flatpak/flathub/README.md.", file=sys.stderr)
    sys.exit(1)

print(f"Package locks match csproj ({len(refs)} direct references).")
PY

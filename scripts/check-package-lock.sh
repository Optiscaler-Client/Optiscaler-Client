#!/usr/bin/env bash
# Fail when the committed offline dependency locks (Nix and Flathub) fall out of
# sync with the app's direct package versions in Directory.Packages.props.
# A stale lockfile breaks `nix build` and the Flathub offline restore at release time.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
csproj="$repo_root/OptiscalerClient.csproj"
packages_props="$repo_root/Directory.Packages.props"
nix_deps="$repo_root/nix-deps.json"
flatpak_deps="$repo_root/packaging/flatpak/flathub/nuget-sources.json"

python3 - "$csproj" "$packages_props" "$nix_deps" "$flatpak_deps" "$repo_root" <<'PY'
import json
import re
import sys
from pathlib import Path
import xml.etree.ElementTree as ET

csproj_path, packages_props_path, nix_deps, flatpak_deps, repo_root = sys.argv[1:6]
errors = []

def fail(message):
    errors.append(message)

def parse_props(path):
    if not Path(path).is_file():
        fail(f"Directory.Packages.props is missing ({path})")
        return {}
    try:
        root = ET.parse(path).getroot()
    except ET.ParseError as exc:
        fail(f"Directory.Packages.props is not valid XML: {exc}")
        return {}
    versions = {}
    for elem in root.iter("PackageVersion"):
        name = elem.get("Include") or elem.get("Update")
        version = elem.get("Version")
        if not name:
            continue
        if not version:
            fail(f"Directory.Packages.props PackageVersion '{name}' has no Version attribute")
            continue
        if name.lower() in versions and versions[name.lower()][1] != version:
            fail(
                f"Directory.Packages.props defines conflicting versions for {name}: "
                f"{versions[name.lower()][1]} and {version}"
            )
        versions[name.lower()] = (name, version)
    return versions

def csproj_package_refs(path, check_inline_versions):
    refs = []
    if not Path(path).is_file():
        fail(f"Missing project file: {path}")
        return refs
    try:
        root = ET.parse(path).getroot()
    except ET.ParseError as exc:
        fail(f"{path} is not valid XML: {exc}")
        return refs
    for elem in root.iter("PackageReference"):
        name = elem.get("Include") or elem.get("Update")
        if not name:
            continue
        if check_inline_versions and (elem.get("Version") is not None or elem.get("VersionOverride") is not None):
            fail(
                f"{Path(path).name} has an inline Version on PackageReference '{name}'; "
                "versions must be declared only in Directory.Packages.props"
            )
        refs.append(name)
    return refs

versions = parse_props(packages_props_path)

# All project files must rely on central versions (no stale inline Version attributes).
for project in sorted(Path(repo_root).glob("**/*.csproj")):
    if any(part in {".git", "bin", "obj"} for part in project.parts):
        continue
    csproj_package_refs(str(project), check_inline_versions=True)

# Only the app's direct references are pinned in the Nix and Flathub offline locks.
app_refs = csproj_package_refs(csproj_path, check_inline_versions=False)
refs = {}
for name in app_refs:
    entry = versions.get(name.lower())
    if entry is None:
        fail(f"Directory.Packages.props is missing a PackageVersion for {name}")
        continue
    if name in refs and refs[name] != entry[1]:
        fail(f"Conflicting versions resolved for {name}")
    refs[name] = entry[1]

try:
    nix = {
        item["pname"].lower(): item["version"]
        for item in json.load(open(nix_deps, encoding="utf-8"))
    }
except (OSError, ValueError, KeyError, TypeError) as exc:
    fail(f"Could not read {nix_deps}: {exc}")
    nix = {}

flatpak = {}
try:
    for source in json.load(open(flatpak_deps, encoding="utf-8")):
        url = source.get("url", "")
        match = re.search(r"/([^/]+)/([^/]+)/[^/]+\.nupkg$", url)
        if match:
            flatpak[match.group(1).lower()] = match.group(2)
except (OSError, ValueError, TypeError) as exc:
    fail(f"Could not read {flatpak_deps}: {exc}")

for name, version in sorted(refs.items()):
    key = name.lower()
    if key not in nix:
        fail(f"nix-deps.json is missing {name} {version}")
    elif nix[key] != version:
        fail(f"nix-deps.json has {name} {nix[key]}, Directory.Packages.props wants {version}")
    if key not in flatpak:
        fail(f"nuget-sources.json is missing {name} {version}")
    elif flatpak[key] != version:
        fail(f"nuget-sources.json has {name} {flatpak[key]}, Directory.Packages.props wants {version}")

if errors:
    print("Package lock drift detected:", file=sys.stderr)
    for error in errors:
        print(f"  - {error}", file=sys.stderr)
    print("Regenerate nix-deps.json via `nix build .#default.passthru.fetch-deps` and "
          "nuget-sources.json via packaging/flatpak/flathub/README.md.", file=sys.stderr)
    sys.exit(1)

print(f"Package locks match Directory.Packages.props ({len(refs)} direct references).")
PY

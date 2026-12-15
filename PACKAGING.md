# Packaging and release layout

All release artifacts are written to the repository-root `dist/` directory. The
directory is git-ignored, so builds never add binary artifacts to the tree. Existing
artifacts are not deleted by any packaging script; a build only replaces the file it
produces for its own version.

| Artifact | Produced by | Maintained version |
| --- | --- | --- |
| `dist/OptiscalerClient-<version>-win-x64.zip`, `-linux-x64.zip`, `-linux-arm64.zip` and Linux `.tar.gz` | `.github/workflows/release.yml` | csproj `<Version>` |
| `dist/OptiscalerClient-<version>-x86_64.AppImage` | `packaging/appimage/build.sh` | csproj `<Version>` |
| `dist/OptiscalerClient-<version>-x86_64.flatpak` | `packaging/flatpak/build.sh` | csproj `<Version>` |
| AUR `optiscaler-client-bin` | `packaging/aur/PKGBUILD` (manual) | `pkgver` |
| Flathub submission | `packaging/flatpak/flathub/*.yml` (manual) | source `tag` |
| Nix package | `flake.nix` + `flake.lock` | `packages.default.version` |

`SHA256SUMS` is still generated from the contents of `dist/` and uploaded alongside
the artifacts; the release job publishes the same `dist/*` set as before.

## Publish-directory guard

Both packaging scripts accept `PUBLISH_DIR` to reuse an existing `linux-x64` publish.
Before packaging, `scripts/verify-publish-dir.sh <dir> <version> OptiscalerClient`
requires:

- the directory to exist;
- an executable `OptiscalerClient` binary inside it; and
- an `optiscaler-client.version` marker inside it whose content equals the csproj
  `<Version>`.

A script that performs its own `dotnet publish` writes that marker itself. The release
workflow writes it after its own publish and passes the directory to both packaging
jobs. The marker is stripped from the AppDir/local bundle and from release archives so
it does not ship to users. This guard prevents a stale `build/publish` directory from
being released as the current version.

## Reproducible appimagetool

AppImage packaging pins `appimagetool` to the fixed AppImageKit release `12` rather
than the rolling `continuous` asset. After download — and again when a cached binary is
reused — the script compares its SHA256 against
`d918b4df547b388ef253f3c9e7f6529ca81a885395c31f619d9aaf7030499a13`. A mismatch
discards the cached tool and forces a verified re-download.

## Nix flake

`flake.lock` pins `nixpkgs` (nixos-unstable) and `numtide/flake-utils` to specific
revisions. The documented default command is `nix build .#default -L`, which uses those
locked inputs. `nix flake update` is a deliberate maintenance step: it rewrites the
lock file to newer revisions and should be followed by a fresh build and test, not used
as part of a normal release.

## Flatpak: standalone bundle vs. Flathub manifest

The two Flatpak manifests are intentionally **not** identical and should not be
"aligned":

- `packaging/flatpak/io.github.optiscaler_client.OptiscalerClient.yml` builds a
  standalone bundle with app ID `io.github.optiscaler_client.OptiscalerClient` and
  `org.freedesktop.Platform` 26.08. It consumes a local publish directory and needs no
  review by Flathub.
- `packaging/flatpak/flathub/io.github.optiscaler_client.Optiscaler_Client.yml` is the
  Flathub submission manifest, with app ID
  `io.github.optiscaler_client.Optiscaler_Client` and runtime 25.08. It pulls the tagged
  git source and vendors its own NuGet sources.

Changing either app ID or runtime would break the corresponding distribution channel,
so both differences are documented here instead of being normalized.

## Version drift check

`scripts/check-version-drift.sh` compares the csproj `<Version>` (the release gate's
source of truth) with `<FileVersion>`, `<AssemblyVersion>`, `flake.nix`, PKGBUILD
`pkgver`, the Flathub source `tag` and the README release badge. It also warns when the
Flathub manifest still contains the placeholder `commit: 0000...`, which Flathub's
update bot fills in for each tag.

The script is advisory: it emits `::warning::` annotations and always exits 0.
`.github/workflows/release.yml` calls it on every run so drift is visible without ever
blocking a release.

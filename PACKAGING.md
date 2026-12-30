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
| `dist/sbom.cdx.json` | `.github/workflows/release.yml` (`package` job) | csproj `<Version>` |
| `dist/nuget-packages.txt` | `.github/workflows/release.yml` (`package` job) | csproj `<Version>` |
| `dist/SHA256SUMS` and `dist/SHA256SUMS.sigstore.json` | `.github/workflows/release.yml` (`package` + `release` jobs) | release tag |
| AUR `optiscaler-client-bin` | `packaging/aur/PKGBUILD` (manual) | `pkgver` |
| Flathub submission | `packaging/flatpak/flathub/*.yml` (manual) | source `tag` |
| Nix package | `flake.nix` + `flake.lock` | `packages.default.version` |

`SHA256SUMS` is generated inside `dist/` and uploaded together with the artifacts.
The `package` job checksums the archives, AppImage and SBOM before uploading `dist`;
the `release` job then merges the Flatpak bundle, recomputes `SHA256SUMS` and its
Sigstore signature over the complete final asset set, and publishes every file in
`dist/*` alongside the generated release notes.

## SBOM

Every release ships `dist/sbom.cdx.json`, a CycloneDX JSON SBOM generated from
`OptiscalerClient.csproj` with the `CycloneDX` .NET tool. It covers direct and
transitive NuGet dependencies. The plain output of
`dotnet list OptiscalerClient.csproj package --include-transitive` is captured as
`dist/nuget-packages.txt`. Both files are included in `SHA256SUMS` and in the
GitHub build provenance attestation.

## Release verification

`dist/SHA256SUMS` lists every published artifact except itself and its signature.
`dist/SHA256SUMS.sigstore.json` is a Sigstore keyless signature over `SHA256SUMS`,
created by cosign from the GitHub Actions OIDC identity
(`https://github.com/Optiscaler-Client/Optiscaler-Client/.github/workflows/release.yml@refs/heads/*`,
issuer `https://token.actions.githubusercontent.com`). The `release` job also
attests every file in `dist/*` with `actions/attest-build-provenance`.

Download all release assets into one clean directory and verify manually:

```bash
sha256sum -c SHA256SUMS

cosign verify-blob \
  --bundle SHA256SUMS.sigstore.json \
  --certificate-identity-regexp '^https://github\.com/Optiscaler-Client/Optiscaler-Client/\.github/workflows/release\.yml@refs/(heads|tags)/.*$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com \
  SHA256SUMS

for asset in OptiscalerClient-*; do
  gh attestation verify "$asset" --repo Optiscaler-Client/Optiscaler-Client
done
```

Or run the bundled helper, which downloads the assets, runs all three checks and
verifies provenance for every file in the directory:

```bash
# Download a tag (a bare version is normalized to OptiscalerClient-<version>)
scripts/verify-release.sh 1.2.1

# Download into a specific directory
scripts/verify-release.sh --tag OptiscalerClient-1.2.1 --dir ./release-assets

# Verify assets already downloaded into a directory
scripts/verify-release.sh --dir ./release-assets
```

`scripts/verify-release.sh --help` lists all options. It requires `gh`, `cosign` and
`sha256sum` on `PATH`.

## Windows Authenticode signing (optional)

Windows release executables are Authenticode-signed when the repository has both
`WINDOWS_CERTIFICATE_BASE64` (base64-encoded PKCS#12 `.pfx`) and
`WINDOWS_CERTIFICATE_PASSWORD` configured as Actions secrets. The `publish` job
signs the win-x64 executable on Linux with `osslsigncode`, including a DigiCert
timestamp, before it is archived and uploaded. When either secret is missing the
signing step logs a notice and is skipped, so releases continue to work with an
unsigned executable.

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

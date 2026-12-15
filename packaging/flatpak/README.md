# Flatpak packaging (standalone bundle)

`build.sh` publishes a self-contained `linux-x64` build and wraps it into a single
`dist/OptiscalerClient-<version>-x86_64.flatpak` bundle, the same way
`packaging/appimage/build.sh` wraps it into an AppImage. This is wired into CI
(`.github/workflows/release.yml`) and attached to every GitHub release alongside the
other artifacts.

This is a standalone bundle, not a Flathub submission — no AppStream metainfo, no
sandboxed/offline NuGet vendoring, no signing. Install with `flatpak install
OptiscalerClient-<version>-x86_64.flatpak`.

## One-time setup (host or CI runner)

```sh
flatpak remote-add --if-not-exists flathub https://dl.flathub.org/repo/flathub.flatpakrepo
flatpak install -y flathub org.freedesktop.Platform//26.08 org.freedesktop.Sdk//26.08
```

Also needs `flatpak-builder` on PATH. A `dotnet` (10.x SDK) is only needed when
publishing locally; CI passes an existing publish via `PUBLISH_DIR` (see below).

## Usage

```sh
packaging/flatpak/build.sh
```

## Runtime dependencies

Same as the AppImage: the app bundles its own .NET runtime, so it only needs the base
libs `org.freedesktop.Platform` already ships (fontconfig, libX11, mesa/GL for Skia).
Nothing extra is bundled into the `.flatpak`.

## Notes

- Version is read straight from `OptiscalerClient.csproj`'s `<Version>`.
- Set `PUBLISH_DIR=/path/to/existing/publish` to skip the publish step; the release
  workflow downloads the `linux-x64` publish from the build job into
  `packaging/flatpak/build/publish` and points `PUBLISH_DIR` there. If the path doesn't
  exist, the script publishes normally. In both cases `scripts/verify-publish-dir.sh`
  checks the `OptiscalerClient` executable and the `optiscaler-client.version` marker
  before bundling.
- `build/` (publish output, staged desktop/icon files, flatpak repo/builddir) is a local
  build cache — safe to delete, gets regenerated on the next run.
- This standalone bundle uses app ID `io.github.optiscaler_client.OptiscalerClient` and
  runtime 26.08; the Flathub manifest intentionally uses
  `io.github.optiscaler_client.Optiscaler_Client` and 25.08. See
  [`PACKAGING.md`](../../PACKAGING.md) for why they differ.

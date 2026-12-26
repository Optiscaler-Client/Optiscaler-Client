# Contributing to OptiScaler Client

Thanks for helping improve OptiScaler Client. This document covers the practical rules that keep
changes reviewable and releases predictable.

## Prerequisites

- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or later
- Git

## Workflow

1. **Fork** the repository and clone your fork.
2. Create a branch from `main`: `git checkout -b feature/AmazingFeature` (or `fix/ShortDescription`).
3. Make your changes, keeping commits focused on one concern.
4. Verify locally (see below), then push the branch to your fork.
5. Open a Pull Request against `main` describing *what* changed and *why*. Link any related issue.

## Before opening a Pull Request

Run these commands from the repository root:

```bash
dotnet build OptiscalerClient.csproj -c Release
dotnet test tests/Optiscaler-Client.Tests/Optiscaler-Client.Tests.csproj -c Release
dotnet test tests/Optiscaler-Client.AppTests/Optiscaler-Client.AppTests.csproj -c Release

# Headless UI tests — use the filter for your OS:
dotnet test tests/Optiscaler-Client.UiTests/Optiscaler-Client.UiTests.csproj -c Release --filter "OS=Linux|OS=Shared"
dotnet test tests/Optiscaler-Client.UiTests/Optiscaler-Client.UiTests.csproj -c Release --filter "OS=Windows|OS=Shared"
```

The test suite also runs automatically on Ubuntu and Windows for every PR to `main` and
`pre-release` (`.github/workflows/test.yml`).

Checklist:

- [ ] New source files carry the two-line copyright + SPDX header used by the existing files
      (`// Copyright (C) ...` and `// SPDX-License-Identifier: GPL-3.0-or-later`).
- [ ] Bug fixes include a regression test where the logic can be tested without Avalonia.
- [ ] User-facing strings are added to **all 15** language files in `Languages/Strings.*.axaml`
      (one per supported language, including English) and the `LocalizationTests` key-parity test
      passes.
- [ ] `CHANGELOG.md` is updated when the app version in `OptiscalerClient.csproj` changes
      (see below). The release workflow and the PR check both enforce this.

## Changelog format

The release workflow extracts the block whose marker exactly matches the version in
`OptiscalerClient.csproj`, so the format must be exact:

```markdown
#### [1.0.10] ####

# What's Changed

One-sentence summary of the release.

# Changelog

### Fixes

- What was fixed.
```

A version bump without a matching block will fail CI at PR time and block the release at merge
time. Both the PR check and the release workflow call `scripts/check-changelog.sh`, so the marker
and the `# What's Changed` / `# Changelog` headings are validated by the same rules. Run
`bash scripts/check-changelog.sh` locally to check the current version before pushing.

## Release artifacts

Each release publishes `SHA256SUMS`, `SHA256SUMS.sigstore.json`, `sbom.cdx.json` and
`nuget-packages.txt` next to the downloadable archives, AppImage and Flatpak bundle. The release
workflow computes `SHA256SUMS` from the final `dist/*` contents and signs it keyless with Sigstore;
every asset also receives a GitHub build provenance attestation. After downloading the assets into
one clean directory, run `scripts/verify-release.sh --dir <directory>` (or
`scripts/verify-release.sh <tag>`) to check checksums, the cosign bundle and provenance. See
[`PACKAGING.md`](PACKAGING.md#release-verification) for manual commands and the SBOM contract.

## Release permissions

The release workflow only grants `contents: write` to the `release` job that pushes the tag and
creates the GitHub release. Every other job runs with `contents: read`; the `package` and `release`
jobs additionally receive `id-token: write` for Sigstore keyless signing (and attestations in the
`release` job).

## Tests

Tests live under `tests/` in three xUnit projects:

- `tests/Optiscaler-Client.Tests/` links only BCL-only helpers and services instead of referencing
  the Avalonia app, so it runs on any platform without a display server. When testing code that
  depends on UI types (for example `DebugWindow.Log`), add a tiny test-only stub rather than pulling
  Avalonia into the test assembly. For services with mixed responsibilities, prefer extracting the
  pure logic into a helper in `Helpers/` and testing that, following `InstallationManifestHelper`
  and `Fsr4Int8DllHelper`.
- `tests/Optiscaler-Client.AppTests/` references the real application project, so it exercises the
  compiled services rather than linked copies. It covers services, installation flows and the
  DLSS-NR checksum, release-asset and install-session tests.
- `tests/Optiscaler-Client.UiTests/` references the application and drives it through
  Avalonia.Headless.XUnit, with Moq and FluentAssertions for test doubles and assertions. Tests are
  tagged with an `OS` trait (`Linux`, `Windows` or `Shared`) and run with the matching filter:
  `OS=Linux|OS=Shared` on Linux, `OS=Windows|OS=Shared` on Windows.

Every PR run also collects a Cobertura coverage report on the Ubuntu job (see
`tests/Optiscaler-Client.Tests/coverage.runsettings`) and uploads it as an artifact. The settings
instrument the test assembly because production sources are linked into it, and exclude the test
sources themselves so the reported percentage describes shipped code only. There is no coverage
threshold — the report is informational and covers only the linked-source suite (see the CI
artifact for the current baseline). Collecting coverage locally is optional.

## Localization

`App.axaml.cs` loads a single language dictionary at a time, so a key missing from a translation
renders as empty text rather than falling back to English. Keep all `Strings.*.axaml` files in sync:
same keys, no duplicates, no empty values, and the same `{0}`-style format placeholders as
`Strings.en.axaml`. `LocalizationTests` verifies this on every PR.

## License

By contributing you agree that your contribution is licensed under GPL-3.0-or-later, the same
license as the project. See `LICENSE`.

## Adding localization keys

Use `scripts/add-localization-key.py` to add a new `Txt*` key to all 15 `Languages/Strings.*.axaml`
files in one step (it preserves formatting, refuses duplicates, and drafts the English text into
non-English files unless translations are supplied):

```bash
python3 scripts/add-localization-key.py TxtExampleKey "Example text"
python3 scripts/add-localization-key.py TxtExampleKey "Example text" --translation tr="Örnek metin"
```

Then run `python3 scripts/check-localization.py`, `python3 -m unittest discover -s tests/scripts -v`,
and `dotnet test tests/Optiscaler-Client.Tests/Optiscaler-Client.Tests.csproj -c Release`. Keep
format placeholders in the same order as English and see
[`docs/translation-glossary.md`](docs/translation-glossary.md) for the term glossary, the
same-as-English allowlist rules, and the English-draft behavior.

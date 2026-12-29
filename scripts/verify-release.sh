#!/usr/bin/env bash
# Verify the integrity, Sigstore signature and build provenance of release assets.
set -euo pipefail

REPO="${RELEASE_REPO:-Optiscaler-Client/Optiscaler-Client}"
TAG=""
DIR=""
SKIP_DOWNLOAD=0
DOWNLOAD_REQUESTED=0
TEMP_DIR=""

die() {
  printf 'error: %s\n' "$*" >&2
  exit 1
}

usage() {
  cat <<'EOF'
Usage: scripts/verify-release.sh [OPTIONS] [TAG_OR_VERSION]

Download the assets for an OptiScaler Client release (or verify a directory that
already contains them), then run:

  1. sha256sum -c SHA256SUMS
  2. cosign verify-blob on SHA256SUMS / SHA256SUMS.sigstore.json
  3. gh attestation verify on every asset in the directory

Options:
  -t, --tag TAG          Release tag to download, e.g. OptiscalerClient-1.2.0.
                         A bare version such as 1.2.0 is normalized to the tag.
                         Without a tag, the latest release is downloaded.
  -d, --dir DIR          Directory containing the assets. If DIR already has
                         SHA256SUMS and no --tag is given, it is verified in place
                         without downloading. Otherwise assets are downloaded into
                         it (created when missing).
      --repo OWNER/REPO  GitHub repository (default: Optiscaler-Client/Optiscaler-Client).
      --download         Force downloading into --dir even if SHA256SUMS is present.
      --skip-download    Never download; verify files already present in --dir.
  -h, --help             Show this help.

Environment:
  RELEASE_REPO           Default value for --repo.

Examples:
  scripts/verify-release.sh 1.2.0
  scripts/verify-release.sh --tag OptiscalerClient-1.2.0 --dir ./release-assets
  scripts/verify-release.sh --dir ./release-assets

Requirements: gh, cosign and sha256sum on PATH. The identity check expects the
signature to come from .github/workflows/release.yml in the given repository
with the GitHub Actions OIDC issuer.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    -t|--tag)
      [[ $# -ge 2 ]] || die "--tag requires a value"
      TAG="$2"
      shift 2
      ;;
    --tag=*)
      TAG="${1#*=}"
      shift
      ;;
    -d|--dir)
      [[ $# -ge 2 ]] || die "--dir requires a value"
      DIR="$2"
      shift 2
      ;;
    --dir=*)
      DIR="${1#*=}"
      shift
      ;;
    --repo)
      [[ $# -ge 2 ]] || die "--repo requires a value"
      REPO="$2"
      shift 2
      ;;
    --repo=*)
      REPO="${1#*=}"
      shift
      ;;
    --download)
      DOWNLOAD_REQUESTED=1
      shift
      ;;
    --skip-download)
      SKIP_DOWNLOAD=1
      shift
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    --)
      shift
      break
      ;;
    -*)
      die "unknown option: $1 (try --help)"
      ;;
    *)
      if [[ -d "$1" && -z "$TAG" && -z "$DIR" ]]; then
        DIR="$1"
      elif [[ -z "$TAG" ]]; then
        TAG="$1"
      else
        die "unexpected argument: $1"
      fi
      shift
      ;;
  esac
done

if [[ $# -gt 0 ]]; then
  [[ -z "$TAG" ]] || die "unexpected argument: $1"
  TAG="$1"
fi

[[ -n "$REPO" ]] || die "repository must not be empty"

if [[ -n "$TAG" && "$TAG" != OptiscalerClient-* ]]; then
  TAG="OptiscalerClient-${TAG}"
fi

if [[ -z "$DIR" ]]; then
  [[ "$SKIP_DOWNLOAD" -eq 0 ]] || die "--skip-download requires --dir DIR"
  DIR="$(mktemp -d "${TMPDIR:-/tmp}/optiscaler-verify.XXXXXX")"
  TEMP_DIR="$DIR"
  trap 'rm -rf "$TEMP_DIR"' EXIT
fi

SHOULD_DOWNLOAD=0
if [[ "$SKIP_DOWNLOAD" -eq 0 ]]; then
  if [[ "$DOWNLOAD_REQUESTED" -eq 1 || -n "$TAG" ]]; then
    SHOULD_DOWNLOAD=1
  elif [[ ! -f "$DIR/SHA256SUMS" ]]; then
    SHOULD_DOWNLOAD=1
  fi
fi

if [[ "$SHOULD_DOWNLOAD" -eq 1 ]]; then
  command -v gh >/dev/null 2>&1 || die "gh is required to download release assets"
  mkdir -p "$DIR"
  if [[ -n "$TAG" ]]; then
    printf '==> Downloading %s from %s into %s\n' "$TAG" "$REPO" "$DIR"
    gh release download "$TAG" --repo "$REPO" --dir "$DIR" --clobber
  else
    printf '==> Downloading latest release from %s into %s\n' "$REPO" "$DIR"
    gh release download --repo "$REPO" --dir "$DIR" --clobber
  fi
fi

command -v sha256sum >/dev/null 2>&1 || die "sha256sum is required"
command -v cosign >/dev/null 2>&1 || die "cosign is required to verify SHA256SUMS.sigstore.json"
command -v gh >/dev/null 2>&1 || die "gh is required to verify build provenance attestations"

[[ -s "$DIR/SHA256SUMS" ]] || die "missing $DIR/SHA256SUMS"
[[ -s "$DIR/SHA256SUMS.sigstore.json" ]] || die "missing $DIR/SHA256SUMS.sigstore.json"
[[ -s "$DIR/sbom.cdx.json" ]] || die "missing $DIR/sbom.cdx.json"

printf '==> Verifying SHA-256 checksums\n'
( cd "$DIR" && sha256sum -c SHA256SUMS )

printf '==> Verifying Sigstore signature on SHA256SUMS\n'
# shellcheck disable=SC2016 # sed script intentionally uses single quotes so $ and \ stay literal
REPO_ESCAPED="$(printf '%s' "$REPO" | sed 's/[.[\*^$()+?{}|]/\\&/g')"
IDENTITY_REGEXP="^https://github\\.com/${REPO_ESCAPED}/\\.github/workflows/release\\.yml@refs/(heads|tags)/.*$"
cosign verify-blob \
  --bundle "$DIR/SHA256SUMS.sigstore.json" \
  --certificate-identity-regexp "$IDENTITY_REGEXP" \
  --certificate-oidc-issuer "https://token.actions.githubusercontent.com" \
  "$DIR/SHA256SUMS"

printf '==> Verifying GitHub build provenance attestations\n'
mapfile -t ASSETS < <(find "$DIR" -maxdepth 1 -type f -print | sort)
[[ "${#ASSETS[@]}" -gt 0 ]] || die "no files found in $DIR"
for asset in "${ASSETS[@]}"; do
  name="$(basename "$asset")"
  if gh attestation verify "$asset" --repo "$REPO" >/dev/null; then
    printf '    OK %s\n' "$name"
  else
    die "attestation verification failed for $name"
  fi
done

printf '==> All release verification checks passed for %s\n' "${TAG:-$DIR}"

#!/usr/bin/env python3
"""Validate translation key parity and report untranslated keys.

Hard failures: missing/extra keys, duplicate keys, empty values, placeholder mismatch,
and help-pages.json keys that do not exist in Strings.en.axaml.
Soft report (warnings only): keys whose value is identical to English, so translators can
spot leftovers without blocking brand/technical names.
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
LANG_DIR = ROOT / "Languages"
ENTRY_RE = re.compile(r'<x:String\s+x:Key="([^"]+)"\s*>(.*?)</x:String>', re.DOTALL)
PLACEHOLDER_RE = re.compile(r"\{(\d+)(?:[^}]*)\}")

# Values that are intentionally identical across languages: product/mod names, vendor and
# graphics-technology acronyms, and repository/component identifiers. Everything else that still
# matches English is reported as soft translation debt; only add a key here when translating it
# would actually be wrong. Keep grouped by rationale so reviewers can justify new exceptions.
ALLOW_SAME_AS_EN = {
    # Application/product names and mod/component names (never translated).
    "TxtAppTitle", "TxtDlssEnabler", "TxtStreamline", "TxtOptiScaler", "TxtOptiPatcher",
    "TxtFakenvapi", "TxtNukemFG", "TxtReShade", "TxtHelixSRTitle",
    "TxtCacheSidebarHelixSr", "TxtCacheSidebarFsr4Dll", "TxtCacheSidebarFakenvapi",
    "TxtCacheSidebarNukemFg", "TxtFilterNukemFgDll",
    # Source repositories / community build identifiers.
    "TxtCacheSectionAmdNrBridge", "TxtCacheSectionDlssNr",
    # Storefront names kept as their official brand names.
    "TxtSteam", "TxtEpic", "TxtGog",
    # Graphics technology acronyms and GPU vendor labels.
    "TxtDLSS", "TxtFSR", "TxtXeSS", "TxtGPU", "TxtGPUAmd", "TxtGPUIntel", "TxtGPUNvidia",
    # Frame-generation output labels made only of product/acronym tokens.
    "TxtFgOutputFsrFg", "TxtFgOutputXeFg", "TxtFgOutputNukem",
    "TxtFgOutputDlssG", "TxtFgOutputDlssGWithNvngx",
    # Language-neutral: a value plus the VRAM acronym, and the release-channel tag.
    "TxtHelpSystemVramFormat", "TxtBadgeBeta",
}

def parse(path):
    text = path.read_text(encoding="utf-8")
    entries = ENTRY_RE.findall(text)
    keys = [k for k, _ in entries]
    duplicated = sorted({k for k in keys if keys.count(k) > 1})
    return dict(entries), duplicated

def main():
    en, en_dup = parse(LANG_DIR / "Strings.en.axaml")
    errors = []
    warnings = []
    if en_dup:
        errors.append(f"Strings.en.axaml duplicate keys: {', '.join(en_dup)}")

    for path in sorted(LANG_DIR.glob("Strings.*.axaml")):
        if path.name == "Strings.en.axaml":
            continue
        values, dup = parse(path)
        if dup:
            errors.append(f"{path.name} duplicate keys: {', '.join(dup)}")
        missing = sorted(set(en) - set(values))
        extra = sorted(set(values) - set(en))
        if missing:
            errors.append(f"{path.name} missing keys: {', '.join(missing)}")
        if extra:
            errors.append(f"{path.name} extra keys: {', '.join(extra)}")
        for key, value in values.items():
            if not value.strip():
                errors.append(f"{path.name} empty value: {key}")
            if key in en:
                en_ph = sorted(set(PLACEHOLDER_RE.findall(en[key])))
                tr_ph = sorted(set(PLACEHOLDER_RE.findall(value)))
                if en_ph != tr_ph:
                    errors.append(f"{path.name} placeholder mismatch in {key}: {tr_ph} != {en_ph}")
                if value == en[key] and key not in ALLOW_SAME_AS_EN:
                    warnings.append(f"{path.name} likely untranslated: {key}")

    help_pages = json.loads((ROOT / "assets/configs/help-pages.json").read_text(encoding="utf-8"))
    def walk(node, trail="root"):
        if isinstance(node, dict):
            for key, value in node.items():
                if key.endswith("Key") and isinstance(value, str) and value:
                    if value not in en:
                        errors.append(f"help-pages.json {trail}.{key} references missing key {value}")
                else:
                    walk(value, f"{trail}.{key}")
        elif isinstance(node, list):
            for i, value in enumerate(node):
                walk(value, f"{trail}[{i}]")
    walk(help_pages)

    for warning in warnings:
        print(f"::warning::{warning}")
    if errors:
        print("Localization checks failed:", file=sys.stderr)
        for error in errors:
            print(f"  - {error}", file=sys.stderr)
        return 1
    print(f"Localization checks passed ({len(en)} keys, {len(warnings)} soft warnings).")
    return 0

if __name__ == "__main__":
    sys.exit(main())

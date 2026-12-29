#!/usr/bin/env python3
"""Add a new Txt* localization key to every Strings.*.axaml file.

Usage:
    python3 scripts/add-localization-key.py TxtKey "English text"
    python3 scripts/add-localization-key.py TxtKey "English text" --translation tr="Türkçe metin"

Every language file gets the same key so key parity stays green. By default non-English
languages receive the English text as a draft (matching the existing translation-debt
workflow); pass --no-english-draft to require an explicit --translation for every language.
Duplicate keys in any language file are refused without writing anything.
"""
from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path

KEY_RE = re.compile(r"^Txt[A-Za-z0-9_]+$")
ENTRY_RE = re.compile(r'<x:String\s+x:Key="([^"]+)"\s*>(.*?)</x:String>', re.DOTALL)


def _xml_escape(text: str) -> str:
    return (
        text.replace("&", "&amp;")
        .replace("<", "&lt;")
        .replace(">", "&gt;")
        .replace("\r\n", "\n")
        .replace("\r", "\n")
        .replace("\n", "&#10;")
    )


def _indentation_for(text: str) -> str:
    match = None
    for match in re.finditer(r"^(\s*)<x:String\b", text, re.MULTILINE):
        pass
    return match.group(1) if match else "    "


def _insert_entry(text: str, key: str, value: str) -> str:
    closing = "</ResourceDictionary>"
    if closing not in text:
        raise ValueError("missing </ResourceDictionary> closing tag")

    entry = f'{_indentation_for(text)}<x:String x:Key="{key}">{_xml_escape(value)}</x:String>\n'
    before, after = text.rsplit(closing, 1)
    if before and not before.endswith("\n"):
        before += "\n"
    return before + entry + closing + after


def add_key(root: Path, key: str, english_text: str, *, english_draft: bool = True,
            translations: dict[str, str] | None = None) -> list[Path]:
    if not KEY_RE.match(key):
        raise ValueError(f"invalid key '{key}' (must match {KEY_RE.pattern})")
    if not english_text.strip():
        raise ValueError("English text must not be empty")

    translations = translations or {}
    lang_dir = root / "Languages"
    files = sorted(lang_dir.glob("Strings.*.axaml"))
    if not files:
        raise ValueError(f"no Strings.*.axaml files under {lang_dir}")

    languages = {path.name[len("Strings."):-len(".axaml")]: path for path in files}
    explicit = {}
    for language, value in translations.items():
        if language not in languages:
            raise ValueError(f"unknown language '{language}' (expected one of: {', '.join(sorted(languages))})")
        if not value.strip():
            raise ValueError(f"translation for '{language}' must not be empty")
        explicit[language] = value

    if not english_draft:
        missing = [lang for lang in sorted(languages) if lang != "en" and lang not in explicit]
        if missing:
            raise ValueError(
                "--no-english-draft requires --translation for every non-English language; missing: "
                + ", ".join(missing))

    parsed: dict[str, str] = {}
    for language, path in languages.items():
        text = path.read_text(encoding="utf-8")
        keys = [match.group(1) for match in ENTRY_RE.finditer(text)]
        if key in keys:
            raise ValueError(f"duplicate key '{key}' already exists in {path.name}")
        parsed[language] = text

    updated: dict[str, str] = {}
    for language, path in languages.items():
        if language == "en":
            value = english_text
        else:
            value = explicit.get(language, english_text if english_draft else "")
        updated[path] = _insert_entry(parsed[language], key, value)

    # Only write after every file validated successfully.
    written: list[Path] = []
    for path, text in updated.items():
        path.write_text(text, encoding="utf-8")
        written.append(path)
    return written


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Add a new key to all Strings.*.axaml files.")
    parser.add_argument("key", help="key name, e.g. TxtCacheNoVersionsCached")
    parser.add_argument("english_text", help="English value for Strings.en.axaml")
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parent.parent,
                        help="repository root containing Languages/ (default: repo root)")
    parser.add_argument("--english-draft", dest="english_draft", action="store_true", default=True,
                        help="write the English text as a draft placeholder to non-English files (default)")
    parser.add_argument("--no-english-draft", dest="english_draft", action="store_false",
                        help="require an explicit --translation for every non-English language")
    parser.add_argument("--translation", action="append", default=[], metavar="LANG=TEXT",
                        help="explicit translation, repeatable (e.g. --translation tr=Metin)")
    args = parser.parse_args(argv)

    translations: dict[str, str] = {}
    for item in args.translation:
        if "=" not in item:
            parser.error(f"--translation expects LANG=TEXT, got '{item}'")
        language, value = item.split("=", 1)
        if language in translations:
            parser.error(f"duplicate --translation for '{language}'")
        translations[language] = value

    try:
        written = add_key(args.root, args.key, args.english_text,
                          english_draft=args.english_draft, translations=translations)
    except ValueError as error:
        print(f"add-localization-key: {error}", file=sys.stderr)
        return 1

    print(f"Added {args.key} to {len(written)} language files.")
    return 0


if __name__ == "__main__":
    sys.exit(main())

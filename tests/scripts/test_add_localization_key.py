#!/usr/bin/env python3
"""Tests for scripts/add-localization-key.py using temp copies of language files."""
from __future__ import annotations

import importlib.util
import re
import shutil
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "scripts" / "add-localization-key.py"

spec = importlib.util.spec_from_file_location("add_localization_key", SCRIPT)
module = importlib.util.module_from_spec(spec)
assert spec.loader is not None
spec.loader.exec_module(module)

ENTRY_RE = re.compile(r'<x:String\s+x:Key="([^"]+)"\s*>(.*?)</x:String>', re.DOTALL)


class AddLocalizationKeyTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.root = Path(self._tmp.name)
        shutil.copytree(ROOT / "Languages", self.root / "Languages")

    def tearDown(self) -> None:
        self._tmp.cleanup()

    def entries(self, language: str) -> list[tuple[str, str]]:
        text = (self.root / "Languages" / f"Strings.{language}.axaml").read_text(encoding="utf-8")
        return ENTRY_RE.findall(text)

    def test_adds_key_to_all_languages_on_repeated_lines_with_escaping(self) -> None:
        written = module.add_key(self.root, "TxtTestMergedLine", 'Line 1 & <tag>\nLine "2"')
        self.assertEqual(15, len(written))

        for path in sorted((self.root / "Languages").glob("Strings.*.axaml")):
            text = path.read_text(encoding="utf-8")
            keys = [k for k, _ in ENTRY_RE.findall(text)]
            self.assertEqual(1, keys.count("TxtTestMergedLine"), path.name)
            self.assertIn(
                '<x:String x:Key="TxtTestMergedLine">Line 1 &amp; &lt;tag&gt;&#10;Line "2"</x:String>',
                text,
            )
            # Original entries stay intact and no merged lines are introduced.
            for line in text.splitlines():
                if "<x:String" in line:
                    self.assertEqual(1, line.count("<x:String"), f"{path.name}: {line[:80]}")
            self.assertTrue(text.rstrip().endswith("</ResourceDictionary>"))

    def test_refuses_duplicate_without_modifying_any_file(self) -> None:
        before = {p.name: p.read_text(encoding="utf-8") for p in (self.root / "Languages").glob("*.axaml")}
        with self.assertRaises(ValueError):
            module.add_key(self.root, "TxtError", "Duplicate")
        after = {p.name: p.read_text(encoding="utf-8") for p in (self.root / "Languages").glob("*.axaml")}
        self.assertEqual(before, after)

    def test_explicit_translations_and_no_english_draft(self) -> None:
        langs = sorted(p.name[len("Strings."):-len(".axaml")]
                       for p in (self.root / "Languages").glob("Strings.*.axaml"))
        translations = {lang: f"{lang}-value" for lang in langs if lang != "en"}
        module.add_key(self.root, "TxtTestExplicit", "English", english_draft=False,
                       translations=translations)
        values = dict(self.entries("en"))
        self.assertEqual("English", values["TxtTestExplicit"])
        self.assertEqual("tr-value", dict(self.entries("tr"))["TxtTestExplicit"])

    def test_no_english_draft_requires_all_translations(self) -> None:
        with self.assertRaises(ValueError):
            module.add_key(self.root, "TxtTestMissing", "English", english_draft=False,
                           translations={"tr": "x"})

    def test_cli_rejects_invalid_key_and_empty_text(self) -> None:
        self.assertEqual(1, module.main(["not-a-key", "Text", "--root", str(self.root)]))
        self.assertEqual(1, module.main(["TxtTestEmpty", "  ", "--root", str(self.root)]))


if __name__ == "__main__":
    unittest.main()

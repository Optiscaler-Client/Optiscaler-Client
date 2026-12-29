#!/usr/bin/env python3
"""Fixture-based tests for the repository shell helper scripts.

Each test copies the script under test into a temporary fake repository so the
real working tree is never modified.
"""
from __future__ import annotations

import json
import os
import shutil
import stat
import subprocess
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def run_script(script: Path, *args: str) -> subprocess.CompletedProcess[str]:
    return subprocess.run(
        ["bash", str(script), *args],
        capture_output=True,
        text=True,
        check=False,
    )


class ShellScriptTestCase(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory()
        self.root = Path(self._tmp.name)
        (self.root / "scripts").mkdir()
        (self.root / "packaging" / "flatpak" / "flathub").mkdir(parents=True)

    def tearDown(self) -> None:
        self._tmp.cleanup()

    def install_script(self, name: str) -> Path:
        target = self.root / "scripts" / name
        shutil.copy2(ROOT / "scripts" / name, target)
        return target


class CheckPackageLockTests(ShellScriptTestCase):
    def write_fixture(
        self,
        *,
        package_versions: dict[str, str] | None = None,
        csproj_refs: list[tuple[str, str | None]] | None = None,
        nix_versions: dict[str, str] | None = None,
        flatpak_versions: dict[str, str] | None = None,
    ) -> None:
        package_versions = package_versions if package_versions is not None else {
            "Avalonia": "11.3.12",
            "YamlDotNet": "18.1.2",
        }
        csproj_refs = csproj_refs if csproj_refs is not None else [
            ("Avalonia", None),
            ("YamlDotNet", None),
        ]
        nix_versions = nix_versions if nix_versions is not None else dict(package_versions)
        flatpak_versions = flatpak_versions if flatpak_versions is not None else dict(package_versions)

        props = ['<Project>', '  <PropertyGroup>',
                 '    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>',
                 '  </PropertyGroup>', '  <ItemGroup>']
        for name, version in package_versions.items():
            props.append(f'    <PackageVersion Include="{name}" Version="{version}" />')
        props.extend(['  </ItemGroup>', '</Project>'])
        (self.root / "Directory.Packages.props").write_text("\n".join(props), encoding="utf-8")

        refs = ['<Project Sdk="Microsoft.NET.Sdk">', '  <ItemGroup>']
        for name, version in csproj_refs:
            if version is None:
                refs.append(f'    <PackageReference Include="{name}" />')
            else:
                refs.append(f'    <PackageReference Include="{name}" Version="{version}" />')
        refs.extend(['  </ItemGroup>', '</Project>'])
        (self.root / "OptiscalerClient.csproj").write_text("\n".join(refs), encoding="utf-8")

        nix = [{"pname": name, "version": version, "hash": "sha256-test"}
               for name, version in nix_versions.items()]
        (self.root / "nix-deps.json").write_text(json.dumps(nix), encoding="utf-8")

        flatpak = []
        for name, version in flatpak_versions.items():
            lower = name.lower()
            flatpak.append({
                "type": "file",
                "url": f"https://api.nuget.org/v3-flatcontainer/{lower}/{version}/{lower}.{version}.nupkg",
            })
        (self.root / "packaging" / "flatpak" / "flathub" / "nuget-sources.json").write_text(
            json.dumps(flatpak), encoding="utf-8"
        )

    def test_success_with_central_versions(self) -> None:
        self.write_fixture()
        result = run_script(self.install_script("check-package-lock.sh"))
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn("2 direct references", result.stdout)

    def test_detects_nix_drift(self) -> None:
        self.write_fixture(nix_versions={"Avalonia": "11.3.12", "YamlDotNet": "17.0.0"})
        result = run_script(self.install_script("check-package-lock.sh"))
        self.assertNotEqual(0, result.returncode)
        self.assertIn("nix-deps.json has YamlDotNet 17.0.0", result.stderr)

    def test_detects_flatpak_drift_and_missing_entry(self) -> None:
        self.write_fixture(flatpak_versions={"Avalonia": "11.3.12"})
        result = run_script(self.install_script("check-package-lock.sh"))
        self.assertNotEqual(0, result.returncode)
        self.assertIn("nuget-sources.json is missing YamlDotNet 18.1.2", result.stderr)

    def test_detects_inline_version_in_csproj(self) -> None:
        self.write_fixture(csproj_refs=[("Avalonia", "11.3.12"), ("YamlDotNet", None)])
        result = run_script(self.install_script("check-package-lock.sh"))
        self.assertNotEqual(0, result.returncode)
        self.assertIn("inline Version on PackageReference 'Avalonia'", result.stderr)

    def test_detects_missing_package_version(self) -> None:
        self.write_fixture(
            package_versions={"Avalonia": "11.3.12"},
            csproj_refs=[("Avalonia", None), ("YamlDotNet", None)],
            nix_versions={"Avalonia": "11.3.12", "YamlDotNet": "18.1.2"},
            flatpak_versions={"Avalonia": "11.3.12", "YamlDotNet": "18.1.2"},
        )
        result = run_script(self.install_script("check-package-lock.sh"))
        self.assertNotEqual(0, result.returncode)
        self.assertIn("missing a PackageVersion for YamlDotNet", result.stderr)

    def test_real_repository_passes(self) -> None:
        result = run_script(ROOT / "scripts" / "check-package-lock.sh")
        self.assertEqual(0, result.returncode, result.stderr)


class CheckVersionDriftTests(ShellScriptTestCase):
    def write_fixture(
        self,
        *,
        version: str = "1.2.3",
        file_version: str = "1.2.3",
        assembly_version: str = "1.2.3",
        flake: str = "1.2.3",
        pkgver: str = "1.2.3",
        flatpak_tag: str = "1.2.3",
        metainfo: str = "1.2.3",
        readme: str = "1.2.3",
        placeholder_commit: bool = False,
    ) -> None:
        csproj = f"""<Project>
  <PropertyGroup>
    <Version>{version}</Version>
    <FileVersion>{file_version}</FileVersion>
    <AssemblyVersion>{assembly_version}</AssemblyVersion>
  </PropertyGroup>
</Project>
"""
        (self.root / "OptiscalerClient.csproj").write_text(csproj, encoding="utf-8")
        (self.root / "flake.nix").write_text(
            f'{{\n  version = "{flake}";\n}}\n', encoding="utf-8"
        )
        (self.root / "packaging" / "aur").mkdir(parents=True)
        (self.root / "packaging" / "aur" / "PKGBUILD").write_text(
            f"pkgver={pkgver}\npkgrel=1\n", encoding="utf-8"
        )
        commit = "0" * 40 if placeholder_commit else "a" * 40
        (self.root / "packaging" / "flatpak" / "flathub"
         / "io.github.optiscaler_client.Optiscaler_Client.yml").write_text(
            f"modules:\n  - sources:\n      tag: OptiscalerClient-{flatpak_tag}\n"
            f"      commit: {commit}\n",
            encoding="utf-8",
        )
        (self.root / "packaging" / "flatpak" / "flathub"
         / "io.github.optiscaler_client.Optiscaler_Client.metainfo.xml").write_text(
            f'<component><releases><release version="{metainfo}" /></releases></component>\n',
            encoding="utf-8",
        )
        (self.root / "README.md").write_text(
            f"[badge](https://github.com/example/repo/releases/tag/OptiscalerClient-{readme})\n",
            encoding="utf-8",
        )

    def test_matching_versions_produce_no_warnings(self) -> None:
        self.write_fixture()
        result = run_script(self.install_script("check-version-drift.sh"))
        self.assertEqual(0, result.returncode)
        self.assertNotIn("::warning::", result.stdout)
        self.assertIn("Version-drift check complete for 1.2.3", result.stdout)

    def test_reports_each_drift_but_always_succeeds(self) -> None:
        self.write_fixture(
            file_version="1.2.2",
            assembly_version="1.2.1",
            flake="1.2.0",
            pkgver="1.1.9",
            flatpak_tag="1.1.8",
            metainfo="1.1.7",
            readme="1.1.6",
        )
        result = run_script(self.install_script("check-version-drift.sh"))
        self.assertEqual(0, result.returncode)
        for label in ("<FileVersion>", "<AssemblyVersion>", "flake.nix", "PKGBUILD",
                      "Flathub manifest tag", "metainfo", "README release badge"):
            self.assertIn(label, result.stdout)

    def test_reports_placeholder_flathub_commit(self) -> None:
        self.write_fixture(placeholder_commit=True)
        result = run_script(self.install_script("check-version-drift.sh"))
        self.assertEqual(0, result.returncode)
        self.assertIn("placeholder commit", result.stdout)

    def test_missing_version_warns_and_exits_zero(self) -> None:
        (self.root / "OptiscalerClient.csproj").write_text(
            "<Project><PropertyGroup></PropertyGroup></Project>", encoding="utf-8"
        )
        result = run_script(self.install_script("check-version-drift.sh"))
        self.assertEqual(0, result.returncode)
        self.assertIn("Could not read <Version>", result.stdout)


class VerifyPublishDirTests(ShellScriptTestCase):
    def setUp(self) -> None:
        super().setUp()
        self.script = self.install_script("verify-publish-dir.sh")
        self.publish_dir = self.root / "publish"
        self.publish_dir.mkdir()
        self.binary = self.publish_dir / "OptiscalerClient"
        # Copy a real executable so `file` (when present) recognizes ELF magic.
        system_true = Path("/bin/true")
        if system_true.exists():
            shutil.copy2(system_true, self.binary)
        else:
            self.binary.write_bytes(b"\x7fELF" + b"\x00" * 64)
        self.binary.chmod(self.binary.stat().st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)
        (self.publish_dir / "optiscaler-client.version").write_text("1.2.3\n", encoding="utf-8")

    def test_success(self) -> None:
        result = run_script(self.script, str(self.publish_dir), "1.2.3")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn("Verified", result.stdout)

    def test_custom_binary_name(self) -> None:
        renamed = self.publish_dir / "custom-bin"
        self.binary.rename(renamed)
        result = run_script(self.script, str(self.publish_dir), "1.2.3", "custom-bin")
        self.assertEqual(0, result.returncode, result.stderr)

    def test_missing_arguments_usage_error(self) -> None:
        result = run_script(self.script, str(self.publish_dir))
        self.assertEqual(1, result.returncode)
        self.assertIn("usage:", result.stderr)

    def test_missing_directory(self) -> None:
        result = run_script(self.script, str(self.root / "missing"), "1.2.3")
        self.assertEqual(1, result.returncode)
        self.assertIn("does not exist", result.stderr)

    def test_missing_or_non_executable_binary(self) -> None:
        self.binary.chmod(0o644)
        result = run_script(self.script, str(self.publish_dir), "1.2.3")
        self.assertEqual(1, result.returncode)
        self.assertIn("missing or not executable", result.stderr)

    def test_missing_marker(self) -> None:
        (self.publish_dir / "optiscaler-client.version").unlink()
        result = run_script(self.script, str(self.publish_dir), "1.2.3")
        self.assertEqual(1, result.returncode)
        self.assertIn("missing version marker", result.stderr)

    def test_stale_version_marker(self) -> None:
        result = run_script(self.script, str(self.publish_dir), "1.2.4")
        self.assertEqual(1, result.returncode)
        self.assertIn("stale publish output", result.stderr)
        self.assertIn("1.2.3", result.stderr)

    def test_rejects_non_executable_file_format(self) -> None:
        if shutil.which("file") is None:
            self.skipTest("file(1) is not installed")
        self.binary.write_text("#!/bin/sh\necho not a binary\n", encoding="utf-8")
        self.binary.chmod(0o755)
        result = run_script(self.script, str(self.publish_dir), "1.2.3")
        self.assertEqual(1, result.returncode)
        self.assertIn("not a recognized executable binary", result.stderr)


class CheckHardcodedColorsTests(ShellScriptTestCase):
    def write_views(self, files: dict[str, str]) -> None:
        views = self.root / "Views"
        views.mkdir(exist_ok=True)
        for priority in ("ManageGameWindow.axaml", "Presentation/GamesView.axaml"):
            target = views / priority
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text("", encoding="utf-8")
        for rel_path, content in files.items():
            target = views / rel_path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text(content, encoding="utf-8")

    def test_success_below_threshold_with_priority_clean(self) -> None:
        self.write_views({
            "Sample.axaml": '<Border Background="#123456"/>',
        })
        result = run_script(self.install_script("check-hardcoded-colors.sh"))
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn("1/55", result.stdout)

    def test_fails_above_threshold(self) -> None:
        self.write_views({
            "Sample.axaml": "\n".join(f'<Border Background="#12345{i:01d}"/>' for i in range(56)),
        })
        result = run_script(self.install_script("check-hardcoded-colors.sh"))
        self.assertNotEqual(0, result.returncode)
        self.assertIn("threshold: 55", result.stderr)

    def test_fails_when_priority_view_has_hardcoded_color(self) -> None:
        self.write_views({
            "ManageGameWindow.axaml": '<Border Background="#123456"/>',
        })
        result = run_script(self.install_script("check-hardcoded-colors.sh"))
        self.assertNotEqual(0, result.returncode)
        self.assertIn("Priority", result.stderr)

    def test_real_repository_passes(self) -> None:
        result = run_script(ROOT / "scripts" / "check-hardcoded-colors.sh")
        self.assertEqual(0, result.returncode, result.stderr)


if __name__ == "__main__":
    unittest.main()

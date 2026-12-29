# ✦ OptiScaler Client

[![GitHub Release](https://img.shields.io/github/v/release/Optiscaler-Client/Optiscaler-Client?style=flat-square&color=8A2BE2)](https://github.com/Optiscaler-Client/Optiscaler-Client/releases/tag/OptiscalerClient-1.2.0)
[![License: GPL-3.0-or-later](https://img.shields.io/badge/License-GPL--3.0--or--later-yellow.svg?style=flat-square)](LICENSE)
[![Platform: Windows](https://img.shields.io/badge/Platform-Windows-0078D4?style=flat-square&logo=windows)](https://www.microsoft.com/windows)
[![Platform: Linux](https://img.shields.io/badge/Platform-Linux-E95420?style=flat-square&logo=linux)](https://www.linux.org)
[![ko-fi](https://img.shields.io/badge/Ko--fi-Support%20this%20project-FF5E5B?style=flat-square&logo=ko-fi&logoColor=white)](https://ko-fi.com/agustinm28)

> **⚠️ Disclaimer:** This is **not** an official OptiScaler project. I am not affiliated with the OptiScaler team. This is a personal project developed without any commercial purpose. Anyone is free to try and use this software at their own risk.

**OptiScaler Client** is a modern, high-performance desktop utility designed to simplify the installation, management, and update of the **OptiScaler** mod across your entire game library. Built with **C#** and **Avalonia UI**.

> If this project saved you some time, consider [buying me a coffee ☕](https://ko-fi.com/agustinm28) — totally optional, no strings attached.

---

## Screenshots

* Main window
  
<img width="2560" height="1437" alt="optic-1" src="https://github.com/user-attachments/assets/f60226eb-ce53-48b0-a672-3824dd6b691d" />

* Game management

<img width="1810" height="735" alt="optic-2" src="https://github.com/user-attachments/assets/099a0f6c-3a0f-49d7-ae70-f8331f0f1415" />

* Game management after installation

<img width="1810" height="750" alt="optic-3" src="https://github.com/user-attachments/assets/726f345b-1097-469f-b567-7eee0fc469e5" />

---

## 🚀 Key Features

### Game Discovery

- **Multi-Platform Auto-Scanner** — Scans **Steam, Epic Games, GOG, EA, Ubisoft, Battle.net, Heroic, itch.io, and Xbox/Microsoft Store** libraries in parallel. On Linux, **Steam**, **Heroic** (Epic Games, GOG), **Lutris**, and **itch.io** are scanned automatically.
- **Custom Folder Scanning** — Add any folder as a scan source for DRM-free or standalone games.
- **Manual Game Addition** — Add games by selecting the executable directly.
- **Drive Root Filtering** — Limit scanning to specific drives.
- **Smart Exclusions** — Pre-configured exclusions for non-game entries (e.g., Wallpaper Engine, Steamworks Redistributables).
- **Cover Art Fetching** — Automatically fetches game cover art from Steam API and SteamGridDB with local caching.

### Installation & Uninstallation

- **Quick Install / Uninstall** — One-click toggle per game directly from the main view. Automatically downloads components if not cached.
- **Auto Install** — Detects game directory structure automatically, including **UE5/Phoenix** game layouts.
- **Manual Install** — Select the target executable manually for non-standard game structures.
- **Bulk Install** — Install OptiScaler across multiple games at once with platform filtering, component selection, and profile application.
- **Injection Method Selection** — Choose the DLL injection method: `dxgi.dll`, `winmm.dll`, `d3d12.dll`, `dbghelp.dll`, `version.dll`, `wininet.dll`, `winhttp.dll`.
- **Backup & Restore** — Original game files are backed up before installation and restored on uninstall.

### Component Management

- **OptiScaler** — Core upscaling mod with stable, beta, and nightly version channels.
- **Fakenvapi** — Compatibility layer for **AMD/Intel GPUs**, installed alongside OptiScaler when needed.
- **Nukem's DLSSG-to-FSR3** — Frame generation bridge that converts DLSS Frame Gen to FSR3.
- **FSR 4 DLL (Swap)** — Switch between INT8 and FP8 FSR 4 builds, or just swap the game's FSR 4 files directly without installing OptiScaler. Supports importing custom FSR 4 DLL versions.
- **OptiPatcher** — ASI plugin loader, automatically configured with `LoadAsiPlugins=true` in OptiScaler.ini.
- **DLSS Enabler** — Optional Frame Generation / Multi Frame Generation support, downloaded from an unofficial mirror since official builds are Nexus Mods-only.

### Performance & Stability

- **Services optimization pass** — Thread-safe caches and lifecycle fixes, GPU detection caching, atomic/locked persistence, and reduced repeated directory enumeration, hashing and regex compilation across scanners and analyzers.
- **XeSS Frame Generation** — Now offered when OptiScaler bundles the XeSS runtime (not only when the game ships `libxess_fg.dll`/`libxell.dll` natively), and the XeSS MFG unlock plugin (`XeFGUnlock.asi`) is correctly loaded via `[Plugins] LoadAsiPlugins`.

### Game Management Shortcuts

- **Output Upscaler Selector** — Override a game's upscaling technology (Default, FSR 2/3/4, XeSS, DLSS) directly from the Manage window, without opening Profiles.
- **Upscaling Quality Selector** — Override the upscaler's input resolution (Game controlled, Native AA, Ultra Quality, Quality, Balanced, Performance, Ultra Performance, or a custom scale factor) directly from the Manage window.
- **Frame Generation & Multi Frame Generation** — Pick a Frame Generation technology and multiplier (x3–x6 for DLSS-G output) with automatic path/nvngx/Streamline setup, or use Advanced Options for manual control. Includes DLSS Enabler support for Multi Frame Generation.
- **Spoofing Toggle** — Enable or disable vendor spoofing per game, with an Auto default.

### Experimental Features

Optional integrations, enabled from **Settings → Experimental**:

- **RenoDx Addons** — Automatically fetches the per-game RenoDx addon for use with ReShade.
- **Nvidia Neural Rendering Mod for AMD** — Runs danielblnc's unofficial DLSS Neural Rendering mod on AMD GPUs, optionally together with an official OptiScaler build (Stable, Beta or Nightly) through GoldenNights' AMD-NR-bridge.
- **DLSS Frame Generation on RTX 20/30** — Installs sdli1995's unofficial dlssg_for_sm86 mod into games that already ship DLSS Frame Generation, so GeForce RTX 20 and 30 series GPUs can use it. Works with or without OptiScaler, downloaded at a pinned, hash- and signature-verified version. Windows only.

### Profiles

- **OptiScaler Profiles** — Create, edit, clone, and manage INI-based configuration profiles.
- **Easy Mode Editor** — Simple toggle-based interface for common settings.
- **Advanced Mode Editor** — Full section-based settings editor with search and sidebar navigation.
- **Default Profile** — Set a default profile that is applied automatically during Quick Install and Bulk Install.
- **Built-in Default** — "OptiScaler Standard" profile ships out-of-the-box with sensible defaults.
- **Recommended Configuration** — Per-game recommended settings pulled from the OptiScaler compatibility page and the Luma Unreal Engine list, with automatic injection method selection based on community data.
- **Update Without Reinstalling** — Changing a single simple setting offers a lightweight config update instead of a full reinstall.

## Network & Proxy

- Supports system proxy settings and `HTTP_PROXY` / `HTTPS_PROXY` environment variables.
- Also supports explicit proxy configuration from app settings (including auth when required).
- Network settings are persisted in app configuration.

### Settings & Customization

- **Default Versions & Quick Install Settings** — Configure the default OptiScaler, FSR 4, Fakenvapi, OptiPatcher, injection method, upscaler, and frame generation settings applied by Quick Install and when opening Manage.
- **Beta & Nightly Channel Toggles** — Show or hide beta and nightly OptiScaler versions in all version selectors.
- **GPU Detection** — Automatically detects installed GPUs with platform-specific providers and discrete GPU preference logic.
- **Preferred GPU Selection** — Choose which GPU is used for installation decisions.
- **Scan Source Management** — Enable/disable per-platform scanners and configure custom folders.
- **Cache Management** — View and delete cached OptiScaler, FSR 4, Fakenvapi, NukemFG, OptiPatcher, and RenoDX versions, and see total disk usage per component.
- **SteamGridDB Integration** — Optional API key for improved cover art fetching.
- **Clear Application Cache** — Full reset: delete all stored data (games, covers, config, analysis cache).

### UI & UX

- **List & Grid Views** — Switch between compact list and card-based grid layouts (preference saved).
- **Real-Time Search** — Filter games by name as you type.
- **Edit Mode** — Reorder games via drag-and-drop or arrow buttons; hide/show games.
- **Technology Badges** — Visual indicators showing detected DLSS, FSR, XeSS, DLSS Frame Gen versions.
- **Platform Badges** — Icons for each supported game platform.
- **Toast Notifications** — Non-blocking notifications with progress bars for downloads and operations.
- **Status Bar** — Footer with real-time operation feedback and GPU info.
- **Loading Overlays** — Animated indicators during scanning and startup checks.
- **Window State Persistence** — Window size, position, and maximized state are saved across sessions.
- **Configurable Animations** — UI transitions can be disabled in Settings for performance.
- **Collapsible Recommended Config Sidebar** — Collapse the per-game recommended configuration sidebar in Manage to reclaim space.

### Localization

Full interface translation in **15 languages**:

| Language | Language |
|---|---|
| 🇬🇧 English | 🇯🇵 Japanese |
| 🇪🇸 Spanish | 🇰🇷 Korean |
| 🇩🇪 German | 🇳🇱 Dutch |
| 🇫🇷 French | 🇵🇱 Polish |
| 🇮🇹 Italian | 🇷🇺 Russian |
| 🇧🇷 Portuguese (Brazil) | 🇹🇷 Turkish |
| 🇨🇳 Chinese (Simplified) | 🇹🇼 Chinese (Traditional) |
| 🇺🇦 Ukrainian | |

---

## 📖 Usage Guide

### Getting Started

1. **Find your games** — Click **"Scan Games"** to automatically detect installed titles from all supported platforms. You can manage scan sources or add custom folders in **Settings**. For standalone games, use **"Add Manually"**.
2. **Select a Game** — Click **"Manage"** next to any game, or use **Quick Install** for a one-click experience.
3. **Install OptiScaler** — From the Manage window, choose version, injection method, components, and profile, then click **"Auto Install"**. Or just hit **Quick Install** from the main view to install with your configured defaults.
4. **Bulk Install** — Use the **"Bulk Install"** button to install OptiScaler on multiple games simultaneously.
5. **Launch & Tweak** — Start your game normally. Press **`Insert`** to open the OptiScaler in-game menu and adjust upscaling settings in real-time.

### Profiles

1. Navigate to the **Profiles** tab in the sidebar.
2. Click **"New Profile"** to create a custom configuration.
3. Use **Easy Mode** for quick toggles or **Advanced Mode** for full INI control.
4. Set a default profile in **Settings → Manage Default Versions** so it's applied automatically during Quick Install.

### Uninstalling

- **Quick Uninstall** — Click the Quick Install/Uninstall toggle button on any game that already has OptiScaler installed.
- **Manage → Uninstall** — Open the game management window and click **Uninstall**.
- Both methods will restore original game files from backup and clean up all OptiScaler artifacts.

---

## 🛠️ Installation & Requirements

### Platform Support

- Windows
- Linux

### Instructions

1. Download the latest release asset from [Releases](https://github.com/Optiscaler-Client/Optiscaler-Client/releases).
2. On Windows, extract the zip and run `OptiscalerClient.exe`.
3. On Linux, use the AppImage (`chmod +x` then run it), the portable `.tar.gz`, or the Flatpak bundle. See [`PACKAGING.md`](PACKAGING.md) for all packages and verification steps.

### Notes

- The app is self-contained, so no external .NET runtime installation is required.
- On Linux, automatic scanner sources cover Steam, Heroic, Lutris and itch.io libraries.
- Manual add/install flows currently target executable files (`.exe`) for game selection.
- **Arch Linux (AUR):** Available as [`optiscaler-client-bin`](https://aur.archlinux.org/packages/optiscaler-client-bin), maintained by the community (`yay -S optiscaler-client-bin`). See [`packaging/aur/README.md`](packaging/aur/README.md) for details.

### Verifying Releases

Each GitHub Release publishes `SHA256SUMS`, `SHA256SUMS.sigstore.json` (keyless Sigstore signature), `sbom.cdx.json` (CycloneDX SBOM covering direct and transitive NuGet dependencies), `nuget-packages.txt`, and build provenance attestations for every asset:

```bash
# Assets downloaded into one directory:
sha256sum -c SHA256SUMS
cosign verify-blob \
  --bundle SHA256SUMS.sigstore.json \
  --certificate-identity-regexp '^https://github\.com/Optiscaler-Client/Optiscaler-Client/\.github/workflows/release\.yml@refs/(heads|tags)/.*$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com \
  SHA256SUMS
gh attestation verify OptiscalerClient-*.zip --repo Optiscaler-Client/Optiscaler-Client
```

Or use `scripts/verify-release.sh <version-or-tag>` (or `--dir <local-directory>`) to download and run all checks. See [`PACKAGING.md`](PACKAGING.md#release-verification) for the SBOM filename contract, full commands, and optional Windows Authenticode signing.

### 🔨 Building from Source

#### Prerequisites

- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or later
- [Git](https://git-scm.com/)

#### Clone & Run

```bash
git clone https://github.com/Optiscaler-Client/Optiscaler-Client.git
cd Optiscaler-Client

# Build the project (specify the project/solution when both are present at the repo root)
dotnet build OptiscalerClient.csproj -c Release

# Run the application
dotnet run --project OptiscalerClient.csproj
```

> **Note:** `dotnet run` automatically builds the project before starting if changes are detected, but running `dotnet build` beforehand is useful to verify compilation and catch errors without launching the UI. See [`CONTRIBUTING.md`](CONTRIBUTING.md) for the full build and test commands.

#### Standalone Publishing (Single-File)

To generate self-contained, single-file binaries matching the official releases:

- **Windows (x64):**
  ```bash
  dotnet publish OptiscalerClient.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist/win-x64
  ```

- **Linux (x64):**
  ```bash
  dotnet publish OptiscalerClient.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o dist/linux-x64
  ```

- **Linux (ARM64):**
  ```bash
  dotnet publish OptiscalerClient.csproj -c Release -r linux-arm64 --self-contained true -p:PublishSingleFile=true -o dist/linux-arm64
  ```

- **Nix / NixOS:**
  ```bash
  nix build .#default -L
  ```

  The committed `flake.lock` pins nixpkgs and flake-utils, so the default command above
  reproduces the same inputs as CI. Running `nix flake update` is a deliberate maintenance
  step: it rewrites `flake.lock` to newer revisions and should only be done when you
  intend to move the whole flake forward (then build and test again).

---

## 🛡️ Security & Antivirus False Positives

**Is this software safe?**

Yes, OptiScaler Client is completely safe and open-source. However, some antivirus programs may flag it as suspicious due to **false positive detections**.

### Why does this happen?

- **File Downloads**: The app downloads `.zip` and `.dll` files from GitHub (OptiScaler, Fakenvapi, NukemFG)
- **Heuristic Detection**: Antivirus software may flag download behavior as "potentially unwanted"
- **Unsigned Binary**: The executable is not digitally signed (code signing certificates cost $100-300/year)

### Common False Positives

- **Zillya**: `Downloader.MLoki.Win64.10` — Known for aggressive heuristics
- **Other AVs**: May show generic "downloader" or "trojan" warnings

### What you can do

1. **Verify the Source**: Download only from official [GitHub Releases](https://github.com/Optiscaler-Client/Optiscaler-Client/releases)
2. **Check VirusTotal**: Upload the file to [VirusTotal.com](https://www.virustotal.com) — most reputable AVs will show clean
3. **Review the Code**: This is open-source — you can inspect all code before running
4. **Add Exception**: Whitelist `OptiscalerClient.exe` in your antivirus settings

### Transparency

All downloads are from official sources:
- OptiScaler: `github.com/optiscaler/OptiScaler`
- Fakenvapi: `github.com/optiscaler/fakenvapi`
- NukemFG: `github.com/Nukem9/dlssg-to-fsr3`

The application **never** collects personal data, connects to third-party servers, or performs any malicious actions. All source code is available for audit.

---

## 🤝 Contributing

We welcome contributions! If you'd like to improve OptiScaler Client:

1. **Fork** the project.
2. Create your **Feature Branch** (`git checkout -b feature/AmazingFeature`).
3. **Commit** your changes (`git commit -m 'Add some AmazingFeature'`).
4. **Push** to the branch (`git push origin feature/AmazingFeature`).
5. Open a **Pull Request**.

See [`CONTRIBUTING.md`](CONTRIBUTING.md) for the test commands, changelog format and localization requirements.

---

## 📄 License & Acknowledgments

### License

**OptiScaler Client** is free software: you can redistribute it and/or modify it under the terms of the **GNU General Public License** as published by the Free Software Foundation, either **version 3** of the License, or (at your option) **any later version**.

This program is distributed in the hope that it will be useful, but **WITHOUT ANY WARRANTY**; without even the implied warranty of **MERCHANTABILITY** or **FITNESS FOR A PARTICULAR PURPOSE**. See the [GNU General Public License](LICENSE) for more details.

**Copyright (C) 2026 Agustín Montaña (Agustinm28)**

### Acknowledgments & Third-Party Software

- **Special thanks and deep respect to the OptiScaler development team** for creating and maintaining this incredible software that enhances gaming experiences for countless users worldwide.
- **[OptiScaler](https://github.com/optiscaler/OptiScaler)**: The core upscaling technology that makes this possible.
- **[fakenvapi](https://github.com/optiscaler/fakenvapi)**: Essential compatibility layer developed by the OptiScaler team.
- **[OptiPatcher](https://github.com/optiscaler/OptiPatcher)**: ASI plugin loader by the OptiScaler team.
- **[NukemFG (DLSSG-to-FSR3)](https://github.com/Nukem9/dlssg-to-fsr3)**: Frame Generation bridge by Nukem.
- **[DLSS Enabler](https://www.nexusmods.com/site/mods/757)**: DLSS Upscaler/Frame Generation simulation on any DX12 GPU, by artur07305. Distributed via an unofficial mirror since the official builds are Nexus Mods-only.
- **[DLSS-NR-on-AMD](https://github.com/danielblnc/DLSS-NR-on-AMD)**: Unofficial DLSS Neural Rendering mod for AMD GPUs, by danielblnc.
- **[DLSS-NR-on-AMD-Linux](https://github.com/bulacha3/DLSS-NR-on-AMD-Linux)**: Linux/Proton port of the AMD Neural Rendering mod, by bulacha3 (based on [guentra's original port](https://github.com/guentra/DLSS-NR-on-AMD-Linux), with [lmxxf](https://github.com/lmxxf/dlss5-on-amd-9070xt-porting)'s optimized backend).
- **[AMD-NR-bridge](https://github.com/GoldenNights/AMD-NR-bridge)**: Plugin that lets the AMD Neural Rendering mod run alongside OptiScaler, by GoldenNights. Downloaded from its own releases, never bundled.
- **[dlssg_for_sm86](https://github.com/sdli1995/dlssg_for_sm86)**: DLSS Frame Generation on RTX 20/30 (Turing/Ampere) GPUs, by sdli1995, with the RTX 20 (SM75) kernel port by Coldwood1026. Downloaded from its own repository at a pinned commit, never bundled.

This client application is merely a frontend interface to help users more easily manage and install the amazing work done by the OptiScaler team and other contributors. While OptiScaler Client itself is licensed under GPL-3.0-or-later, the third-party components it downloads and manages may be subject to their own respective licenses.

---

<p align="center">
  Developed with ❤️ by <a href="https://github.com/agustinm28">Agustinm28</a>
</p>

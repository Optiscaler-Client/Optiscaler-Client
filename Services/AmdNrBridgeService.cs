// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services.DlssNr;

namespace OptiscalerClient.Services
{
    /// <summary>
    /// Lists, downloads and applies GoldenNights/AMD-NR-bridge — an ASI plugin (loaded by
    /// OptiScaler from its plugins folder) plus a set of OptiScaler.ini values, which makes
    /// danielblnc's DLSS-NR-on-AMD work alongside an official OptiScaler build (stable/beta/nightly).
    /// Replaces the discontinued MatheusGViana/dlss-5-amd-project wrapper build in Setup NR's
    /// "Mod + OptiScaler" mode. The bridge's own PowerShell installer is not run — its steps are
    /// replicated here (see ApplyAsync), which also keeps them usable on Linux/Proton.
    ///
    /// Its licence forbids redistributing or bundling it, so it is never shipped with this app — it
    /// is downloaded from its own GitHub releases at install time (same model as danielblnc's setup
    /// exe, see DlssNrOnAmdService) and its plugin is copied unmodified.
    /// </summary>
    public class AmdNrBridgeService
    {
        private const string RepoOwner = "GoldenNights";
        private const string RepoName = "AMD-NR-bridge";
        // Releases before 0.4.0 were published as "DLSSNR-OPTI-bridge-AMD-*.zip" with a different
        // plugin name and settings — deliberately not listed, only this layout is supported.
        private const string AssetPrefix = "AMD-NR-bridge-";
        public const string BridgeAsiFileName = "AMD-NR-bridge.asi";

        private readonly IReleaseCatalog _releases;
        private readonly IReleaseDownloader _downloads;
        private readonly IDiagnosticSink _log = AppServices.Diagnostics;

        public AmdNrBridgeService()
        {
            var baseDir = AppPaths.GetAppDataRoot();
            var cacheDir = Path.Combine(baseDir, "Cache", "AmdNrBridge");
            var releasesCacheFile = Path.Combine(baseDir, "amd_nr_bridge_releases_cache.json");

            var policy = new AmdNrBridgeReleasePolicy();
            Func<HttpClient> httpClient = () => NetworkService.GetHttpClient();
            _releases = new ReleaseCatalog(policy, httpClient, _log, releasesCacheFile);
            _downloads = new ReleaseDownloader(_releases, policy, httpClient, _log, cacheDir);
        }

        // ── Release listing ──────────────────────────────────────────────────────────

        public Task<List<DlssNrOnAmdRelease>> GetReleasesAsync(bool forceRefresh = false)
            => _releases.GetReleasesAsync(forceRefresh);

        /// <summary>Parses a GitHub "list releases" response into usable releases, newest-first as
        /// GitHub returns them. Drafts and releases without an "AMD-NR-bridge-*.zip" asset are
        /// skipped. The SHA-256 comes from the release notes — the bridge publishes no checksums
        /// file.</summary>
        internal static List<DlssNrOnAmdRelease> ParseReleases(string json)
            => ReleaseCatalog.ParseReleases(json, new AmdNrBridgeReleasePolicy());

        /// <summary>Finds the SHA-256 published for <paramref name="assetName"/> in a release's notes.
        /// Null when the notes don't mention that asset, rather than guessing at an unrelated hash.</summary>
        internal static string? ExtractSha256FromBody(string? body, string assetName)
            => AmdNrBridgeReleasePolicy.ExtractSha256FromBody(body, assetName);

        // ── Download + cache ─────────────────────────────────────────────────────────

        public string CacheRootPath => _downloads.CacheRootPath;

        public string GetCachePath(string version) => _downloads.GetCachePath(version);

        public string GetCachedAsiPath(string version) => _downloads.GetCachedAssetPath(version);

        public bool IsCached(string version) => _downloads.IsCached(version);

        public bool IsDownloading(string version) => _downloads.IsDownloading(version);

        public void DeleteCache(string version) => _downloads.DeleteCache(version);

        public List<string> GetDownloadedVersions() => _downloads.GetDownloadedVersions();

        /// <summary>Downloads and extracts the given release if not already cached, verifying it
        /// against the SHA-256 in its release notes when one is published (a mismatch throws and
        /// nothing is kept). Returns the path of the cached plugin. Concurrent calls for the
        /// same version share one download.</summary>
        public Task<string> DownloadAsync(string version, IProgress<double>? progress = null)
            => _downloads.DownloadAsync(version, progress);

        /// <summary>Extracts the release zip flat into <paramref name="destDir"/>, validated with the
        /// shared SafeArchivePath guard (its old local OrdinalIgnoreCase StartsWith check accepted
        /// case-variant siblings on Linux).</summary>
        internal static void ExtractBridgeZip(string zipPath, string destDir)
            => ReleaseArchiveExtractor.ExtractZip(zipPath, destDir);

        // ── Game-level helpers (used by Manage / Quick Install / Bulk Install) ────────

        /// <summary>Setup NR mode that installs the bridge (danielblnc's mod + official OptiScaler).</summary>
        public const string BridgeMode = "daniel-and-opti";

        /// <summary>Windows no longer offers "Mod + OptiScaler" for new installs (users are pointed
        /// at 3zwr1/AMD-NR---OptiScaler instead) — a default or pending mode saved before that reads
        /// as "none". Linux keeps it: there the mod and OptiScaler run together without the bridge.</summary>
        public static bool IsModeOffered(string? mode) => !(OperatingSystem.IsWindows() && mode == BridgeMode);

        /// <summary><paramref name="preferred"/> (a per-window pick or the version pinned in
        /// Settings) when it is still listed, otherwise the latest release. Offline (no release list)
        /// it falls back to an already-downloaded version. Null when none is available.</summary>
        public async Task<string?> ResolveVersionAsync(string? preferred)
        {
            var releases = await GetReleasesAsync();
            if (releases.Count == 0)
            {
                if (!string.IsNullOrEmpty(preferred) && IsCached(preferred)) return preferred;
                return GetDownloadedVersions().OrderByDescending(v => v, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            }
            if (!string.IsNullOrEmpty(preferred) &&
                releases.Any(r => string.Equals(r.Version, preferred, StringComparison.OrdinalIgnoreCase)))
                return preferred;
            return releases[0].Version;
        }

        /// <summary>True for a "Mod + OptiScaler" game installed through the bridge — as opposed to
        /// a legacy install made with the discontinued MatheusGViana wrapper build, which has no
        /// bridge version recorded and is left exactly as it is.</summary>
        public static bool UsesBridge(Game game) =>
            game.InstalledDlssNrOnAmdMode == BridgeMode && !string.IsNullOrEmpty(game.AmdNrBridgeVersion);

        /// <summary>(Re-)applies <paramref name="game"/>'s bridge version in <paramref name="gameDir"/>
        /// — after a fresh "Mod + OptiScaler" install and after anything that rewrites OptiScaler.ini
        /// (reinstall/update, profile, quality, output upscaler, frame generation), which could undo
        /// the values the bridge needs. No-op for games not using the bridge. Merges the reported
        /// changes into Game.AmdNrBridgeIniChanges (the latest original per key wins: it is what the
        /// app itself last wanted there) and records them as expected OptiScaler.ini values so the
        /// post-install verification doesn't offer to "reapply" them away. Throws on failure.</summary>
        public async Task EnsureAppliedAsync(Game game, string gameDir)
        {
            if (!UsesBridge(game)) return;
            var version = game.AmdNrBridgeVersion!;

            await DownloadAsync(version);
            var result = await ApplyAsync(gameDir, version);

            var merged = (game.AmdNrBridgeIniChanges ?? new List<AmdNrBridgeIniChange>())
                .ToDictionary(c => $"{c.Section}|{c.Key}", StringComparer.OrdinalIgnoreCase);
            foreach (var change in result.IniChanges)
                merged[$"{change.Section}|{change.Key}"] = change;
            game.AmdNrBridgeIniChanges = merged.Values.ToList();
            game.IsAmdNrBridgeInstalled = true;

            GameInstallationService.RecordExternalIniValues(gameDir,
                result.IniChanges.Select(c => (c.Section, c.Key, c.Value)));
        }

        /// <summary>Removes the bridge from <paramref name="gameDir"/> (plugin + OptiScaler.ini
        /// values) and clears <paramref name="game"/>'s bridge fields. Safe to call for games
        /// without the bridge. Must run before OptiScaler itself is uninstalled.</summary>
        public static void RemoveFromGame(Game game, string gameDir)
        {
            if (game.AmdNrBridgeVersion != null || game.IsAmdNrBridgeInstalled || IsInstalledIn(gameDir))
            {
                try { Remove(gameDir, game.AmdNrBridgeIniChanges); }
                catch (Exception ex) { AppServices.Diagnostics.Log($"[AmdNrBridge] Remove failed for '{gameDir}': {ex.Message}"); }
            }
            game.AmdNrBridgeVersion = null;
            game.AmdNrBridgeIniChanges = null;
            game.IsAmdNrBridgeInstalled = false;
        }

        // ── Applying the bridge ──────────────────────────────────────────────────────
        //
        // Replicates what the bridge's own installer (AMD-NR-bridge-setup.ps1) does for an official
        // OptiScaler build, instead of running it: that script needs Windows PowerShell (no Linux /
        // Proton path at all), fails rather than asking for administrator rights when run with -Yes,
        // and keeps its own restore file outside this app's rollback/manifest. The .asi itself is
        // still the unmodified file from the bridge's own release. Deliberately not replicated:
        //   - resolving OptiScaler and DLSS-NR-on-AMD installed under the same proxy name — this app
        //     picks both names itself (DLSS-NR-on-AMD always as dbghelp.dll in Mode B);
        //   - the NR-fork shim (nvngx.dll_dlssnr.dll, ffx-probe marker, [Libraries] NvngxPath) —
        //     only official OptiScaler builds are installed with the bridge;
        //   - [Plugins] Path — the plugin goes where OptiScaler already loads plugins from without it
        //     (ResolveExtrasRoot\plugins, same as OptiPatcher), so no absolute Windows path has to be
        //     written, which under Proton would have to be a Wine path. An existing non-"auto" Path
        //     is respected instead.
        // When a new bridge release changes its script, diff it against this list before raising
        // the supported/default version.

        public sealed record ApplyResult(bool GameHasOwnFsr, string PluginPath, IReadOnlyList<AmdNrBridgeIniChange> IniChanges);

        /// <summary>A setting the bridge needs. <c>Also</c> lists values that already do the same —
        /// newer OptiScaler builds rename fsr31 to ffx when they save their ini.</summary>
        internal sealed record RequiredSetting(string Section, string Key, string Value, params string[] Also);

        /// <summary>Settings for a game that doesn't call FidelityFX itself (OptiScaler turns its
        /// DLSS/XeSS/FSR2 inputs into FSR, where DLSS-NR-on-AMD hooks in).</summary>
        internal static readonly RequiredSetting[] DefaultSettings =
        {
            new("Plugins", "LoadAsiPlugins", "true"),
            // Otherwise OptiScaler calls FSR around DLSS-NR's hook.
            new("Inputs", "EnableFfxInputs", "false"),
            new("Upscalers", "Dx12Upscaler", "fsr31", "ffx"),
            // DX11: FSR on OptiScaler's interop D3D12 device, the only place DLSS-NR can run there.
            new("Upscalers", "Dx11Upscaler", "fsr31_12", "ffx_12"),
            // OptiScaler's factory hooks race DLSS-NR's startup.
            new("Spoofing", "DxgiFactoryWrapping", "true"),
            // End opens DLSS-NR's overlay; OptiScaler's FG shortcut uses End too.
            new("Menu", "FGShortcutKey", "-1"),
        };

        /// <summary>Settings for a game with its own FSR 3.1 / FSR 4: OptiScaler has to hook the
        /// game's FidelityFX calls, and must not add its Unreal colour barrier to the corrected colour
        /// DLSS-NR hands on (the game's command list fails to close).</summary>
        internal static readonly RequiredSetting[] OwnFsrSettings =
        {
            new("Plugins", "LoadAsiPlugins", "true"),
            new("Inputs", "EnableFfxInputs", "true"),
            new("Upscalers", "Dx12Upscaler", "fsr31", "ffx"),
            new("Upscalers", "Dx11Upscaler", "fsr31_12", "ffx_12"),
            new("Spoofing", "DxgiFactoryWrapping", "true"),
            new("Hotfix", "ColorResourceBarrier", "64"),
            new("Menu", "FGShortcutKey", "-1"),
        };

        /// <summary>OptiScaler.ini values for running it alongside the mod on Linux (the Linux fork's
        /// "DLSS input → OptiScaler → FSR" route, no bridge plugin): FSR as the upscaler the mod hooks,
        /// OptiScaler not wrapping FSR calls around it, End left to the mod's menu. Taken from the
        /// fork's validated game profiles and confirmed on Cyberpunk 2077 + Proton-CachyOS.
        /// Frame generation and spoofing are left to the user's own selections.</summary>
        internal static readonly RequiredSetting[] LinuxModSettings =
        {
            new("Inputs", "EnableFfxInputs", "false"),
            new("Upscalers", "Dx12Upscaler", "fsr31", "ffx"),
            new("FSR", "UpscalerIndex", "0"),
            new("FSR", "Fsr4Update", "false"),
            new("Menu", "OverlayMenu", "true"),
            new("Menu", "FGShortcutKey", "-1"),
        };

        /// <summary>Applies <see cref="LinuxModSettings"/> to the OptiScaler.ini in
        /// <paramref name="gameDir"/> and records them as expected values (so the post-install
        /// verification doesn't offer to undo them). No-op without an OptiScaler.ini.</summary>
        public static void ApplyLinuxModSettings(string gameDir)
        {
            var iniPath = GameInstallationService.ResolveOptiScalerIniPath(gameDir);
            if (!File.Exists(iniPath)) return;
            var (text, changes) = ApplySettings(File.ReadAllText(iniPath), LinuxModSettings);
            if (changes.Count > 0)
            {
                File.WriteAllText(iniPath, text, new UTF8Encoding(false));
                AppServices.Diagnostics.Log($"[AmdNrBridge] Linux NR settings in '{iniPath}': {string.Join(", ", changes.Select(c => $"[{c.Section}] {c.Key}={c.Value}"))}");
            }
            GameInstallationService.RecordExternalIniValues(gameDir, changes.Select(c => (c.Section, c.Key, c.Value)));
        }

        private static readonly string[] FidelityFxNames = { "ffxCreateContext", "amd_fidelityfx_dx12", "amd_fidelityfx_upscaler_dx12", "amd_fidelityfx_loader_dx12" };
        // DLSS-NR-on-AMD's setup exe names the FidelityFX API too and is often left in the game
        // folder — an exe carrying this marker never counts as "the game has its own FSR".
        private const string DlssNrMarker = "dlssnr_amd";
        private const string DlssNrIniFileName = "dlssnr_on_amd.ini";

        /// <summary>Sets up the cached <paramref name="version"/> of the bridge in
        /// <paramref name="gameDir"/>: copies the plugin and sets the OptiScaler.ini values it needs.
        /// OptiScaler and DLSS-NR-on-AMD must already be installed there. Idempotent — values that are
        /// already right are left alone and not reported, so callers can re-apply after anything
        /// rewrites OptiScaler.ini. Callers keep the returned changes (only from the first apply that
        /// reported them) to hand to <see cref="Remove"/>.</summary>
        public async Task<ApplyResult> ApplyAsync(string gameDir, string version)
        {
            var asiSource = GetCachedAsiPath(version);
            if (!File.Exists(asiSource))
                throw new InvalidOperationException($"AMD-NR-bridge {version} is not downloaded.");

            var iniPath = GameInstallationService.ResolveOptiScalerIniPath(gameDir);
            if (!File.Exists(iniPath))
                throw new InvalidOperationException("OptiScaler is not installed in this folder (OptiScaler.ini not found).");
            if (!File.Exists(Path.Combine(gameDir, DlssNrIniFileName)))
                throw new InvalidOperationException("DLSS-NR-on-AMD is not installed in this folder (dlssnr_on_amd.ini not found).");

            var ownFsr = await Task.Run(() => GameHasOwnFsr(gameDir));
            var iniText = File.ReadAllText(iniPath);
            var (newText, changes) = ApplySettings(iniText, ownFsr ? OwnFsrSettings : DefaultSettings);
            if (changes.Count > 0)
                File.WriteAllText(iniPath, newText, new UTF8Encoding(false));

            var pluginDir = ResolvePluginDir(gameDir, newText);
            Directory.CreateDirectory(pluginDir);
            var asiTarget = Path.Combine(pluginDir, BridgeAsiFileName);
            File.Copy(asiSource, asiTarget, overwrite: true);

            _log.Log($"[AmdNrBridge] Applied {version} to '{gameDir}' (own FSR: {ownFsr}, plugin: {asiTarget}, " +
                $"ini: {(changes.Count == 0 ? "already set" : string.Join(", ", changes.Select(c => $"{c.Key}={c.Value}")))})");

            if (OperatingSystem.IsWindows())
                await ProbeDxgiAsync(asiTarget);

            return new ApplyResult(ownFsr, asiTarget, changes);
        }

        /// <summary>Removes the bridge's plugin from <paramref name="gameDir"/> and puts back the
        /// OptiScaler.ini values <paramref name="changes"/> recorded — only where the value is still
        /// the one the bridge set, so a later change by the user or a profile is kept. A key that was
        /// absent before goes back to "auto", as the bridge's own uninstaller does. Null changes (e.g.
        /// never recorded) only remove the plugin.</summary>
        public static void Remove(string gameDir, IEnumerable<AmdNrBridgeIniChange>? changes)
        {
            foreach (var dir in GetCandidatePluginDirs(gameDir).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var asi = Path.Combine(dir, BridgeAsiFileName);
                if (!File.Exists(asi)) continue;
                File.Delete(asi);
                AppServices.Diagnostics.Log($"[AmdNrBridge] Removed {asi}");
                try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch (IOException) { }
            }

            var iniPath = GameInstallationService.ResolveOptiScalerIniPath(gameDir);
            if (changes == null || !File.Exists(iniPath)) return;

            var text = File.ReadAllText(iniPath);
            var restored = RestoreSettings(text, changes);
            if (!ReferenceEquals(restored, text))
            {
                File.WriteAllText(iniPath, restored, new UTF8Encoding(false));
                AppServices.Diagnostics.Log($"[AmdNrBridge] Restored OptiScaler.ini values in '{gameDir}'");
            }
        }

        /// <summary>Sets every setting whose current value isn't already acceptable, returning the
        /// new text and one change per key actually touched.</summary>
        internal static (string Text, List<AmdNrBridgeIniChange> Changes) ApplySettings(string iniText, IEnumerable<RequiredSetting> settings)
        {
            var changes = new List<AmdNrBridgeIniChange>();
            foreach (var s in settings)
            {
                var current = GetIniValue(iniText, s.Section, s.Key);
                if (string.Equals(current, s.Value, StringComparison.OrdinalIgnoreCase) ||
                    (current != null && s.Also.Contains(current, StringComparer.OrdinalIgnoreCase)))
                    continue;
                iniText = SetIniValue(iniText, s.Section, s.Key, s.Value);
                changes.Add(new AmdNrBridgeIniChange(s.Section, s.Key, s.Value, current));
            }
            return (iniText, changes);
        }

        /// <summary>Returns the same string instance when nothing had to be restored.</summary>
        internal static string RestoreSettings(string iniText, IEnumerable<AmdNrBridgeIniChange> changes)
        {
            var result = iniText;
            foreach (var c in changes)
            {
                var current = GetIniValue(result, c.Section, c.Key);
                if (!string.Equals(current, c.Value, StringComparison.OrdinalIgnoreCase)) continue;
                result = SetIniValue(result, c.Section, c.Key, c.Original ?? "auto");
            }
            return result;
        }

        // Per-file scan cache: an exe that hasn't changed (same path, size and last-write time) never
        // needs to be read again. 0 = no FidelityFX reference, 1 = has one, 2 = carries the DLSS-NR
        // marker (treated as "skip this exe", matching FindPatterns' last-pattern convention).
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _ownFsrExeScanCache =
            new(System.StringComparer.OrdinalIgnoreCase);

        /// <summary>True when an exe in <paramref name="gameDir"/> names the FidelityFX API (ASCII or
        /// UTF-16), as a game with its own FSR 3.1 / FSR 4 does. Exes carrying DLSS-NR-on-AMD's
        /// marker are skipped. Results are cached per file (path + size + last write) so unchanged
        /// exes are not re-read on repeated calls. Streams each file — game exes can be hundreds of MB.</summary>
        internal static bool GameHasOwnFsr(string gameDir)
        {
            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir)) return false;

            var ffxPatterns = FidelityFxNames.SelectMany(n => new[] { Encoding.ASCII.GetBytes(n), Encoding.Unicode.GetBytes(n) }).ToArray();
            var markerPattern = Encoding.ASCII.GetBytes(DlssNrMarker);
            var patterns = ffxPatterns.Append(markerPattern).ToArray();

            foreach (var exe in Directory.EnumerateFiles(gameDir, "*.exe"))
            {
                try
                {
                    var info = new FileInfo(exe);
                    var cacheKey = $"{exe}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
                    if (!_ownFsrExeScanCache.TryGetValue(cacheKey, out var cached))
                    {
                        var found = FindPatterns(exe, patterns);
                        cached = found[^1] ? 2 : (found.Take(found.Length - 1).Any(f => f) ? 1 : 0);
                        _ownFsrExeScanCache[cacheKey] = cached;
                    }

                    if (cached == 2) continue; // DLSS-NR-on-AMD's own setup
                    if (cached == 1) return true;
                }
                catch (IOException ex) { AppServices.Diagnostics.Log($"[AmdNrBridge] Could not scan {exe}: {ex.Message}"); }
                catch (UnauthorizedAccessException ex) { AppServices.Diagnostics.Log($"[AmdNrBridge] Could not scan {exe}: {ex.Message}"); }
            }
            return false;
        }

        /// <summary>Which of <paramref name="patterns"/> occur in the file, read in chunks that
        /// overlap by the longest pattern so a match split across two reads isn't missed.</summary>
        private static bool[] FindPatterns(string path, byte[][] patterns)
        {
            var found = new bool[patterns.Length];
            var overlap = patterns.Max(p => p.Length) - 1;
            var buffer = new byte[1 << 20];
            var carried = 0;

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.SequentialScan);
            int read;
            while ((read = stream.Read(buffer, carried, buffer.Length - carried)) > 0)
            {
                var window = buffer.AsSpan(0, carried + read);
                for (int i = 0; i < patterns.Length; i++)
                    if (!found[i] && window.IndexOf(patterns[i]) >= 0) found[i] = true;
                if (found.All(f => f)) break;

                carried = Math.Min(overlap, window.Length);
                window.Slice(window.Length - carried).CopyTo(buffer);
            }
            return found;
        }

        /// <summary>An explicit, non-"auto" [Plugins] Path is where OptiScaler loads plugins from, so
        /// the plugin goes there; otherwise the default next to OptiScaler's own files.</summary>
        private static string ResolvePluginDir(string gameDir, string iniText)
        {
            var configured = GetIniValue(iniText, "Plugins", "Path");
            if (!string.IsNullOrEmpty(configured) && !configured.Equals("auto", StringComparison.OrdinalIgnoreCase))
                return Path.IsPathRooted(configured) ? configured : Path.Combine(gameDir, configured);
            return Path.Combine(GameInstallationService.ResolveExtrasRoot(gameDir), "plugins");
        }

        /// <summary>Lets the bridge record the DXGI vtable layout it hooks ahead of the first launch
        /// (the bridge's installer does the same). Best effort: if it fails, the bridge records it
        /// itself when the game starts.</summary>
        private static async Task ProbeDxgiAsync(string asiPath)
        {
            try
            {
                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "rundll32.exe"),
                    Arguments = $"\"{asiPath}\",ProbeDxgi",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                if (proc == null) return;
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                try { await proc.WaitForExitAsync(cts.Token); }
                catch (OperationCanceledException) { try { proc.Kill(entireProcessTree: true); } catch { /* best effort */ } }
            }
            catch (Exception ex) { AppServices.Diagnostics.Log($"[AmdNrBridge] ProbeDxgi skipped: {ex.Message}"); }
        }

        // ── OptiScaler.ini text editing ──────────────────────────────────────────────
        // Accepts both "Key=Value" and "Key = Value" (OptiScaler writes the latter when it saves its
        // ini from its menu) and only replaces the value, keeping each line's own spacing. The
        // layout rules live in IniDocument; these methods are thin string-in/string-out adapters
        // so the bridge can keep applying changes in memory before writing the file once.

        internal static string? GetIniValue(string text, string section, string key) =>
            IniDocument.Parse(text).GetValue(section, key);

        internal static string SetIniValue(string text, string section, string key, string value)
        {
            var document = IniDocument.Parse(text);
            document.SetValue(section, key, value, IniWriteOptions.AmdNrBridge);
            return document.ToText();
        }

        // ── Detection ────────────────────────────────────────────────────────────────

        /// <summary>True when the bridge's plugin is in one of the places OptiScaler loads it from
        /// for <paramref name="gameDir"/>: the folder named by a non-"auto" [Plugins] Path in
        /// OptiScaler.ini, or either default plugins folder.</summary>
        public static bool IsInstalledIn(string gameDir)
        {
            foreach (var dir in GetCandidatePluginDirs(gameDir))
                if (File.Exists(Path.Combine(dir, BridgeAsiFileName))) return true;
            return false;
        }

        internal static IEnumerable<string> GetCandidatePluginDirs(string gameDir)
        {
            var iniPath = GameInstallationService.ResolveOptiScalerIniPath(gameDir);
            string? configured = null;
            try { if (File.Exists(iniPath)) configured = GetIniValue(File.ReadAllText(iniPath), "Plugins", "Path"); }
            catch (IOException) { }
            if (!string.IsNullOrEmpty(configured) && !configured.Equals("auto", StringComparison.OrdinalIgnoreCase))
                yield return Path.IsPathRooted(configured) ? configured : Path.Combine(gameDir, configured);
            yield return Path.Combine(gameDir, "plugins");
            yield return Path.Combine(gameDir, "OptiScaler", "plugins");
        }
    }
}

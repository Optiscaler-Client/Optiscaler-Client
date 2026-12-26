// Phase 3 presentation split: ManageGameWindow member group.
using System;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using OptiscalerClient.Models;
using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using Avalonia.Controls.Shapes;

using Avalonia.Layout;
using OptiscalerClient.Services;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using System.Collections.Generic;
using OptiscalerClient.Helpers;
using OptiscalerClient.Views.Presentation;
using Avalonia.Input;
using Avalonia.VisualTree;


namespace OptiscalerClient.Views
{
    public partial class ManageGameWindow
    {
        // Ticks PrgToastDuration.Value down by hand instead of relying on Avalonia's
        // property Transitions: repeatedly re-triggering a Transition on the same
        // property (this toast can fire several times per FG-settings session) left the
        // animation stuck on a later call even though the reset/hide logic itself was fine.
        // _toastCallId also supersedes any earlier still-running call so its tail end can't
        // fight over PrgToastDuration/BdToast with a newer toast.
        private async Task ShowToastAsync(string message)
        {
            var txtToastMessage = this.FindControl<TextBlock>("TxtToastMessage");
            var bdToast = this.FindControl<Border>("BdToast");
            var prgToastDuration = this.FindControl<ProgressBar>("PrgToastDuration");

            var myToastId = ++_toastCallId;

            Dispatcher.UIThread.Post(() =>
            {
                if (txtToastMessage != null) txtToastMessage.Text = message;
                if (bdToast != null) bdToast.IsVisible = true;
                if (prgToastDuration != null) prgToastDuration.Value = 100;
            });

            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed < ToastDuration)
            {
                await Task.Delay(30);
                if (myToastId != _toastCallId) return;

                var remaining = 100.0 * (1 - sw.Elapsed.TotalMilliseconds / ToastDuration.TotalMilliseconds);
                Dispatcher.UIThread.Post(() =>
                {
                    if (prgToastDuration != null) prgToastDuration.Value = Math.Max(0, remaining);
                });
            }

            if (myToastId != _toastCallId) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (bdToast != null) bdToast.IsVisible = false;
            });
        }

        private void BtnToastClose_Click(object? sender, RoutedEventArgs e)
        {
            _toastCallId++; // invalidate the running tick loop so it doesn't re-show/hide over this
            var bdToast = this.FindControl<Border>("BdToast");
            if (bdToast != null) bdToast.IsVisible = false;
        }

        private void UpdateStatus()
        {
            var txtStatus = this.FindControl<TextBlock>("TxtStatus");
            var statusIndicator = this.FindControl<Ellipse>("StatusIndicator");
            var txtVersion = this.FindControl<TextBlock>("TxtVersion");

            var btnInstall = this.FindControl<Button>("BtnInstall");
            var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
            var btnUninstall = this.FindControl<Button>("BtnUninstall");
            var btnFolderCleanup = this.FindControl<Button>("BtnFolderCleanup");
            var installBtnGroup = this.FindControl<WrapPanel>("InstallBtnGroup");
            var pnlInstallOptions = this.FindControl<StackPanel>("PnlInstallOptions");

            // Folder Cleanup is always available regardless of install state.
            if (btnFolderCleanup != null) { btnFolderCleanup.IsVisible = true; btnFolderCleanup.IsEnabled = true; }

            UpdateDanielGuiInstallerInfo();

            // View Ini (next to Profile's "?") only makes sense once there's an OptiScaler.ini on
            // disk to show.
            var btnViewIni = this.FindControl<Button>("BtnViewIni");
            if (btnViewIni != null) btnViewIni.IsVisible = _game.IsOptiscalerInstalled;

            if (_game.IsOptiscalerInstalled)
            {
                if (txtStatus != null) txtStatus.Text = GetResourceString("TxtOptiInstalled", "OptiScaler Installed");
                if (statusIndicator != null) statusIndicator.Fill = new SolidColorBrush(Color.FromRgb(118, 185, 0));

                if (txtVersion != null)
                {
                    if (!string.IsNullOrEmpty(_game.OptiscalerVersion) || (_game.IsHelixSRInstalled && !string.IsNullOrEmpty(_game.HelixSRVersion)))
                    {
                        var v = !string.IsNullOrEmpty(_game.OptiscalerVersion) ? _game.OptiscalerVersion : _game.HelixSRVersion;
                        txtVersion.Text = _game.IsHelixSRInstalled ? $"vHelixSR {v}" : $"v{v}";
                    }
                    else
                        txtVersion.Text = "";
                }

                if (btnInstall != null)
                {
                    btnInstall.IsVisible = true;
                    btnInstall.Content = GetResourceString("TxtUpdateOpti", "Update / Reinstall");
                }
                if (btnInstallManual != null)
                {
                    btnInstallManual.IsVisible = true;
                    btnInstallManual.Content = GetResourceString("TxtUpdateOptiManual", "Manual Update");
                }

                if (installBtnGroup != null) installBtnGroup.IsVisible = true;
                if (pnlInstallOptions != null) pnlInstallOptions.IsVisible = true;
                // Uninstall reverts OptiScaler; if a DLL swap also lives in the same manifest,
                // the same click restores that too (UninstallOptiScaler handles both — see plan §1.4).
                if (btnUninstall != null)
                {
                    btnUninstall.IsVisible = true;
                    btnUninstall.IsEnabled = true;
                    btnUninstall.Content = GetResourceString("TxtUninstall", "Uninstall");
                }
            }
            else
            {
                if (txtStatus != null) txtStatus.Text = GetResourceString("TxtOptiNotInstalled", "Not Installed");
                if (statusIndicator != null) statusIndicator.Fill = new SolidColorBrush(Colors.Gray);
                if (txtVersion != null) txtVersion.Text = "";

                if (btnInstall != null)
                {
                    btnInstall.IsVisible = true;
                    btnInstall.Content = GetResourceString("TxtInstallOpti", "✦ Auto Install");
                }
                if (btnInstallManual != null)
                {
                    btnInstallManual.IsVisible = true;
                    btnInstallManual.Content = GetResourceString("TxtBtnManualInstall", "✦ Manual Install");
                }

                if (installBtnGroup != null) installBtnGroup.IsVisible = true;
                if (pnlInstallOptions != null) pnlInstallOptions.IsVisible = true;

                // OptiScaler isn't installed, but a bare DLL swap might still be active for this
                // game — offer to revert just that (same UninstallOptiScaler call, see plan §1.4).
                if (btnUninstall != null)
                {
                    btnUninstall.IsVisible = _game.IsFsr4DllSwapped;
                    btnUninstall.IsEnabled = true;
                    btnUninstall.Content = GetResourceString("TxtRestoreOriginalDll", "Restore original DLL");
                }
            }
            ApplyDlssgSm86UninstallButton(btnUninstall);

            // Everything below overrides whichever labels/visibility the branches above (and these
            // three calls) just set — called here, before the daniel-mod-specific overrides, so those
            // always get the final say instead of being clobbered by RefreshInstallActionAvailability
            // re-showing a button a daniel-mod state had just hidden.
            UpdateInstallButtonsForSwapState();
            CaptureConfigOnlyBaseline();
            RefreshInstallActionAvailability();

            // danielblnc's installer is still sitting in the game folder from a Setup NR run that got
            // interrupted somewhere neither install path's own failure cleanup could see (e.g. the app
            // was killed mid-install) — both Install paths already clean up after themselves the moment
            // they detect failure (see ExecuteInstallAsync/RunDanielModAutoInstallAsync), so this is
            // only ever reached for state orphaned that way. Silently finish that cleanup here instead
            // of surfacing a dedicated "Cancel Setup NR install" button for the user to notice and
            // click — there's nothing to resume (the exe never means it's installed) and no reason to
            // ask, so recovery just happens automatically the next time this window opens.
            CleanupOrphanedDanielModStage();

            // danielblnc's mod-only mode locks every OptiScaler option control the moment it's selected
            // (see CmbSetupNr_SelectionChanged's "daniel-only" case), not just once fully installed —
            // it's directly incompatible with OptiScaler either way. Re-derive that same locked state
            // here (rather than only checking "fully installed") since UpdateStatus runs on every change
            // and would otherwise silently re-enable everything a still-pending selection had just
            // locked. Negated flag runs on every pass so it also restores everything once neither
            // pending nor installed anymore (e.g. right after uninstalling).
            // Windows only: on Linux the mod runs alongside OptiScaler, so nothing is locked.
            bool danielModOnlyInstalled = _platform.IsWindows() && _game.IsDlssNrOnAmdInstalled && _game.InstalledDlssNrOnAmdMode == "daniel-only";
            bool danielOnlyPending = _platform.IsWindows() && !danielModOnlyInstalled && _game.PendingDlssNrOnAmdMode == "daniel-only";
            SetInstallOptionsEnabled(!(danielModOnlyInstalled || danielOnlyPending));

            if (danielOnlyPending)
            {
                // Not yet installed — Auto Install tries the headless/silent path first (see
                // ExecuteInstallAsync -> RunDanielModAutoInstallAsync); Manual Install always opens the
                // wizard the user finishes by hand. Reuse the same generic labels/resources the normal
                // OptiScaler install uses for these two buttons, for a consistent look.
                if (btnInstall != null)
                {
                    btnInstall.IsVisible = true;
                    btnInstall.IsEnabled = true;
                    btnInstall.Content = GetResourceString("TxtInstallOpti", "✦ Auto Install");
                }
                if (btnInstallManual != null)
                {
                    btnInstallManual.IsVisible = true;
                    btnInstallManual.IsEnabled = true;
                    btnInstallManual.Content = GetResourceString("TxtBtnManualInstall", "✦ Manual Install");
                }
                var cmbInstallActionDanielOnly = this.FindControl<Control>("CmbInstallAction");
                if (cmbInstallActionDanielOnly != null) cmbInstallActionDanielOnly.IsVisible = false;
                var cmbInstallActionManualDanielOnly = this.FindControl<Control>("CmbInstallActionManual");
                if (cmbInstallActionManualDanielOnly != null) cmbInstallActionManualDanielOnly.IsVisible = false;
            }

            if (danielModOnlyInstalled)
            {
                if (txtStatus != null) txtStatus.Text = GetResourceString("TxtSetupNrDanielModInstalled", "DLSS Neural Rendering (Mod) Installed");
                if (statusIndicator != null) statusIndicator.Fill = new SolidColorBrush(Color.FromRgb(118, 185, 0));
                if (txtVersion != null) txtVersion.Text = !string.IsNullOrEmpty(_game.DlssNrOnAmdVersion) ? $"v{_game.DlssNrOnAmdVersion}" : "";
                if (btnInstall != null) btnInstall.IsVisible = false;
                if (btnInstallManual != null) btnInstallManual.IsVisible = false;
                if (btnUninstall != null)
                {
                    btnUninstall.IsVisible = true;
                    btnUninstall.IsEnabled = true;
                    btnUninstall.Content = GetResourceString("TxtSetupNrUninstallModBtn", "Uninstall mod");
                }
            }

        }

        private sealed record ComponentEntry(string Text, bool ViaOptiscaler, bool IsSwapped, string? Tooltip)
        {
            /// <summary>A standalone mod the client added (dlssg_for_sm86), neither native nor via OptiScaler.</summary>
            public bool IsAddedMod { get; init; }
        }

        private ComponentEntry MakeUpscalerEntry(string label, bool viaOptiscaler, bool isSwapped = false)
        {
            var tooltip = isSwapped
                ? GetResourceString("TxtFsr4SwappedTip", "Swapped directly, without installing OptiScaler")
                : viaOptiscaler
                    ? GetResourceString("TxtUpscalerViaOptiscalerTip", "Added by OptiScaler - not native to this game")
                    : null;
            return new ComponentEntry(label, viaOptiscaler && !isSwapped, isSwapped, tooltip);
        }

        private void LoadComponents()
        {
            var components = new ObservableCollection<ComponentEntry>();

            if (!string.IsNullOrEmpty(_game.DlssVersion))
            {
                var dlssMap = GetDlssVersionMap();
                string dlssDisplay;
                if (TryLookupVersionMap(dlssMap, _game.DlssVersion, out var dlssNormal))
                    dlssDisplay = VersionDisplayEquals(dlssNormal, _game.DlssVersion)
                        ? $"NVIDIA DLSS: {dlssNormal}"
                        : $"NVIDIA DLSS: {dlssNormal} ({_game.DlssVersion})";
                else
                    dlssDisplay = $"NVIDIA DLSS: {_game.DlssVersion}";
                components.Add(MakeUpscalerEntry(dlssDisplay, _game.DlssViaOptiscaler));
            }

            // Normalized on-disk FSR version, compared against the runtime one below.
            string? fsrDiskVersion = null;
            if (!string.IsNullOrEmpty(_game.FsrVersion))
            {
                var fsrMap = GetFsrVersionMap();
                string fsrDisplay;
                if (TryLookupVersionMap(fsrMap, _game.FsrVersion, out var fsrNormal))
                {
                    fsrDiskVersion = fsrNormal;
                    fsrDisplay = VersionDisplayEquals(fsrNormal, _game.FsrVersion)
                        ? $"AMD FSR: {fsrNormal}"
                        : $"AMD FSR: {fsrNormal} ({_game.FsrVersion})";
                }
                else
                {
                    fsrDiskVersion = _game.FsrVersion;
                    fsrDisplay = $"AMD FSR: {_game.FsrVersion}";
                }
                if (_game.FsrIsSwapped)
                    fsrDisplay += " (swapped)";
                var fsrEntry = MakeUpscalerEntry(fsrDisplay, _game.FsrViaOptiscaler, _game.FsrIsSwapped);
                var diskTip = GetResourceString("TxtFsrDiskVersionTip",
                    "Version read from the DLL file on disk. OptiScaler or the GPU driver may load a different FSR version at runtime.");
                components.Add(fsrEntry with { Tooltip = fsrEntry.Tooltip == null ? diskTip : $"{fsrEntry.Tooltip}\n{diskTip}" });
            }

            if (!string.IsNullOrEmpty(_game.XessVersion))
            {
                var xessMap = GetXessVersionMap();
                string xessDisplay;
                if (TryLookupVersionMap(xessMap, _game.XessVersion, out var xessNormal))
                    xessDisplay = VersionDisplayEquals(xessNormal, _game.XessVersion)
                        ? $"Intel XeSS: {xessNormal}"
                        : $"Intel XeSS: {xessNormal} ({_game.XessVersion})";
                else
                    xessDisplay = $"Intel XeSS: {_game.XessVersion}";
                components.Add(MakeUpscalerEntry(xessDisplay, _game.XessViaOptiscaler));
            }

            if (_game.IsDlssNrOnAmdInstalled)
            {
                var nrLabel = GetResourceString("TxtDlssNrBadge", "DLSS Neural Rendering (AMD, experimental)");
                var nrModeSuffix = _game.InstalledDlssNrOnAmdMode == "daniel-only"
                    ? GetResourceString("TxtSetupNrModeDanielOnlySuffix", " (mod only)")
                    : GetResourceString("TxtSetupNrModeDanielAndOptiSuffix", " (+ OptiScaler)");
                var nrDisplay = (string.IsNullOrEmpty(_game.DlssNrOnAmdVersion)
                    ? nrLabel
                    : $"{nrLabel}: {_game.DlssNrOnAmdVersion}") + nrModeSuffix;
                components.Add(new ComponentEntry(nrDisplay, false, false,
                    GetResourceString("TxtDlssNrBadgeTooltip", "danielblnc/DLSS-NR-on-AMD via \"Setup NR\" — unofficial, experimental, at your own risk")));
            }

            if (AmdNrBridgeService.UsesBridge(_game))
            {
                components.Add(new ComponentEntry($"AMD-NR-bridge: {_game.AmdNrBridgeVersion}", false, false,
                    GetResourceString("TxtSetupNrBridgeVersionTooltip", "GoldenNights/AMD-NR-bridge — lets danielblnc's mod run alongside an official OptiScaler build.")));
            }

            if (_game.IsOptiscalerInstalled)
            {
                string[] keyFiles = { "OptiScaler.ini", "dxgi.dll", "version.dll", "winmm.dll", "optiscaler.log" };
                foreach (var file in keyFiles)
                {
                    if (File.Exists(System.IO.Path.Combine(_game.InstallPath, file)))
                    {
                        components.Add(new ComponentEntry($"Found: {file}", false, false, null));
                    }
                }

                if (File.Exists(System.IO.Path.Combine(_game.InstallPath, "fakenvapi.dll")))
                    components.Add(new ComponentEntry("Fakenvapi: installed", false, false, null));

                if (File.Exists(System.IO.Path.Combine(_game.InstallPath, "dlssg_to_fsr3_amd_is_better.dll")))
                    components.Add(new ComponentEntry("NukemFG: installed", false, false, null));

                // Not shown when IsFsr4DllSwapped — that gets its own distinct entry below instead
                // of double-reporting the same physical file as both "installed" and "swapped".
                bool fsr4DllExists = Fsr4Int8DllHelper.ExistsIn(_game.InstallPath);
                if (fsr4DllExists && !string.IsNullOrEmpty(_game.Fsr4ExtraVersion) && !_game.IsFsr4DllSwapped)
                {
                    components.Add(new ComponentEntry($"FSR 4 Swap: {_game.Fsr4ExtraVersion}", false, false, null));
                }
            }

            AppendDlssgSm86ComponentEntry(components);

            var lstComponents = this.FindControl<ListBox>("LstComponents");
            if (lstComponents != null) lstComponents.ItemsSource = components;

            if (_game.IsOptiscalerInstalled)
                SafeFireAndForget.Run(() => AppendFsrRuntimeEntryAsync(components, fsrDiskVersion), context: nameof(LoadComponents));
        }

        /// <summary>
        /// Adds the FSR version OptiScaler reported in its log (what actually ran) next to the
        /// on-disk one, flagged when the two differ. Async: the log can be large.
        /// </summary>
        private async Task AppendFsrRuntimeEntryAsync(ObservableCollection<ComponentEntry> components, string? fsrDiskVersion)
        {
            var game = _game;
            var runtime = await Task.Run(() =>
                GameAnalyzerService.ReadFsrRuntimeVersion(AppServices.Installations.DetermineInstallDirectory(game) ?? game.InstallPath));
            if (string.IsNullOrEmpty(runtime)) return;

            var text = string.Format(GetResourceString("TxtFsrRuntimeLabel", "AMD FSR in use (OptiScaler log): {0}"), runtime);
            var tooltip = GetResourceString("TxtFsrRuntimeTip", "FSR upscaler version OptiScaler reported in its log the last time the game ran.");
            if (fsrDiskVersion != null && !FsrVersionsMatch(runtime, fsrDiskVersion))
            {
                text = "⚠ " + text;
                tooltip += "\n" + GetResourceString("TxtFsrRuntimeMismatchTip",
                    "Differs from the DLL on disk: OptiScaler or the GPU driver loaded a different FSR version.");
            }
            components.Add(new ComponentEntry(text, false, false, tooltip));
        }

        /// <summary>Compares major.minor.patch only - disk versions carry a build number / hotfix letter the log doesn't.</summary>
        private static bool FsrVersionsMatch(string a, string b)
        {
            static string Core(string v) => string.Join('.', Regex.Replace(v, "^FSR\\s*", "", RegexOptions.IgnoreCase)
                .Split(' ')[0].Split('.').Take(3).Select(p => new string(p.TakeWhile(char.IsDigit).ToArray())));
            return Core(a) == Core(b);
        }

        private static Dictionary<string, string> GetFsrVersionMap()
        {
            if (_fsrVersionMap != null) return _fsrVersionMap;
            try
            {
                var path = System.IO.Path.Combine(AppContext.BaseDirectory, "assets", "configs", "fsr_version_map.json");
                if (File.Exists(path))
                {
                    var json = File.ReadAllText(path);
                    _fsrVersionMap = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                                     ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[ManageGame] Failed to load FSR version map: {ex.Message}");
            }
            return _fsrVersionMap ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private static Dictionary<string, string> GetDlssVersionMap()
        {
            if (_dlssVersionMap != null) return _dlssVersionMap;
            try
            {
                var path = System.IO.Path.Combine(AppContext.BaseDirectory, "assets", "configs", "dlss_version_map.json");
                if (File.Exists(path))
                {
                    var json = File.ReadAllText(path);
                    _dlssVersionMap = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                                      ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[ManageGame] Failed to load DLSS version map: {ex.Message}");
            }
            return _dlssVersionMap ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private static Dictionary<string, string> GetXessVersionMap()
        {
            if (_xessVersionMap != null) return _xessVersionMap;
            try
            {
                var path = System.IO.Path.Combine(AppContext.BaseDirectory, "assets", "configs", "xess_version_map.json");
                if (File.Exists(path))
                {
                    var json = File.ReadAllText(path);
                    _xessVersionMap = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                                      ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[ManageGame] Failed to load XeSS version map: {ex.Message}");
            }
            return _xessVersionMap ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns true when two version strings are display-equivalent:
        /// exact string match, or one is the other with trailing ".0" components stripped
        /// (e.g. "2.4.0" == "2.4.0.0").
        /// </summary>
        private static bool VersionDisplayEquals(string a, string b)
        {
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
            static string Strip(string v)
            {
                while (v.EndsWith(".0")) v = v[..^2];
                return v;
            }
            return string.Equals(Strip(a), Strip(b), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Looks up a DLL version string in a version map.
        /// 1. Exact match.
        /// 2. Same-prefix match (all but last component), highest key ≤ dllVersion.
        /// 3. Global nearest-below: highest key in the whole map that is ≤ dllVersion,
        ///    only when the mapped value is the same as the nearest-above key (i.e. the
        ///    version falls between two entries that map to the same value).
        /// 4. Global nearest-below regardless of value (last resort).
        /// </summary>
        private static bool TryLookupVersionMap(Dictionary<string, string> map, string dllVersion, out string mappedVersion)
        {
            // 1. Exact match
            if (map.TryGetValue(dllVersion, out mappedVersion!))
                return true;

            if (!Version.TryParse(dllVersion, out var gameVer))
            {
                mappedVersion = null!;
                return false;
            }

            // Pre-parse all map keys into (Version, key, value) sorted ascending
            var parsed = map.Keys
                .Select(k => Version.TryParse(k, out var v) ? (ver: v, key: k) : default)
                .Where(t => t.ver != null)
                .OrderBy(t => t.ver)
                .ToList();

            // 2. Same-prefix approximate match
            var parts = dllVersion.Split('.');
            if (parts.Length >= 2)
            {
                var prefix = string.Join(".", parts, 0, parts.Length - 1) + ".";
                var prefixCandidates = parsed
                    .Where(t => t.key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (prefixCandidates.Count > 0)
                {
                    // Highest key <= gameVer
                    var best = prefixCandidates.LastOrDefault(t => t.ver <= gameVer);
                    if (best.key == null)
                        best = prefixCandidates.First(); // all are above — take smallest

                    if (map.TryGetValue(best.key, out mappedVersion!))
                        return true;
                }
            }

            // 3 & 4. Global nearest: find the highest key <= gameVer across the whole map.
            // Only extrapolate *between* known entries, never *past* the highest one — the raw
            // internal build numbers in this map (e.g. "2.2.0.1328") and the human-friendly FSR
            // versions some newer DLLs report directly as their file version (e.g. "4.0.3.0") are
            // two unrelated numbering schemes that merely look alike. Comparing them as .NET
            // Versions treats a higher-major raw build (4.x) as "above" every cataloged entry
            // (all major 1-2), so without this guard a version bigger than anything we know about
            // would silently snap to the map's topmost entry — e.g. reporting an already-friendly
            // "4.0.3.0" as "4.1" instead of leaving it as-is.
            if (parsed.Count == 0 || gameVer > parsed[^1].ver)
            {
                mappedVersion = null!;
                return false;
            }

            var below = parsed.LastOrDefault(t => t.ver <= gameVer);
            var above = parsed.FirstOrDefault(t => t.ver > gameVer);

            if (below.key != null)
            {
                // If the entries directly below and above map to the same value, it's safe
                // to use that value (the game version sits between two entries of the same range).
                if (above.key != null &&
                    map.TryGetValue(below.key, out var belowVal) &&
                    map.TryGetValue(above.key, out var aboveVal) &&
                    belowVal == aboveVal)
                {
                    mappedVersion = belowVal;
                    return true;
                }

                // Last resort: just use the nearest-below entry
                if (map.TryGetValue(below.key, out mappedVersion!))
                    return true;
            }

            mappedVersion = null!;
            return false;
        }
    }
}

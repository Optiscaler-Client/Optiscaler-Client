// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Helpers
{
    /// <summary>
    /// Single source of truth for anti-cheat detection, shared by the analyzer (Games view badge),
    /// the Manage warning, Quick/Bulk Install confirmations and Frame Generation's safety gate.
    /// </summary>
    public static class AntiCheatHelper
    {
        public static readonly string[] Files =
        [
            // EasyAntiCheat / BattlEye
            "start_protected_game.exe", "EasyAntiCheat_EOS.exe", "EasyAntiCheat_x64.dll",
            "BEService.exe", "BEService_x64.exe", "BEClient_x64.dll",
            // Denuvo Anti-Cheat / Elytra (THE FINALS)
            "AntiCheatInstaller.exe", "Elytra-Setup.msi"
        ];

        public static bool IsAntiCheatFile(string fileName) =>
            Files.Contains(fileName, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Steam install scripts (*.vdf) declare any anti-cheat Steam must install (THE FINALS:
        /// "Install Denuvo Anti-Cheat") - catches vendors not listed in Files. Games ship them in
        /// subfolders too, and the extension may be upper-case on case-sensitive filesystems, so
        /// the scan is recursive and case-insensitive; missing either would silently open the
        /// frame-generation gate for an anti-cheat-protected game.
        /// </summary>
        public static bool DeclaredInSteamScript(string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return false;
            try
            {
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    MatchCasing = MatchCasing.CaseInsensitive,
                    // Include hidden/system scripts (installers often mark them hidden), but do not
                    // follow directory links outside the game: an unrelated .vdf found there would
                    // falsely open the frame-generation gate for a clean game.
                    AttributesToSkip = FileAttributes.ReparsePoint
                };
                foreach (var vdf in Directory.EnumerateFiles(root, "*.vdf", options))
                {
                    string text;
                    try
                    {
                        text = File.ReadAllText(vdf);
                    }
                    catch
                    {
                        // A script we cannot read might be the anti-cheat declaration: fail closed
                        // instead of letting one locked/unreadable .vdf open the safety gate.
                        return true;
                    }

                    if (text.Contains("anticheat", StringComparison.OrdinalIgnoreCase) ||
                        text.Contains("anti-cheat", StringComparison.OrdinalIgnoreCase) ||
                        text.Contains("battleye", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
            catch
            {
                // Enumeration failure must not be mistaken for "no anti-cheat present".
                return true;
            }
        }

        /// <summary>Recursive: anti-cheat files often sit in subfolders (e.g. EasyAntiCheat\, Installers\).</summary>
        public static bool IsPresent(string? root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return false;
            try
            {
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint
                };
                foreach (var f in Directory.EnumerateFiles(root, "*", options))
                {
                    if (IsAntiCheatFile(Path.GetFileName(f))) return true;
                }
                return DeclaredInSteamScript(root);
            }
            catch
            {
                // Fail closed: an incomplete scan must not report a protected game as clean.
                return true;
            }
        }
    }
}

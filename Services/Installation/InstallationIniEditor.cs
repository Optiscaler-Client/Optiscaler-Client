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
using System.IO;
using System.Linq;
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Services.Installation;

/// <summary>Thin seam over <see cref="IniDocument"/> so install steps can be exercised without
/// depending on the concrete parser. The adapter never reimplements INI parsing/writing.</summary>
public interface IIniDocument
{
    IReadOnlyList<IniEntry> Entries { get; }
    void SetValue(string section, string key, string value, IniWriteOptions options);
    void Save(string path);
}

public sealed class IniDocumentAdapter : IIniDocument
{
    private readonly IniDocument _document;

    private IniDocumentAdapter(IniDocument document) => _document = document;

    public static IniDocumentAdapter Load(string path) => new(IniDocument.Load(path));

    public IReadOnlyList<IniEntry> Entries => _document.Entries;

    public void SetValue(string section, string key, string value, IniWriteOptions options) =>
        _document.SetValue(section, key, value, options);

    public void Save(string path) => _document.Save(path);
}

/// <summary>Tracks which INI values an install intended to write, and compares them to disk.
/// The store is static because external callers (AmdNrBridgeService) record values outside an
/// install; this preserves GameInstallationService's previous process-wide semantics.</summary>
public interface IIniVerificationPolicy
{
    void Reset(string iniPath, Dictionary<string, Dictionary<string, string>>? settings);
    void Record(string iniPath, string section, string key, string value);
    void RecordExternal(string gameDir, IEnumerable<(string Section, string Key, string Value)> values);
    void ForgetKey(string iniPath, string key);
    List<(string Section, string Key, string Value)> GetMismatches(string iniPath);
}

public sealed class IniVerificationPolicy : IIniVerificationPolicy
{
    /// <summary>The policy instance shared by the facade, the injected steps and external callers.</summary>
    public static IniVerificationPolicy Shared { get; } = new();

    private static readonly Dictionary<string, Dictionary<string, (string Section, string Key, string Value)>> Expected =
        new(StringComparer.OrdinalIgnoreCase);

    private static string EntryId(string section, string key) => $"{section}|{key}";

    public void Reset(string iniPath, Dictionary<string, Dictionary<string, string>>? settings)
    {
        var entries = new Dictionary<string, (string Section, string Key, string Value)>(StringComparer.OrdinalIgnoreCase);
        if (settings != null)
            foreach (var (section, keys) in settings)
                foreach (var (key, value) in keys)
                    entries[EntryId(section, key)] = (section, key, value);
        lock (Expected) Expected[Path.GetFullPath(iniPath)] = entries;
    }

    public void Record(string iniPath, string section, string key, string value)
    {
        lock (Expected)
        {
            var full = Path.GetFullPath(iniPath);
            if (!Expected.TryGetValue(full, out var entries))
                Expected[full] = entries = new(StringComparer.OrdinalIgnoreCase);
            entries[EntryId(section, key)] = (section, key, value);
        }
    }

    public void RecordExternal(string gameDir, IEnumerable<(string Section, string Key, string Value)> values)
    {
        var iniPath = GameLayoutResolver.ResolveOptiScalerIniPath(gameDir);
        foreach (var (section, key, value) in values)
            Record(iniPath, section, key, value);
    }

    public void ForgetKey(string iniPath, string key)
    {
        lock (Expected)
        {
            if (!Expected.TryGetValue(Path.GetFullPath(iniPath), out var entries)) return;
            foreach (var id in entries.Where(e => e.Value.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Select(e => e.Key).ToList())
                entries.Remove(id);
        }
    }

    public List<(string Section, string Key, string Value)> GetMismatches(string iniPath)
    {
        List<(string Section, string Key, string Value)> expected;
        lock (Expected)
        {
            if (!Expected.TryGetValue(Path.GetFullPath(iniPath), out var entries)) return new();
            expected = entries.Values.ToList();
        }

        var actual = InstallationIniEditor.ReadIni(iniPath);
        return expected
            .Where(e => !string.Equals(actual.GetValueOrDefault(EntryId(e.Section, e.Key)), e.Value.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}

/// <summary>Writes and verifies OptiScaler.ini for all install steps and Facade methods, through
/// one implementation so an INI layer can never be written with different rules twice.</summary>
public interface IInstallationIniEditor
{
    void Modify(string gameDir, string key, string value, string section = "General");
    void ResetExpected(string gameDir, Dictionary<string, Dictionary<string, string>>? settings);
    void ResetExpectedAtPath(string iniPath, Dictionary<string, Dictionary<string, string>>? settings);
    List<string> Verify(string gameDir);
    List<string> Reapply(string gameDir);
}

public sealed class InstallationIniEditor : IInstallationIniEditor
{
    private readonly IDiagnosticSink _diagnostics = AppServices.Diagnostics;
    private readonly IIniVerificationPolicy _policy;

    public InstallationIniEditor(IIniVerificationPolicy? policy = null, IDiagnosticSink? diagnostics = null)
    {
        _policy = policy ?? new IniVerificationPolicy();
        _diagnostics = diagnostics ?? AppServices.Diagnostics;
    }

    /// <summary>Section|Key -> value (first occurrence, like Modify). Empty if missing/unreadable.</summary>
    public static Dictionary<string, string> ReadIni(string iniPath)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(iniPath)) return result;
        try
        {
            foreach (var entry in IniDocument.Load(iniPath).Entries)
                result.TryAdd($"{entry.Section}|{entry.Key}", entry.Value);
        }
        catch (Exception ex)
        {
            AppServices.Diagnostics.Log($"[IniVerify] Failed to read {iniPath}: {ex.Message}");
        }
        return result;
    }

    public static bool IsAutoOrMissing(Dictionary<string, string> ini, string section, string key) =>
        !ini.TryGetValue($"{section}|{key}", out var value) || value.Equals("auto", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads a single key's value out of an in-memory INI section, or null if absent.</summary>
    public static string? ExtractIniValue(string iniContent, string section, string key)
    {
        var sectionHeader = $"[{section}]";
        var lines = iniContent.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        bool inTargetSection = false;

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();

            if (line.Equals(sectionHeader, StringComparison.OrdinalIgnoreCase))
            {
                inTargetSection = true;
                continue;
            }
            if (line.StartsWith("[") && !line.Equals(sectionHeader, StringComparison.OrdinalIgnoreCase))
            {
                if (inTargetSection) break;
                continue;
            }
            if (inTargetSection && line.StartsWith($"{key}=", StringComparison.OrdinalIgnoreCase))
                return line[(key.Length + 1)..].Trim();
        }

        return null;
    }

    public void ResetExpected(string gameDir, Dictionary<string, Dictionary<string, string>>? settings) =>
        _policy.Reset(GameLayoutResolver.ResolveOptiScalerIniPath(gameDir), settings);

    /// <summary>The profile layer records against the root ini path explicitly — a nested ini from
    /// an earlier install must not become the verification target for a new profile write.</summary>
    public void ResetExpectedAtPath(string iniPath, Dictionary<string, Dictionary<string, string>>? settings) =>
        _policy.Reset(iniPath, settings);

    /// <summary>Inserts the section/key if missing, using IniDocument; the deliberate last-resort
    /// fallback replaces an unreadable file with a minimal one so a corrupt INI can't block install.</summary>
    public void Modify(string gameDir, string key, string value, string section = "General")
    {
        var iniPath = GameLayoutResolver.ResolveOptiScalerIniPath(gameDir);
        var sectionHeader = $"[{section}]";
        _policy.Record(iniPath, section, key, value);

        if (!File.Exists(iniPath))
        {
            File.WriteAllText(iniPath, $"{sectionHeader}\n{key}={value}\n");
            return;
        }

        try
        {
            var document = IniDocumentAdapter.Load(iniPath);
            document.SetValue(section, key, value, IniWriteOptions.OptiScaler);
            document.Save(iniPath);
        }
        catch (Exception ex)
        {
            // Intentional full rewrite: a corrupt/locked INI must not block an install, and
            // VerifyIniSettings will report it if the game's config ends up different.
            _diagnostics.Log($"[Install] Failed to modify OptiScaler.ini, creating new: {ex.Message}");
            File.WriteAllText(iniPath, $"{sectionHeader}\n{key}={value}\n");
        }
    }

    public List<string> Verify(string gameDir)
    {
        var iniPath = GameLayoutResolver.ResolveOptiScalerIniPath(gameDir);
        var actual = ReadIni(iniPath);
        var lines = _policy.GetMismatches(iniPath)
            .Select(e => $"[{e.Section}] {e.Key}: expected {e.Value}, found {actual.GetValueOrDefault($"{e.Section}|{e.Key}") ?? "-"}")
            .ToList();
        if (lines.Count > 0)
            _diagnostics.Log($"[IniVerify] {lines.Count} mismatch(es) in {iniPath}: {string.Join("; ", lines)}");
        return lines;
    }

    public List<string> Reapply(string gameDir)
    {
        foreach (var (section, key, value) in _policy.GetMismatches(GameLayoutResolver.ResolveOptiScalerIniPath(gameDir)))
            Modify(gameDir, key, value, section);
        return Verify(gameDir);
    }
}

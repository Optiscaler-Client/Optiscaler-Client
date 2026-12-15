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
using System.Text;

namespace OptiscalerClient.Helpers;

/// <summary>Where a newly inserted key goes inside an existing section.</summary>
public enum IniKeyInsertion
{
    /// <summary>After the section's last non-comment, non-blank line.</summary>
    AfterLastContentLine,
    /// <summary>Immediately after the section header, before any existing settings.</summary>
    AfterSectionHeader,
    /// <summary>At the end of the section, just before the next section header.</summary>
    BeforeNextSection
}

/// <summary>How a section that wasn't in the file at all is appended.</summary>
public enum IniMissingSectionStyle
{
    /// <summary>Append the header and key directly after the existing content.</summary>
    AppendDirectly,
    /// <summary>Separate the new section with one blank line (factory-INI style).</summary>
    AppendWithBlankLine,
    /// <summary>Trim trailing whitespace first, then separate with two line breaks.</summary>
    AppendWithTrimmedSeparator
}

/// <summary>
/// Per-editor formatting policy. Every INI editor is a thin adapter over
/// <see cref="IniDocument"/>; these options preserve each editor's existing on-disk layout
/// instead of silently rewriting the whole file in one canonical style.
/// </summary>
public sealed class IniWriteOptions
{
    public IniKeyInsertion Insertion { get; init; } = IniKeyInsertion.AfterLastContentLine;

    public IniMissingSectionStyle MissingSection { get; init; } = IniMissingSectionStyle.AppendWithBlankLine;

    /// <summary>Keep the key's original spelling/spacing and the indentation after '=' when
    /// replacing a value (OptiScaler writes "Key = Value" when it saves from its menu).</summary>
    public bool PreserveSpacing { get; init; }

    /// <summary>Always end the file with a line break when appending a new section.</summary>
    public bool EnsureTrailingNewline { get; init; }

    /// <summary>Always end the file with a line break when inserting a key into an existing
    /// section (WriteAllLines did this for OptiScaler.ini; the string editors did not).</summary>
    public bool EnsureTrailingNewlineOnInsert { get; init; }

    /// <summary>OptiScaler.ini: insert before the next section, append new sections directly,
    /// always end with a line break.</summary>
    public static IniWriteOptions OptiScaler { get; } = new()
    {
        Insertion = IniKeyInsertion.BeforeNextSection,
        MissingSection = IniMissingSectionStyle.AppendDirectly,
        EnsureTrailingNewline = true,
        EnsureTrailingNewlineOnInsert = true
    };

    /// <summary>Amd NR bridge: replace in place without touching "Key = Value" spacing, insert
    /// new keys right below the header, and use a trimmed two-newline separator for new sections.
    /// </summary>
    public static IniWriteOptions AmdNrBridge { get; } = new()
    {
        Insertion = IniKeyInsertion.AfterSectionHeader,
        MissingSection = IniMissingSectionStyle.AppendWithTrimmedSeparator,
        PreserveSpacing = true,
        EnsureTrailingNewline = true
    };

    /// <summary>dlssg_sm86 factory INI: insert after the section's last setting and keep the
    /// file's own trailing-newline state.</summary>
    public static IniWriteOptions DlssgSm86 { get; } = new();
}

/// <summary>One parsed INI setting, in file order.</summary>
public readonly record struct IniEntry(string Section, string Key, string Value);

/// <summary>
/// Line-preserving INI document: keeps the UTF-8 BOM, every line's own line ending, comments,
/// blank lines and untouched lines byte-for-byte while changing only the requested setting.
/// Parsing/editing is pure string work (<see cref="Parse"/>, <see cref="ToText"/>) so it can be
/// regression-tested without Avalonia or the filesystem; <see cref="Load"/> and
/// <see cref="Save"/> are the thin disk adapters.
/// </summary>
public sealed class IniDocument
{
    private readonly string _bom;
    private readonly List<IniLine> _lines;
    private readonly string _newLine;
    private readonly bool _trailingNewline;

    private IniDocument(string body)
    {
        _bom = body.StartsWith('\uFEFF') ? "\uFEFF" : string.Empty;
        var content = _bom.Length == 0 ? body : body[1..];
        _trailingNewline = content.Length == 0 || content.EndsWith('\n');
        _lines = Tokenize(content);
        _newLine = DetectNewLine(_lines);
    }

    private sealed record IniLine(string Text, string Eol);

    /// <summary>Parses INI text (optionally starting with a UTF-8 BOM character).</summary>
    public static IniDocument Parse(string text) => new(text ?? string.Empty);

    /// <summary>An empty document using LF line endings, like the legacy INI editors did.</summary>
    public static IniDocument Empty() => Parse(string.Empty);

    /// <summary>
    /// Reads an INI from disk; the BOM is recorded and preserved on save. File.ReadAllText would
    /// silently strip it, so inspect the bytes instead.
    /// </summary>
    public static IniDocument Load(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = Encoding.UTF8.GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
        return Parse((hasBom ? "\uFEFF" : string.Empty) + text);
    }

    /// <summary>The line ending used for newly inserted lines (first one in the file, else LF,
    /// matching the legacy editors which always wrote literal "\n"). Mixed endings in existing
    /// lines are preserved individually.</summary>
    public string NewLine => _newLine;

    public bool HasBom => _bom.Length != 0;

    /// <summary>All settings in file order. The first occurrence of a (section, key) wins,
    /// matching the editors this replaced.</summary>
    public IReadOnlyList<IniEntry> Entries
    {
        get
        {
            var result = new List<IniEntry>();
            var section = string.Empty;
            foreach (var line in _lines)
            {
                var trimmed = line.Text.Trim();
                if (trimmed.Length == 0 || IsComment(trimmed)) continue;
                if (trimmed[0] == '[' && trimmed[^1] == ']')
                {
                    section = trimmed[1..^1].Trim();
                    continue;
                }
                var eq = trimmed.IndexOf('=');
                if (eq <= 0) continue;
                result.Add(new IniEntry(section, trimmed[..eq].Trim(), trimmed[(eq + 1)..].Trim()));
            }
            return result;
        }
    }

    /// <summary>Case-insensitive first-match value lookup, or null when absent.</summary>
    public string? GetValue(string section, string key)
    {
        foreach (var entry in Entries)
            if (string.Equals(entry.Section, section, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase))
                return entry.Value;
        return null;
    }

    /// <summary>
    /// Replaces the first matching setting in place or inserts it according to
    /// <paramref name="options"/>. Returns true unless the document was left untouched.
    /// </summary>
    public bool SetValue(string section, string key, string value, IniWriteOptions? options = null)
    {
        options ??= IniWriteOptions.DlssgSm86;
        var (start, end) = FindSection(section);

        if (start >= 0)
        {
            for (var i = start + 1; i < end; i++)
            {
                if (!TryParseKey(_lines[i].Text, key, out var valueStart)) continue;
                var line = _lines[i];
                var newText = options.PreserveSpacing
                    ? PreserveSpacingValue(line.Text, valueStart, value)
                    : $"{key}={value}";
                _lines[i] = new IniLine(newText, line.Eol);
                return true;
            }

            var insertAt = options.Insertion switch
            {
                IniKeyInsertion.AfterSectionHeader => start + 1,
                IniKeyInsertion.BeforeNextSection => end,
                _ => LastContentLineAfter(start, end) + 1
            };
            InsertLine(insertAt, $"{key}={value}", options.EnsureTrailingNewlineOnInsert);
            return true;
        }

        AppendSection(section, key, value, options);
        return true;
    }

    /// <summary>Renders the document, restoring the BOM when the source had one.</summary>
    public string ToText() => _bom + Render();

    /// <summary>Writes the exact rendered bytes, re-emitting the BOM only when present.</summary>
    public void Save(string path) => File.WriteAllBytes(path, Encoding.UTF8.GetBytes(ToText()));

    private static bool IsComment(string trimmed) => trimmed[0] == ';' || trimmed[0] == '#';

    private static List<IniLine> Tokenize(string body)
    {
        var lines = new List<IniLine>();
        var pos = 0;
        while (pos < body.Length)
        {
            var lf = body.IndexOf('\n', pos);
            if (lf < 0)
            {
                lines.Add(new IniLine(body[pos..], string.Empty));
                break;
            }
            var crlf = lf > pos && body[lf - 1] == '\r';
            lines.Add(new IniLine(body[pos..(crlf ? lf - 1 : lf)], crlf ? "\r\n" : "\n"));
            pos = lf + 1;
        }
        return lines;
    }

    private static string DetectNewLine(List<IniLine> lines)
    {
        foreach (var line in lines)
            if (line.Eol.Length != 0)
                return line.Eol;
        // The editors this replaced appended literal "\n" when the source had no line ending
        // (empty file or a single line at EOF). Environment.NewLine would make the very same
        // edit produce CRLF on Windows and LF on Linux, breaking cross-platform parity.
        return "\n";
    }

    private (int Start, int End) FindSection(string section)
    {
        var header = $"[{section}]";
        for (var i = 0; i < _lines.Count; i++)
        {
            if (!string.Equals(_lines[i].Text.Trim(), header, StringComparison.OrdinalIgnoreCase))
                continue;
            var end = i + 1;
            while (end < _lines.Count && !_lines[end].Text.TrimStart().StartsWith('[')) end++;
            return (i, end);
        }
        return (-1, -1);
    }

    private static bool TryParseKey(string lineText, string key, out int valueStart)
    {
        valueStart = -1;
        var eq = lineText.IndexOf('=');
        if (eq <= 0) return false;
        var name = lineText[..eq].Trim();
        if (name.StartsWith(';') || name.StartsWith('#')) return false;
        if (!name.Equals(key, StringComparison.OrdinalIgnoreCase)) return false;
        valueStart = eq + 1;
        return true;
    }

    private static string PreserveSpacingValue(string lineText, int valueStart, string value)
    {
        var afterEq = lineText[valueStart..];
        var indent = afterEq.Length - afterEq.TrimStart().Length;
        return lineText[..valueStart] + afterEq[..indent] + value;
    }

    private int LastContentLineAfter(int start, int end)
    {
        var last = start;
        for (var i = start + 1; i < end; i++)
        {
            var trimmed = _lines[i].Text.Trim();
            if (trimmed.Length == 0 || IsComment(trimmed)) continue;
            last = i;
        }
        return last;
    }

    private void InsertLine(int at, string text, bool ensureTrailingNewline)
    {
        if (at > 0 && _lines[at - 1].Eol.Length == 0)
            _lines[at - 1] = _lines[at - 1] with { Eol = _newLine };

        var eol = at < _lines.Count || ensureTrailingNewline || _trailingNewline ? _newLine : string.Empty;
        _lines.Insert(at, new IniLine(text, eol));
    }

    private void AppendSection(string section, string key, string value, IniWriteOptions options)
    {
        switch (options.MissingSection)
        {
            case IniMissingSectionStyle.AppendWithBlankLine:
                if (_lines.Count > 0 && _lines[^1].Text.Trim().Length > 0)
                {
                    if (_lines[^1].Eol.Length == 0)
                        _lines[^1] = _lines[^1] with { Eol = _newLine };
                    _lines.Add(new IniLine(string.Empty, _newLine));
                }
                break;

            case IniMissingSectionStyle.AppendWithTrimmedSeparator:
                while (_lines.Count > 0 && _lines[^1].Text.Trim().Length == 0 &&
                       !string.IsNullOrEmpty(_lines[^1].Eol))
                    _lines.RemoveAt(_lines.Count - 1);
                if (_lines.Count > 0)
                {
                    var last = _lines[^1];
                    _lines[^1] = last with { Text = last.Text.TrimEnd(), Eol = _newLine };
                }
                else
                {
                    _lines.Add(new IniLine(string.Empty, _newLine));
                }
                _lines.Add(new IniLine(string.Empty, _newLine));
                break;

            default: // AppendDirectly
                if (_lines.Count > 0 && _lines[^1].Eol.Length == 0)
                    _lines[^1] = _lines[^1] with { Eol = _newLine };
                break;
        }

        var finalEol = options.EnsureTrailingNewline || _trailingNewline ? _newLine : string.Empty;
        _lines.Add(new IniLine($"[{section}]", _newLine));
        _lines.Add(new IniLine($"{key}={value}", finalEol));
    }

    private string Render()
    {
        var sb = new StringBuilder();
        foreach (var line in _lines)
            sb.Append(line.Text).Append(line.Eol);
        return sb.ToString();
    }
}

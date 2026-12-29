// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
    private readonly Encoding _encoding;

    private IniDocument(string body, Encoding? encoding = null)
    {
        _encoding = encoding ?? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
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

        Encoding encoding;
        int offset;
        bool hasBom;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            offset = 3;
            hasBom = true;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encoding = Encoding.Unicode; // UTF-16 LE
            offset = 2;
            hasBom = true;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encoding = Encoding.BigEndianUnicode; // UTF-16 BE
            offset = 2;
            hasBom = true;
        }
        else
        {
            offset = 0;
            hasBom = false;
            try
            {
                encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                _ = encoding.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                // Legacy ANSI/CP1252 INI: Latin-1 maps bytes 1:1, so saving with the same
                // encoding round-trips the original bytes instead of replacing them with U+FFFD.
                encoding = Encoding.Latin1;
            }
        }

        var text = encoding.GetString(bytes, offset, bytes.Length - offset);
        return new IniDocument((hasBom ? "\uFEFF" : string.Empty) + text, encoding);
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
        ValidateSection(section);
        ValidateKey(key);
        ValidateValue(value);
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

    /// <summary>Writes the exact rendered bytes (in the source encoding, re-emitting the BOM only
    /// when present) through a temp file + rename so a crash or lock can't truncate the original.</summary>
    public void Save(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(fullPath) ?? ".";
        var tempPath = Path.Combine(dir, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(tempPath, _encoding.GetBytes(ToText()));
            File.Move(tempPath, fullPath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* best effort */ }
        }
    }

    private static void ValidateSection(string section)
    {
        if (string.IsNullOrWhiteSpace(section))
            throw new ArgumentException("A section name is required.", nameof(section));
        if (section.Contains('\r') || section.Contains('\n') || section.Contains(']'))
            throw new ArgumentException("Section names cannot contain line breaks or ']'.", nameof(section));
    }

    private static void ValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("A key is required.", nameof(key));
        if (key.Contains('\r') || key.Contains('\n') || key.Contains('='))
            throw new ArgumentException("Keys cannot contain line breaks or '='.", nameof(key));
    }

    private static void ValidateValue(string value)
    {
        if (value.Contains('\r') || value.Contains('\n'))
            throw new ArgumentException("Values cannot contain line breaks.", nameof(value));
    }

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
        var rest = afterEq[indent..];

        // Preserve a trailing inline comment ("Key = 1 ; note") and the spacing before it.
        for (var i = 1; i < rest.Length; i++)
        {
            if ((rest[i] == ';' || rest[i] == '#') && char.IsWhiteSpace(rest[i - 1]))
            {
                var tailStart = i;
                while (tailStart > 0 && char.IsWhiteSpace(rest[tailStart - 1])) tailStart--;
                return lineText[..valueStart] + afterEq[..indent] + value + rest[tailStart..];
            }
        }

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

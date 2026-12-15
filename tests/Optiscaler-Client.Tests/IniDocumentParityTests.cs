// Regression net for the three adapters: each legacy editor is reproduced here verbatim and
// compared against IniDocument over a matrix of section/key presence, comments and trailing
// newlines. Any drift in the shared abstraction shows up as a failing parity case.
using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class IniDocumentParityTests
{
    public static TheoryData<string, string, string> Cases => new()
    {
        { "[S]\nA=1\n", "S", "A" },             // replace existing
        { "[S]\nA = 1   \n", "S", "A" },        // replace with spacing
        { "[S]\nA=1\nB=2\n", "S", "New" },      // insert into existing section
        { "[S]\n", "S", "New" },                // insert into empty section
        { "[S]", "S", "New" },                  // insert at EOF without a newline
        { "[S]\n\n; tail\n", "S", "New" },      // insert before trailing comments
        { "[Other]\nA=1\n", "S", "New" },       // append missing section
        { "[Other]\nA=1\n\n\n", "S", "New" },   // append after trailing whitespace
        { "", "S", "New" },                     // append into an empty file
        { "[S]\r\nA=1\r\n", "S", "New" },       // CRLF input
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void AmdBridgeAdapter_MatchesLegacyEditor(string text, string section, string key)
    {
        var expected = LegacyAmd(text, section, key, "value");
        var doc = IniDocument.Parse(text);
        doc.SetValue(section, key, "value", IniWriteOptions.AmdNrBridge);

        Assert.Equal(expected, doc.ToText());
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void DlssgAdapter_MatchesLegacyEditor(string text, string section, string key)
    {
        var expected = LegacyDlssg(text, section, key, "value");
        var doc = IniDocument.Parse(text);
        doc.SetValue(section, key, "value", IniWriteOptions.DlssgSm86);

        Assert.Equal(expected, doc.ToText());
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void OptiScalerAdapter_MatchesLegacyEditorOnLfFiles(string text, string section, string key)
    {
        if (text.Contains("\r\n")) return; // legacy WriteAllLines normalized EOL; the adapter keeps them
        if (text.Contains(" = ")) return;  // legacy missed "Key = Value"; the adapter fixes that
        var expected = LegacyOptiScaler(text, section, key, "value");
        var doc = IniDocument.Parse(text);
        doc.SetValue(section, key, "value", IniWriteOptions.OptiScaler);

        Assert.Equal(expected, doc.ToText());
    }

    private static string LegacyAmd(string text, string section, string key, string value)
    {
        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = text.Split('\n').ToList();
        var (start, end) = LegacyFindSection(lines, section);
        if (start < 0)
            return text.TrimEnd() + newline + newline + $"[{section}]" + newline + $"{key}={value}" + newline;

        for (var i = start + 1; i < end; i++)
        {
            if (!LegacyTryKey(lines[i], key, out var valueStart)) continue;
            var line = lines[i];
            var cr = line.EndsWith('\r') ? "\r" : "";
            var prefix = line.Substring(0, valueStart);
            var afterEq = line.Substring(valueStart).TrimEnd('\r');
            var leading = afterEq.Length - afterEq.TrimStart().Length;
            lines[i] = prefix + afterEq.Substring(0, leading) + value + cr;
            return string.Join('\n', lines);
        }

        lines.Insert(start + 1, $"{key}={value}" + (newline == "\r\n" ? "\r" : ""));
        return string.Join('\n', lines);
    }

    private static string LegacyDlssg(string text, string section, string key, string value)
    {
        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = text.Length == 0 ? new List<string>() : text.Split(newline).ToList();
        bool endsWithNewline = text.EndsWith(newline);
        if (endsWithNewline) lines.RemoveAt(lines.Count - 1);

        int sectionStart = -1, sectionEnd = lines.Count;
        for (var i = 0; i < lines.Count; i++)
        {
            var t = lines[i].Trim();
            if (t.StartsWith('[') && t.EndsWith(']'))
            {
                if (sectionStart >= 0) { sectionEnd = i; break; }
                if (string.Equals(t[1..^1].Trim(), section, StringComparison.OrdinalIgnoreCase))
                    sectionStart = i + 1;
            }
        }

        if (sectionStart < 0)
        {
            if (lines.Count > 0 && lines[^1].Trim().Length > 0) lines.Add(string.Empty);
            lines.Add($"[{section}]");
            lines.Add($"{key}={value}");
        }
        else
        {
            var insertAt = sectionStart;
            var replaced = false;
            for (var i = sectionStart; i < sectionEnd; i++)
            {
                var t = lines[i].Trim();
                if (t.Length == 0 || t[0] == ';' || t[0] == '#') continue;
                insertAt = i + 1;
                var eq = t.IndexOf('=');
                if (eq <= 0 || !string.Equals(t[..eq].Trim(), key, StringComparison.OrdinalIgnoreCase)) continue;
                lines[i] = $"{key}={value}";
                replaced = true;
                break;
            }
            if (!replaced) lines.Insert(insertAt, $"{key}={value}");
        }

        var output = new System.Text.StringBuilder(string.Join(newline, lines));
        if (endsWithNewline || text.Length == 0) output.Append(newline);
        return output.ToString();
    }

    private static string LegacyOptiScaler(string text, string section, string key, string value)
    {
        // ReadAllLines on LF files drops the trailing empty element after a final newline.
        var lines = text.Length == 0 ? new List<string>() : text.Split('\n').ToList();
        if (text.EndsWith('\n')) lines.RemoveAt(lines.Count - 1);
        var sectionHeader = $"[{section}]";
        var keyFound = false;
        var inTargetSection = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.Equals(sectionHeader, StringComparison.OrdinalIgnoreCase))
            {
                inTargetSection = true;
                continue;
            }
            if (line.StartsWith('[') && !line.Equals(sectionHeader, StringComparison.OrdinalIgnoreCase))
            {
                if (inTargetSection && !keyFound)
                {
                    lines.Insert(i, $"{key}={value}");
                    keyFound = true;
                    break;
                }
                inTargetSection = false;
            }
            if (inTargetSection && line.StartsWith($"{key}=", StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = $"{key}={value}";
                keyFound = true;
                break;
            }
        }
        if (!keyFound)
        {
            if (inTargetSection) lines.Add($"{key}={value}");
            else { lines.Add(sectionHeader); lines.Add($"{key}={value}"); }
        }
        // WriteAllLines writes Environment.NewLine after every line (LF on Linux, where this runs).
        return string.Join("\n", lines) + "\n";
    }

    private static (int Start, int End) LegacyFindSection(IList<string> lines, string section)
    {
        var header = $"[{section}]";
        for (var i = 0; i < lines.Count; i++)
        {
            if (!lines[i].Trim().Equals(header, StringComparison.OrdinalIgnoreCase)) continue;
            var end = i + 1;
            while (end < lines.Count && !lines[end].TrimStart().StartsWith('[')) end++;
            return (i, end);
        }
        return (-1, -1);
    }

    private static bool LegacyTryKey(string line, string key, out int valueStart)
    {
        valueStart = -1;
        var eq = line.IndexOf('=');
        if (eq <= 0) return false;
        var name = line.Substring(0, eq).Trim();
        if (name.StartsWith(';') || !name.Equals(key, StringComparison.OrdinalIgnoreCase)) return false;
        valueStart = eq + 1;
        return true;
    }
}

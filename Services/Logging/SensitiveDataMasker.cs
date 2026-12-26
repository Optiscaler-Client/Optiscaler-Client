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

using System.Text.RegularExpressions;

namespace OptiscalerClient.Services;

/// <summary>
/// Central redaction applied before any log entry reaches a sink. Masks credentials embedded in
/// proxy URLs, Authorization headers, bearer tokens, password/API-key key-value pairs (JSON,
/// query strings, INI-style and CLI flags) and well-known token prefixes. The operation is
/// best-effort and idempotent; it never throws.
/// </summary>
public static class SensitiveDataMasker
{
    public const string MaskValue = "***";

    private static readonly Regex UriCredentialPattern = new(
        @"(?<scheme>[a-zA-Z][a-zA-Z0-9+.\-]*://)(?<user>[^/\s:@]*):(?<password>[^@\s/]+)@",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex AuthorizationPattern = new(
        @"(?<prefix>\bAuthorization\b[""']?\s*[:=]\s*[""']?(?:(?:Bearer|Basic)\s+)?)(?<value>[^""'\s,;&}\]]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex SchemeCredentialPattern = new(
        @"(?<prefix>\b(?:Bearer|Basic)\s+)(?<value>[A-Za-z0-9\-._~+/=]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex KeyValuePattern = new(
        @"(?<prefix>\b(?:proxy[_\-]?password|proxy[_\-]?pass|password|passwd|pwd|secret|client[_\-]?secret|" +
        @"steamgriddb[_\-]?api[_\-]?key|last[_\-]?cover[_\-]?search[_\-]?api[_\-]?key|" +
        @"api[_\-]?key|apikey|access[_\-]?token|refresh[_\-]?token|auth[_\-]?token|private[_\-]?key|token)\b" +
        @"[""']?\s*[:=]\s*[""']?)(?<value>[^""'\s,;&}\]]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex CliSecretPattern = new(
        @"(?<prefix>--?(?:password|passwd|token|api[_\-]?key|secret)\s+)(?<value>\S+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex KnownTokenPattern = new(
        @"\b(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|sk-[A-Za-z0-9_\-]{16,})\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string Mask(string? input)
    {
        var text = input ?? string.Empty;
        if (text.Length == 0) return text;

        try
        {
            text = UriCredentialPattern.Replace(text, match =>
                $"{match.Groups["scheme"].Value}{match.Groups["user"].Value}:{MaskValue}@");
            text = AuthorizationPattern.Replace(text, match =>
                $"{match.Groups["prefix"].Value}{MaskValue}");
            text = SchemeCredentialPattern.Replace(text, match =>
                $"{match.Groups["prefix"].Value}{MaskValue}");
            text = KeyValuePattern.Replace(text, match =>
                $"{match.Groups["prefix"].Value}{MaskValue}");
            text = CliSecretPattern.Replace(text, match =>
                $"{match.Groups["prefix"].Value}{MaskValue}");
            text = KnownTokenPattern.Replace(text, MaskValue);
            return text;
        }
        catch
        {
            // Redaction must never break logging. Fail closed by returning a generic placeholder
            // rather than ever risking leaking the raw text.
            return "[redacted]";
        }
    }
}

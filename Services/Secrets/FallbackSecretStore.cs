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
using System.IO;

namespace OptiscalerClient.Services;

/// <summary>
/// Uses an OS keyring when it works and transparently falls back to a second store (the 0600
/// file store) when the keyring is unavailable or fails. Once the primary fails in a process it
/// is skipped for the rest of the lifetime so headless systems do not spawn a failing CLI per save.
/// </summary>
public sealed class FallbackSecretStore : ISecretStore
{
    private readonly ISecretStore _primary;
    private readonly ISecretStore _fallback;
    private volatile bool _primaryDisabled;

    public FallbackSecretStore(ISecretStore primary, ISecretStore fallback)
    {
        _primary = primary ?? throw new ArgumentNullException(nameof(primary));
        _fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
    }

    public string? Get(string key)
    {
        if (!_primaryDisabled)
        {
            try
            {
                var value = _primary.Get(key);
                if (!string.IsNullOrEmpty(value)) return value;
            }
            catch
            {
                _primaryDisabled = true;
            }
        }
        return _fallback.Get(key);
    }

    public void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            Delete(key);
            return;
        }

        var storedInPrimary = false;
        if (!_primaryDisabled)
        {
            try
            {
                _primary.Set(key, value);
                storedInPrimary = true;
            }
            catch
            {
                _primaryDisabled = true;
            }
        }

        if (storedInPrimary)
        {
            try { _fallback.Delete(key); } catch { /* stale fallback cleanup is best effort */ }
            return;
        }

        _fallback.Set(key, value);
    }

    public void Delete(string key)
    {
        if (!_primaryDisabled)
        {
            try { _primary.Delete(key); }
            catch { _primaryDisabled = true; }
        }
        _fallback.Delete(key);
    }
}

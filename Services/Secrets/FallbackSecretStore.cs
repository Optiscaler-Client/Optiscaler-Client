// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
        // The fallback only holds changes the keyring could not take, so they are newer than
        // whatever the keyring still has: they win, and are handed over once it works again.
        var pending = _fallback.Get(key);
        if (!string.IsNullOrEmpty(pending))
        {
            if (TryPrimary(() => _primary.Set(key, pending))) TryClearPending(key);
            return pending;
        }
        if (!string.IsNullOrEmpty(_fallback.Get(PendingDeleteKey(key))))
        {
            if (TryPrimary(() => _primary.Delete(key))) TryClearPending(key);
            return null;
        }

        string? value = null;
        TryPrimary(() => value = _primary.Get(key));
        return string.IsNullOrEmpty(value) ? null : value;
    }

    public void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            Delete(key);
            return;
        }

        // A leftover pending change would override the new value, so failing to clear it is an error.
        if (TryPrimary(() => _primary.Set(key, value))) ClearPending(key);
        else _fallback.Set(key, value);
    }

    public void Delete(string key)
    {
        if (TryPrimary(() => _primary.Delete(key)))
        {
            ClearPending(key);
            return;
        }

        // The keyring may still hold the old value: remember the deletion so it cannot reappear.
        _fallback.Set(PendingDeleteKey(key), "1");
        _fallback.Delete(key);
    }

    private static string PendingDeleteKey(string key) => key + "#deleted";

    private bool TryPrimary(Action action)
    {
        if (_primaryDisabled) return false;
        try
        {
            action();
            return true;
        }
        catch
        {
            _primaryDisabled = true;
            return false;
        }
    }

    /// <summary>Drops the deletion marker first: a pending value takes precedence over it.</summary>
    private void ClearPending(string key)
    {
        _fallback.Delete(PendingDeleteKey(key));
        _fallback.Delete(key);
    }

    private void TryClearPending(string key)
    {
        try { ClearPending(key); } catch { /* still pending; retried on the next read */ }
    }
}

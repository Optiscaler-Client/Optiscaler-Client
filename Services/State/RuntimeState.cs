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

namespace OptiscalerClient.Services;

/// <summary>Time seam for services whose caches/timestamps can otherwise depend on the wall clock.</summary>
public interface IClock
{
    DateTime UtcNow { get; }

    DateTime Now { get; }
}

/// <summary>Default production clock.</summary>
public sealed class SystemClock : IClock
{
    public static SystemClock Instance { get; } = new();

    private SystemClock()
    {
    }

    public DateTime UtcNow => DateTime.UtcNow;

    public DateTime Now => DateTime.Now;
}

/// <summary>Test-friendly clock that always returns one fixed instant.</summary>
public sealed class FixedClock : IClock
{
    public FixedClock(DateTime utcNow)
    {
        UtcNow = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }

    public DateTime UtcNow { get; }

    public DateTime Now => UtcNow.ToLocalTime();
}

/// <summary>Root directory seam for services that persist config, caches, backups or logs.</summary>
public interface IAppDataRoot
{
    string RootPath { get; }
}

/// <summary>
/// Default AppData root. Resolves through <see cref="AppPaths.GetAppDataRoot"/> unless an explicit
/// root is supplied, so tests can isolate filesystem services without mutating a process-wide env var.
/// </summary>
public sealed class AppDataRoot : IAppDataRoot
{
    private readonly object _sync = new();
    private string? _rootPath;

    public AppDataRoot()
    {
    }

    public AppDataRoot(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
            throw new ArgumentException("AppData root must not be empty.", nameof(rootPath));

        _rootPath = rootPath;
    }

    public string RootPath
    {
        get
        {
            var cached = _rootPath;
            if (cached != null) return cached;

            lock (_sync)
            {
                return _rootPath ??= AppPaths.GetAppDataRoot();
            }
        }
    }
}

/// <summary>
/// Named, instance-scoped cache holder. Services resolve their mutable process state through this
/// registry instead of private static fields, so a test (or an isolated service graph) can create
/// an independent runtime state and run concurrently with others.
/// </summary>
public interface ICacheRegistry
{
    T GetOrCreate<T>(string key, Func<T> factory) where T : class;

    bool TryGet<T>(string key, out T? value) where T : class;

    bool Remove(string key);

    void Clear();
}

/// <summary>Thread-safe implementation of <see cref="ICacheRegistry"/>.</summary>
public sealed class CacheRegistry : ICacheRegistry
{
    private readonly Dictionary<string, object> _entries = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public T GetOrCreate<T>(string key, Func<T> factory) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);

        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var existing))
            {
                if (existing is T typed) return typed;
                throw new InvalidOperationException(
                    $"Cache entry '{key}' already holds '{existing.GetType().Name}', not '{typeof(T).Name}'.");
            }

            var created = factory() ?? throw new InvalidOperationException(
                $"Cache factory for '{key}' returned null.");
            _entries[key] = created;
            return created;
        }
    }

    public bool TryGet<T>(string key, out T? value) where T : class
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            value = null;
            return false;
        }

        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var existing) && existing is T typed)
            {
                value = typed;
                return true;
            }
        }

        value = null;
        return false;
    }

    public bool Remove(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        lock (_gate)
        {
            return _entries.Remove(key);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
        }
    }
}

/// <summary>Injectable runtime context: clock, AppData root and instance-scoped cache registry.</summary>
public interface IRuntimeState
{
    IClock Clock { get; }

    IAppDataRoot AppDataRoot { get; }

    ICacheRegistry Caches { get; }
}

/// <summary>Default <see cref="IRuntimeState"/> implementation.</summary>
public sealed class AppRuntimeState : IRuntimeState
{
    public AppRuntimeState()
        : this(new AppDataRoot(), SystemClock.Instance, new CacheRegistry())
    {
    }

    public AppRuntimeState(string rootPath)
        : this(new AppDataRoot(rootPath), SystemClock.Instance, new CacheRegistry())
    {
    }

    public AppRuntimeState(
        IAppDataRoot appDataRoot,
        IClock? clock = null,
        ICacheRegistry? caches = null)
    {
        AppDataRoot = appDataRoot ?? throw new ArgumentNullException(nameof(appDataRoot));
        Clock = clock ?? SystemClock.Instance;
        Caches = caches ?? new CacheRegistry();
    }

    public IClock Clock { get; }

    public IAppDataRoot AppDataRoot { get; }

    public ICacheRegistry Caches { get; }
}

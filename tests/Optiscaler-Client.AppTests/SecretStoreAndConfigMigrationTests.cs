// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

public sealed class SecretStoreAndConfigMigrationTests
{
    private static ConfigStore CreateStore(TempDirectoryFixture fixture, ISecretStore secretStore) =>
        new(Path.Combine(fixture.Root, "config.json"),
            new UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            runtimeState: new AppRuntimeState(fixture.Root),
            secretStore: secretStore);

    [Fact]
    public void Save_RoundTripsSecretsThroughStore_WithoutPlaintextInConfigJson()
    {
        using var fixture = new TempDirectoryFixture("secrets-roundtrip");
        var configPath = Path.Combine(fixture.Root, "config.json");
        var secrets = new InMemorySecretStore();
        var store = CreateStore(fixture, secrets);

        var config = store.Load();
        config.Network.ProxyRequiresAuth = true;
        config.Network.ProxyUsername = "alice";
        config.Network.ProxyPassword = "proxy-secret";
        config.SteamGridDBApiKey = "sgdb-secret";
        config.LastCoverSearchApiKey = "last-secret";
        store.Save(config);

        var savedJson = File.ReadAllText(configPath);
        Assert.DoesNotContain("proxy-secret", savedJson);
        Assert.DoesNotContain("sgdb-secret", savedJson);
        Assert.DoesNotContain("last-secret", savedJson);
        using (var doc = JsonDocument.Parse(savedJson))
        {
            Assert.False(doc.RootElement.TryGetProperty("SteamGridDBApiKey", out _));
            Assert.False(doc.RootElement.TryGetProperty("LastCoverSearchApiKey", out _));
            Assert.False(doc.RootElement.GetProperty("Network").TryGetProperty("ProxyPassword", out _));
        }
        Assert.Equal("proxy-secret", secrets.Get(SecretKeys.ProxyPassword));
        Assert.Equal("sgdb-secret", secrets.Get(SecretKeys.SteamGridDBApiKey));
        Assert.Equal("last-secret", secrets.Get(SecretKeys.LastCoverSearchApiKey));

        var reloadStore = CreateStore(fixture, secrets);
        var reloaded = reloadStore.Load();
        Assert.Equal("proxy-secret", reloaded.Network.ProxyPassword);
        Assert.Equal("sgdb-secret", reloaded.SteamGridDBApiKey);
        Assert.Equal("last-secret", reloaded.LastCoverSearchApiKey);
    }

    [Fact]
    public void Load_LegacyConfig_MigratesSecretsAndStripsPlaintextPreservingUnknownFields()
    {
        using var fixture = new TempDirectoryFixture("secrets-migration");
        var configPath = Path.Combine(fixture.Root, "config.json");
        const string legacy = """
            {
              "Language": "tr",
              "FutureSetting": { "Enabled": true },
              "SteamGridDBApiKey": "legacy-sgdb-key",
              "LastCoverSearchApiKey": "legacy-last-key",
              "Network": {
                "UseSystemProxy": false,
                "ProxyHost": "proxy.test",
                "ProxyPort": 8080,
                "ProxyRequiresAuth": true,
                "ProxyUsername": "bob",
                "ProxyPassword": "legacy-proxy-pass"
              }
            }
            """;
        File.WriteAllText(configPath, legacy);
        var secrets = new InMemorySecretStore();
        var store = CreateStore(fixture, secrets);

        var config = store.Load();

        Assert.Equal("tr", config.Language);
        Assert.Equal("legacy-sgdb-key", config.SteamGridDBApiKey);
        Assert.Equal("legacy-last-key", config.LastCoverSearchApiKey);
        Assert.Equal("legacy-proxy-pass", config.Network.ProxyPassword);
        Assert.Equal("proxy.test", config.Network.ProxyHost);
        Assert.Equal("bob", config.Network.ProxyUsername);
        Assert.Equal("legacy-sgdb-key", secrets.Get(SecretKeys.SteamGridDBApiKey));
        Assert.Equal("legacy-last-key", secrets.Get(SecretKeys.LastCoverSearchApiKey));
        Assert.Equal("legacy-proxy-pass", secrets.Get(SecretKeys.ProxyPassword));

        var rewritten = File.ReadAllText(configPath);
        Assert.DoesNotContain("legacy-sgdb-key", rewritten);
        Assert.DoesNotContain("legacy-last-key", rewritten);
        Assert.DoesNotContain("legacy-proxy-pass", rewritten);
        using (var doc = JsonDocument.Parse(rewritten))
        {
            var root = doc.RootElement;
            Assert.False(root.TryGetProperty("SteamGridDBApiKey", out _));
            Assert.False(root.TryGetProperty("LastCoverSearchApiKey", out _));
            Assert.False(root.GetProperty("Network").TryGetProperty("ProxyPassword", out _));
            Assert.True(root.GetProperty("FutureSetting").GetProperty("Enabled").GetBoolean());
            Assert.Equal("tr", root.GetProperty("Language").GetString());
            Assert.Equal("proxy.test", root.GetProperty("Network").GetProperty("ProxyHost").GetString());
            Assert.Equal("bob", root.GetProperty("Network").GetProperty("ProxyUsername").GetString());
        }
    }

    [Fact]
    public void Save_WhenSecretStoreFails_DoesNotThrowOrWritePlaintext()
    {
        using var fixture = new TempDirectoryFixture("secrets-failure");
        var configPath = Path.Combine(fixture.Root, "config.json");
        var store = CreateStore(fixture, new ThrowingSecretStore());
        var config = store.Load();
        config.SteamGridDBApiKey = "must-not-leak";
        store.Save(config);

        var saved = File.ReadAllText(configPath);
        Assert.DoesNotContain("must-not-leak", saved);
        using var doc = JsonDocument.Parse(saved);
        Assert.False(doc.RootElement.TryGetProperty("SteamGridDBApiKey", out _));
    }

    [Fact]
    public void FileSecretStore_RoundTripsWithOwnerOnlyPermissions()
    {
        using var fixture = new TempDirectoryFixture("secrets-file");
        var directory = Path.Combine(fixture.Root, "secrets");
        var store = new FileSecretStore(directory);

        Assert.Null(store.Get(SecretKeys.ProxyPassword));
        store.Set(SecretKeys.ProxyPassword, "s3cr3t-value");
        Assert.Equal("s3cr3t-value", store.Get(SecretKeys.ProxyPassword));

        var filePath = store.GetPathForKey(SecretKeys.ProxyPassword);
        Assert.True(File.Exists(filePath));
        Assert.StartsWith(Path.GetFullPath(directory), filePath, StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(directory));
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(filePath));
        }

        store.Delete(SecretKeys.ProxyPassword);
        Assert.Null(store.Get(SecretKeys.ProxyPassword));
        Assert.False(File.Exists(filePath));
    }

    [Fact]
    public void FileSecretStore_HashesKeysSoTraversalCannotEscapeDirectory()
    {
        using var fixture = new TempDirectoryFixture("secrets-traversal");
        var directory = Path.Combine(fixture.Root, "secrets");
        var store = new FileSecretStore(directory);
        store.Set("../escape", "value");

        var filePath = store.GetPathForKey("../escape");
        Assert.StartsWith(Path.GetFullPath(directory), Path.GetFullPath(filePath), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(fixture.Root, "escape")));
        Assert.Equal("value", store.Get("../escape"));
    }

    [Fact]
    public void InMemorySecretStore_GetSetDeleteBehaveLikeSecretStore()
    {
        var store = new InMemorySecretStore();
        Assert.Null(store.Get("key"));
        store.Set("key", "value");
        Assert.Equal("value", store.Get("key"));
        store.Set("key", "");
        Assert.Null(store.Get("key"));
        store.Set("key", "other");
        store.Delete("key");
        Assert.Null(store.Get("key"));
    }

    [Fact]
    public void FallbackSecretStore_UsesFallbackWhenPrimaryFailsAndStopsRetryingPrimary()
    {
        var primary = new ThrowingSecretStore();
        var fallback = new InMemorySecretStore();
        var store = new FallbackSecretStore(primary, fallback);

        store.Set("key", "value");
        Assert.Equal(1, primary.Calls);
        Assert.Equal("value", fallback.Get("key"));
        Assert.Equal("value", store.Get("key"));
        Assert.Equal(1, primary.Calls);

        store.Delete("key");
        Assert.Equal(1, primary.Calls);
        Assert.Null(fallback.Get("key"));
        Assert.Null(store.Get("key"));
    }

    [Fact]
    public void Load_LegacyConfig_WhenSecretStoreWriteFails_KeepsPlaintextForRetry()
    {
        using var fixture = new TempDirectoryFixture("secrets-migration-failure");
        var configPath = Path.Combine(fixture.Root, "config.json");
        const string legacy = """
            {
              "SteamGridDBApiKey": "must-survive-failure",
              "Network": { "ProxyPassword": "proxy-must-survive" }
            }
            """;
        File.WriteAllText(configPath, legacy);
        var store = CreateStore(fixture, new ThrowingSecretStore());

        var config = store.Load();

        Assert.Equal("must-survive-failure", config.SteamGridDBApiKey);
        Assert.Equal("proxy-must-survive", config.Network.ProxyPassword);
        var onDisk = File.ReadAllText(configPath);
        Assert.Contains("must-survive-failure", onDisk);
        Assert.Contains("proxy-must-survive", onDisk);
    }

    [Fact]
    public void Save_WhenClearingSecretFails_RetriesAndKeepsStoredValue()
    {
        using var fixture = new TempDirectoryFixture("secrets-clear-failure");
        var configPath = Path.Combine(fixture.Root, "config.json");
        var secrets = new FailingDeleteSecretStore();
        secrets.Set(SecretKeys.SteamGridDBApiKey, "old-key");
        var store = CreateStore(fixture, secrets);
        var config = store.Load();
        config.SteamGridDBApiKey = string.Empty;

        store.Save(config);

        Assert.Equal(2, secrets.DeleteAttempts);
        Assert.Equal("old-key", secrets.Get(SecretKeys.SteamGridDBApiKey));
    }

    [Fact]
    public void Save_OnlyTouchesSecretStoreWhenASecretChanged()
    {
        using var fixture = new TempDirectoryFixture("secrets-unchanged");
        var secrets = new ToggleSecretStore();
        secrets.Inner.Set(SecretKeys.SteamGridDBApiKey, "key");
        var store = CreateStore(fixture, secrets);
        var config = store.Load();
        secrets.Calls = 0;

        config.WindowMaximized = !config.WindowMaximized;
        store.Save(config);
        store.Save(config);
        Assert.Equal(0, secrets.Calls);

        config.SteamGridDBApiKey = "new-key";
        store.Save(config);
        store.Save(config);
        Assert.Equal(1, secrets.Calls);
        Assert.Equal("new-key", secrets.Inner.Get(SecretKeys.SteamGridDBApiKey));

        config.SteamGridDBApiKey = string.Empty;
        store.Save(config);
        store.Save(config);
        Assert.Equal(2, secrets.Calls);
        Assert.Null(secrets.Inner.Get(SecretKeys.SteamGridDBApiKey));
    }

    [Fact]
    public void Save_RetriesASecretThatCouldNotBeStored()
    {
        using var fixture = new TempDirectoryFixture("secrets-retry");
        var secrets = new ToggleSecretStore();
        var store = CreateStore(fixture, secrets);
        var config = store.Load();
        config.SteamGridDBApiKey = "key";

        secrets.Fail = true;
        store.Save(config);
        secrets.Fail = false;
        store.Save(config);

        Assert.Equal("key", secrets.Inner.Get(SecretKeys.SteamGridDBApiKey));
    }

    [Fact]
    public void Save_AfterFailedRead_DoesNotDeleteTheStoredSecret()
    {
        using var fixture = new TempDirectoryFixture("secrets-unreadable");
        var secrets = new ToggleSecretStore { Fail = true };
        secrets.Inner.Set(SecretKeys.SteamGridDBApiKey, "key");
        var store = CreateStore(fixture, secrets);
        var config = store.Load();

        secrets.Fail = false;
        store.Save(config);

        Assert.Equal("key", secrets.Inner.Get(SecretKeys.SteamGridDBApiKey));
    }

    [Fact]
    public void FallbackSecretStore_ValueSavedWhilePrimaryFailed_ReplacesTheOldOneAfterRecovery()
    {
        var primary = new ToggleSecretStore();
        var fallback = new InMemorySecretStore();
        primary.Inner.Set("key", "old");
        primary.Fail = true;
        new FallbackSecretStore(primary, fallback).Set("key", "new");

        primary.Fail = false;
        Assert.Equal("new", new FallbackSecretStore(primary, fallback).Get("key"));

        Assert.Equal("new", primary.Inner.Get("key"));
        Assert.Null(fallback.Get("key"));
    }

    [Fact]
    public void FallbackSecretStore_SecretDeletedWhilePrimaryFailed_DoesNotReappearAfterRecovery()
    {
        var primary = new ToggleSecretStore();
        var fallback = new InMemorySecretStore();
        primary.Inner.Set("key", "old");
        primary.Fail = true;
        new FallbackSecretStore(primary, fallback).Delete("key");
        Assert.Null(new FallbackSecretStore(primary, fallback).Get("key"));

        primary.Fail = false;
        Assert.Null(new FallbackSecretStore(primary, fallback).Get("key"));
        Assert.Null(primary.Inner.Get("key"));
    }

    [Fact]
    public void FallbackSecretStore_ValueSetAfterPendingDelete_SurvivesRecovery()
    {
        var primary = new ToggleSecretStore { Fail = true };
        var fallback = new InMemorySecretStore();
        var store = new FallbackSecretStore(primary, fallback);
        store.Delete("key");
        store.Set("key", "new");

        primary.Fail = false;
        Assert.Equal("new", new FallbackSecretStore(primary, fallback).Get("key"));
        Assert.Equal("new", new FallbackSecretStore(primary, fallback).Get("key"));
    }

    private sealed class ToggleSecretStore : ISecretStore
    {
        public InMemorySecretStore Inner { get; } = new();
        public bool Fail { get; set; }
        public int Calls { get; set; }

        public string? Get(string key)
        {
            Touch();
            return Inner.Get(key);
        }

        public void Set(string key, string? value)
        {
            Touch();
            Inner.Set(key, value);
        }

        public void Delete(string key)
        {
            Touch();
            Inner.Delete(key);
        }

        private void Touch()
        {
            Calls++;
            if (Fail) throw new InvalidOperationException("Secret store unavailable.");
        }
    }

    private sealed class FailingDeleteSecretStore : ISecretStore
    {
        private readonly InMemorySecretStore _inner = new();
        public int DeleteAttempts { get; private set; }

        public string? Get(string key) => _inner.Get(key);

        public void Set(string key, string? value) => _inner.Set(key, value);

        public void Delete(string key)
        {
            if (key != SecretKeys.SteamGridDBApiKey)
            {
                _inner.Delete(key);
                return;
            }
            DeleteAttempts++;
            throw new InvalidOperationException("Secret store unavailable.");
        }
    }

    private sealed class ThrowingSecretStore : ISecretStore
    {
        public int Calls { get; private set; }

        public string? Get(string key)
        {
            Calls++;
            throw new InvalidOperationException("Secret store unavailable.");
        }

        public void Set(string key, string? value)
        {
            Calls++;
            throw new InvalidOperationException("Secret store unavailable.");
        }

        public void Delete(string key)
        {
            Calls++;
            throw new InvalidOperationException("Secret store unavailable.");
        }
    }
}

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

using OptiscalerClient.Services;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests.Logging;

public sealed class AppLoggerTests
{
    private sealed class CapturingLogSink : ILogSink
    {
        private readonly object _lock = new();
        private readonly List<LogEntry> _entries = new();

        public IReadOnlyList<LogEntry> Entries
        {
            get { lock (_lock) return _entries.ToArray(); }
        }

        public void Write(LogEntry entry)
        {
            lock (_lock) _entries.Add(entry);
        }
    }

    [Fact]
    public void Logger_RoutesAllLevelsAndLazyOverloadsToSinks()
    {
        using var fixture = new TempDirectoryFixture("logger-levels");
        var logger = new AppLogger(fixture.NewDir("logs"), writeToDebug: false);
        var sink = new CapturingLogSink();
        logger.AddSink(sink);

        logger.Debug("debug message", "Test");
        logger.Info("info message", "Test");
        logger.Warn("warn message", "Test");
        logger.Error("error message", "Test");
        logger.Log(LogLevel.Warn, () => "lazy message", "Test");
        logger.Log("legacy message");

        var entries = sink.Entries;
        Assert.Equal(6, entries.Count);
        Assert.Equal(LogLevel.Debug, entries[0].Level);
        Assert.Equal(LogLevel.Info, entries[1].Level);
        Assert.Equal(LogLevel.Warn, entries[2].Level);
        Assert.Equal(LogLevel.Error, entries[3].Level);
        Assert.Equal(LogLevel.Warn, entries[4].Level);
        Assert.Equal("[Test] lazy message", entries[4].Message);
        Assert.Equal(LogLevel.Info, entries[5].Level);
        Assert.Equal("legacy message", entries[5].Message);
    }

    [Fact]
    public void Logger_PrependsContextTagOnceAndKeepsExistingTag()
    {
        using var fixture = new TempDirectoryFixture("logger-context");
        var logger = new AppLogger(fixture.NewDir("logs"), writeToDebug: false);
        var sink = new CapturingLogSink();
        logger.AddSink(sink);

        logger.Info("Installing game", "Install");
        logger.Info("[Install] Existing tagged message", "Install");
        logger.Warn("Disk issue", "  Install  ");

        var entries = sink.Entries;
        Assert.Equal("[Install] Installing game", entries[0].Message);
        Assert.Equal("Install", entries[0].Context);
        Assert.Equal("[Install] Existing tagged message", entries[1].Message);
        Assert.Equal("[Install] Disk issue", entries[2].Message);
        Assert.Equal("Install", entries[2].Context);
    }

    [Fact]
    public void SensitiveDataMasker_MasksPasswordsApiKeysAndTokens()
    {
        var proxyUrl = SensitiveDataMasker.Mask("Proxy https://alice:s3cr3t@proxy.example.com:8080/path failed");
        Assert.Contains("alice:***@proxy.example.com", proxyUrl);
        Assert.DoesNotContain("s3cr3t", proxyUrl);

        var keyValue = SensitiveDataMasker.Mask(
            "ProxyPassword=hunter2 token=abc123 {\"ProxyPassword\":\"jsonSecret\"} api_key=keyValue");
        Assert.DoesNotContain("hunter2", keyValue);
        Assert.DoesNotContain("abc123", keyValue);
        Assert.DoesNotContain("jsonSecret", keyValue);
        Assert.DoesNotContain("keyValue", keyValue);

        var query = SensitiveDataMasker.Mask("https://example.test/v1?api_key=queryKey&token=queryToken&page=2");
        Assert.DoesNotContain("queryKey", query);
        Assert.DoesNotContain("queryToken", query);
        Assert.Contains("page=2", query);

        var header = SensitiveDataMasker.Mask("Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.payload.sig");
        Assert.Contains("Authorization: Bearer ***", header);
        Assert.DoesNotContain("eyJhbGciOiJIUzI1NiJ9", header);

        var githubToken = SensitiveDataMasker.Mask("using ghp_0123456789abcdefghijklmnop for auth");
        Assert.DoesNotContain("ghp_0123456789abcdefghijklmnop", githubToken);
        Assert.Contains(SensitiveDataMasker.MaskValue, githubToken);

        var cli = SensitiveDataMasker.Mask("tool --password cliSecret --token cliToken");
        Assert.DoesNotContain("cliSecret", cli);
        Assert.DoesNotContain("cliToken", cli);

        var configKeys = SensitiveDataMasker.Mask(
            "{\"SteamGridDBApiKey\":\"sgdb-secret\",\"LastCoverSearchApiKey\":\"last-secret\",\"Network\":{\"ProxyPassword\":\"proxy-secret\"}}");
        Assert.DoesNotContain("sgdb-secret", configKeys);
        Assert.DoesNotContain("last-secret", configKeys);
        Assert.DoesNotContain("proxy-secret", configKeys);
    }

    [Fact]
    public void Logger_WritesMaskedEntriesToFile()
    {
        using var fixture = new TempDirectoryFixture("logger-file");
        var logsDir = fixture.NewDir("logs");
        var logger = new AppLogger(logsDir, writeToDebug: false);

        logger.Info("Proxy https://user:proxyPass@example.test with token=apiTokenValue", "Install");

        var path = Path.Combine(logsDir, AppLogger.DefaultFileName);
        Assert.True(File.Exists(path));
        var text = File.ReadAllText(path);
        Assert.Contains("[INFO]", text);
        Assert.Contains("[Install]", text);
        Assert.Contains("Proxy https://user:***@example.test", text);
        Assert.DoesNotContain("proxyPass", text);
        Assert.DoesNotContain("apiTokenValue", text);
    }

    [Fact]
    public void Logger_RotatesFileAndKeepsOnlyConfiguredNumberOfFiles()
    {
        using var fixture = new TempDirectoryFixture("logger-rotate");
        var logsDir = fixture.NewDir("logs");
        var logger = new AppLogger(logsDir, maxFileBytes: 220, maxRetainedFiles: 3, writeToDebug: false);

        for (var i = 0; i < 30; i++)
        {
            logger.Info($"rotation line {i:D2} " + new string('x', 40), "Rotate");
        }

        var files = Directory.GetFiles(logsDir).OrderBy(path => path, StringComparer.Ordinal).ToArray();
        Assert.InRange(files.Length, 2, 3);
        Assert.Contains(files, path => path.EndsWith(".log.1", StringComparison.Ordinal));

        var active = Path.Combine(logsDir, AppLogger.DefaultFileName);
        Assert.True(File.Exists(active));
        Assert.Contains("rotation line 29", File.ReadAllText(active));

        var all = string.Join("\n", files.Select(File.ReadAllText));
        Assert.DoesNotContain("rotation line 00", all);
    }

    [Fact]
    public void Logger_NeverThrowsWhenFileSinkCannotBeCreated()
    {
        using var fixture = new TempDirectoryFixture("logger-failure");
        var blockedPath = fixture.WriteFile("blocked", "not-a-directory", "x");
        var logger = new AppLogger(blockedPath, writeToDebug: false);
        var sink = new CapturingLogSink();
        logger.AddSink(sink);

        logger.Error("still delivered", "Test");

        var entry = Assert.Single(sink.Entries);
        Assert.Equal("[Test] still delivered", entry.Message);
    }

    [Fact]
    public void Logger_SwallowsMessageFactoryExceptions()
    {
        using var fixture = new TempDirectoryFixture("logger-factory");
        var logger = new AppLogger(fixture.NewDir("logs"), writeToDebug: false);
        var sink = new CapturingLogSink();
        logger.AddSink(sink);

        logger.Log(LogLevel.Info, () => throw new InvalidOperationException("boom"), "Test");

        var entry = Assert.Single(sink.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("boom", entry.Message);
    }
}

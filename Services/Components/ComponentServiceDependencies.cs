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
using System.Net.Http;
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// The seams a <see cref="ComponentManagementService"/> and its collaborators use. The
/// parameterless facade constructor uses the production defaults; tests can supply a fake
/// client factory, a capturing diagnostic sink, or replacement collaborators without changing
/// the facade's public API.
/// </summary>
public sealed class ComponentServiceDependencies
{
    private readonly string? _appDataRoot;

    /// <summary>Root used for config, versions and component caches.</summary>
    public string AppDataRoot
    {
        get => _appDataRoot ?? RuntimeState?.AppDataRoot.RootPath ?? AppPaths.GetAppDataRoot();
        init => _appDataRoot = value;
    }

    /// <summary>Runtime context (clock/cache registry/AppData root); isolated tests can supply their own.</summary>
    public IRuntimeState? RuntimeState { get; init; }

    /// <summary>Persistence policy passed to the config store built when <see cref="ConfigStore"/> is omitted.</summary>
    public IConfigPersistencePolicy? ConfigPersistencePolicy { get; init; }

    /// <summary>Shared, proxy-aware HTTP client factory (phase 2 seam).</summary>
    public INetworkClientFactory NetworkClients { get; init; } = AppServices.NetworkClientFactory;

    /// <summary>Debug-window adapter in the app, null/headless sink in tests (phase 1 seam).</summary>
    public IDiagnosticSink Diagnostics { get; init; } = AppServices.Diagnostics;

    /// <summary>Overrides the HTTP client used by release lookups and downloads (tests).</summary>
    public Func<HttpClient>? HttpClientFactory { get; init; }

    /// <summary>Existing configuration store, reused instead of adding a second loader.</summary>
    public IConfigStore? ConfigStore { get; init; }

    public IGitHubReleaseSource? ReleaseSource { get; init; }
    public IReleaseDownloader? Downloader { get; init; }
    public ISafeArchiveExtractor? ArchiveExtractor { get; init; }
    public IFsr4VariantPolicy? VariantPolicy { get; init; }

    /// <summary>The configured HTTP client used by GitHub and download requests.</summary>
    public Func<HttpClient> GetClient => HttpClientFactory ?? NetworkService.GetHttpClient;

    internal string CacheDir => Path.Combine(AppDataRoot, "Cache");
    internal string VersionFile => Path.Combine(AppDataRoot, "versions.json");
    internal string ConfigFile => Path.Combine(AppDataRoot, "config.json");
    internal string ReleasesCacheFile => Path.Combine(AppDataRoot, "releases_cache.json");
    internal string RenodxCacheFile => Path.Combine(AppDataRoot, "renodx_cache.json");
}

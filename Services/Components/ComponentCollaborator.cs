// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Components;

/// <summary>Shared construction for the component collaborators: configuration, paths, logging
/// and the configured HTTP client all come from the same session/dependency pair.</summary>
public abstract class ComponentCollaborator
{
    public ComponentCollaborator(ComponentSession session, ComponentServiceDependencies dependencies)
    {
        Session = session;
        Dependencies = dependencies;
        _config = session.Config;
        _baseDir = session.BaseDir;
        _cacheDir = session.CacheDir;
        _releasesCacheFile = session.ReleasesCacheFile;
        _diagnostics = dependencies.Diagnostics;
        _getClient = dependencies.GetClient;
    }

    protected ComponentSession Session { get; }
    protected ComponentServiceDependencies Dependencies { get; }
    protected ComponentState State => Session.State;

    protected readonly AppConfiguration _config;
    protected readonly string _baseDir;
    protected readonly string _cacheDir;
    protected readonly string _releasesCacheFile;
    protected readonly IDiagnosticSink _diagnostics;
    protected readonly Func<HttpClient> _getClient;
    protected HttpClient _httpClient => _getClient();

    protected void Log(string message) => _diagnostics.Log(message);
    protected void Log(Func<string> messageFactory) => _diagnostics.Log(messageFactory);
    protected void SaveConfiguration() => Session.SaveConfiguration();
    protected void SaveLocalVersions() => Session.SaveLocalVersions();
}

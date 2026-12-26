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
using System.Net.Http;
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

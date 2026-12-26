using System;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services
{
    public class AppUpdateService
    {
        private readonly IDiagnosticSink _diagnostics = AppServices.Diagnostics;

        private readonly Func<HttpClient> _getHttpClient;
        private HttpClient _httpClient => _getHttpClient();
        private readonly ComponentManagementService _componentService;

        public string? LatestVersion { get; private set; }
        public string? ReleaseNotes { get; private set; }
        public bool IsError { get; private set; }

        public AppUpdateService(
            ComponentManagementService componentService,
            IDiagnosticSink? diagnostics = null,
            Func<HttpClient>? getHttpClient = null)
        {
            _componentService = componentService;
            _diagnostics = diagnostics ?? AppServices.Diagnostics;
            _getHttpClient = getHttpClient ?? NetworkService.GetHttpClient;
        }

        /// <summary>
        /// Only checks whether a newer app version is published on GitHub - does not download
        /// or install anything. Self-updating (download + replace + restart) was removed: on
        /// PublishSingleFile builds the whole app is one .exe, which Windows keeps locked while
        /// the old process is shutting down, making an in-place overwrite unreliable (confirmed
        /// 2026-08-18 - the app kept relaunching the pre-update build after a "successful"
        /// update). Callers should point the user at the GitHub releases page instead.
        /// </summary>
        public async Task<bool> CheckForAppUpdateAsync()
        {
            IsError = false;
            try
            {
                var repo = _componentService.Config.App;
                if (string.IsNullOrWhiteSpace(repo.RepoOwner) || string.IsNullOrWhiteSpace(repo.RepoName))
                    return false;

                var url = $"https://api.github.com/repos/{repo.RepoOwner}/{repo.RepoName}/releases/latest";
                _diagnostics.Log($"[AppUpdate] Fetching latest App version from: {url}");

                using var response = await HttpRetryHelper.GetWithRetryAsync(() => _httpClient, url);
                if (!response.IsSuccessStatusCode)
                {
                    _diagnostics.Log($"[AppUpdate] API Error: {response.StatusCode} ({(int)response.StatusCode})");
                    IsError = true;
                    return false;
                }

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("tag_name", out var tagProp))
                {
                    var versionTag = tagProp.GetString() ?? string.Empty;
                    LatestVersion = AppVersionLabel.Normalize(versionTag);

                    if (doc.RootElement.TryGetProperty("body", out var bodyProp))
                        ReleaseNotes = bodyProp.GetString();

                    // More robust way to get current version
                    string currentVersionStr = AppVersionLabel.Normalize(
                        typeof(AppUpdateService).Assembly
                            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                            .InformationalVersion ?? "0.0.0.0");

                    if (string.IsNullOrEmpty(LatestVersion)) return false;

                    // Support for comparison logs
                    var logMsg = $"[AppUpdate] Normalized: Current='{currentVersionStr}', Latest='{LatestVersion}'";
                    _diagnostics.Log(logMsg);

                    // Use the app's shared comparer so prerelease tags (e.g. 1.0.9-pre) are
                    // correctly ranked below the matching stable release. A tag that cannot be
                    // compared is not an update — never report one just because strings differ.
                    var comparison = VersionComparer.Instance.Compare(LatestVersion, currentVersionStr);
                    _diagnostics.Log($"[AppUpdate] Comparison result: '{LatestVersion}' vs '{currentVersionStr}' = {comparison}");
                    if (comparison > 0)
                        return true;
                }
            }
            catch (Exception ex)
            {
                // Without this, a failed check is indistinguishable from "no update available".
                IsError = true;
                _diagnostics.Log($"[AppUpdate] Update check failed: {ex.Message}");
            }
            return false;
        }
    }
}

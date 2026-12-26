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
using System.Linq;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Components;

/// <summary>Hosts the FSR 4 model-variant rules without owning downloads or cache storage.</summary>
public sealed class Fsr4VariantPolicy : IFsr4VariantPolicy
{
    private readonly Func<AppConfiguration> _config;
    private readonly ComponentState _state;

    public Fsr4VariantPolicy(Func<AppConfiguration>? config = null, ComponentState? state = null)
    {
        _config = config ?? (() => new AppConfiguration());
        _state = state ?? ComponentState.Resolve();
    }

    internal Fsr4VariantPolicy(ComponentSession session) : this(() => session.Config, session.State)
    {
    }

    private IReadOnlyList<string> AvailableVersions
    {
        get
        {
            var baseList = _state._cachedExtrasVersions ?? new List<string>();
            var custom = _config().CustomExtrasVersions;
            if (custom.Count == 0) return baseList;
            var merged = new List<string>(baseList);
            foreach (var cv in custom)
                if (!merged.Contains(cv, StringComparer.OrdinalIgnoreCase))
                    merged.Add(cv);
            return merged;
        }
    }

    public Fsr4DllVariant InferVariant(string? source) => Fsr4VariantHelper.InferFsr4DllVariant(source);

    public bool IsSdkInt8Extras(string version) => Fsr4VariantHelper.IsSdkInt8Extras(version);

    public Fsr4DllVariant GetVariant(string version)
    {
        if (IsSdkInt8Extras(version)) return Fsr4DllVariant.Int8;

        var release = _state._extrasCache.Releases.FirstOrDefault(r =>
            string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase));
        if (release != null) return release.Variant;

        return _config().CustomExtrasVariants.TryGetValue(version, out var variant)
            ? variant
            : InferVariant(version);
    }

    public string GetDisplayName(string version)
    {
        var variant = GetVariant(version);
        var siblings = AvailableVersions
            .Where(v => GetVariant(v) == variant)
            .Select(Fsr4VariantHelper.GetExtrasSourceTag);
        return Fsr4Int8DllHelper.FormatDisplayLabel(Fsr4VariantHelper.GetExtrasSourceTag(version), siblings);
    }

    public bool UsesLegacyFsr4Int8Fallback(string version) =>
        Fsr4VariantHelper.UsesLegacyFsr4Int8Fallback(version, GetVariant(version));

    public Fsr4DllVariant GetDefaultVariant(string version) =>
        Fsr4VariantHelper.GetDefaultExtrasVariant(version, _config().DefaultExtrasVariant, GetVariant);

    public string? GetLatestVersion(IEnumerable<string> versions, GpuInfo? gpu) =>
        Fsr4VariantHelper.GetLatestExtrasVersion(versions, gpu);

    public string? GetAutomaticVersion(IEnumerable<string> versions, GpuInfo? gpu, bool isRdna2) =>
        Fsr4VariantHelper.GetAutomaticExtrasVersion(versions, gpu, isRdna2, GetRdna2PreferredVersion());

    public string? GetRdna2PreferredVersion() => AvailableVersions.FirstOrDefault(version =>
        string.Equals(version, ComponentManagementService.Rdna2PreferredExtrasVersion,
            StringComparison.OrdinalIgnoreCase));

    /// <summary>A cached FP8 release tagged with the wrong variant never self-heals otherwise.</summary>
    public bool HasMistaggedVariant()
    {
        var fp8RepoName = _config().OptiScalerExtrasFp8.RepoName;
        if (string.IsNullOrEmpty(fp8RepoName)) return false;

        return _state._extrasCache.Releases.Any(r =>
            !string.IsNullOrEmpty(r.DownloadUrl) &&
            r.DownloadUrl.Contains(fp8RepoName, StringComparison.OrdinalIgnoreCase) &&
            r.Variant != Fsr4DllVariant.Fp8);
    }

    public bool IsMissingVariant() =>
        _state._lastApiCheckTime == default &&
        ((!string.IsNullOrEmpty(_config().OptiScalerExtras.RepoName) &&
          !_state._extrasCache.Releases.Any(r => r.Variant == Fsr4DllVariant.Int8)) ||
         (!string.IsNullOrEmpty(_config().OptiScalerExtrasFp8.RepoName) &&
          !_state._extrasCache.Releases.Any(r => r.Variant == Fsr4DllVariant.Fp8)));
}

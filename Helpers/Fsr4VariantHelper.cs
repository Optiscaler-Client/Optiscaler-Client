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
using OptiscalerClient.Models;
using OptiscalerClient.Services;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Pure FSR 4 Extras variant/version-selection decisions. Extracted from
/// <c>ComponentManagementService</c> so the SDK INT8 handling and the "Latest" resolution can be
/// regression-tested without network, cache or Avalonia dependencies.
/// </summary>
public static class Fsr4VariantHelper
{
    /// <summary>
    /// From 4.1.2 on, each FP8 mirror release is also listed as an INT8 swap with this suffix.
    /// </summary>
    public const string SdkInt8Suffix = "_SDK_INT8";

    public const string LatestAvailableTag = "__latest__";

    public static bool IsSdkInt8Extras(string version) =>
        version.EndsWith(SdkInt8Suffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Strips the synthetic variant suffix to get the upstream release tag.</summary>
    public static string GetExtrasSourceTag(string version) =>
        IsSdkInt8Extras(version) ? version[..^SdkInt8Suffix.Length] : version;

    /// <summary>
    /// Existing cached/custom packages that predate variant metadata remain INT8; only sources
    /// explicitly mentioning FP8 are treated as FP8.
    /// </summary>
    public static Fsr4DllVariant InferFsr4DllVariant(string? source) =>
        !string.IsNullOrWhiteSpace(source) && source.Contains("fp8", StringComparison.OrdinalIgnoreCase)
            ? Fsr4DllVariant.Fp8
            : Fsr4DllVariant.Int8;

    /// <summary>Leaked INT8 packages need the amdxc64 companion; SDK INT8 builds do not.</summary>
    public static bool UsesLegacyFsr4Int8Fallback(string version, Fsr4DllVariant variant) =>
        variant == Fsr4DllVariant.Int8 && !IsSdkInt8Extras(version);

    /// <summary>
    /// "Latest" must resolve inside the variant it was saved from (the other tab's latest is not a
    /// valid substitute).
    /// </summary>
    public static Fsr4DllVariant GetDefaultExtrasVariant(
        string version,
        Fsr4DllVariant? configuredDefault,
        Func<string, Fsr4DllVariant> inferVariant) =>
        version == LatestAvailableTag
            ? configuredDefault ?? Fsr4DllVariant.Int8
            : inferVariant(version);

    /// <summary>Newest version in the list, skipping SDK INT8 builds the GPU cannot run.</summary>
    public static string? GetLatestExtrasVersion(IEnumerable<string> versions, GpuInfo? gpu) =>
        versions.FirstOrDefault(v => !IsSdkInt8Extras(v) || GpuSelectionHelper.SupportsFsr4SdkInt8(gpu));

    /// <summary>
    /// Automatic pick: newest usable build, or the tested INT8 build on RDNA2 cards without SDK
    /// INT8 support. The RDNA2 preference is passed in because looking it up touches configuration.
    /// </summary>
    public static string? GetAutomaticExtrasVersion(
        IEnumerable<string> versions,
        GpuInfo? gpu,
        bool isRdna2,
        string? rdna2PreferredVersion)
    {
        var latest = GetLatestExtrasVersion(versions, gpu);
        return isRdna2 && (latest == null || !IsSdkInt8Extras(latest)) ? rdna2PreferredVersion : latest;
    }
}

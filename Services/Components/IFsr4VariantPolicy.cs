// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Components;

/// <summary>FSR 4 INT8/FP8/SKD-INT8 decisions, kept separate from download and storage code.</summary>
public interface IFsr4VariantPolicy
{
    List<string> AvailableVersions { get; }
    Fsr4DllVariant InferVariant(string? source);
    Fsr4DllVariant GetVariant(string version);
    string GetDisplayName(string version);
    bool IsSdkInt8Extras(string version);
    bool UsesLegacyFsr4Int8Fallback(string version);
    Fsr4DllVariant GetDefaultVariant(string version);
    string? GetLatestVersion(IEnumerable<string> versions, GpuInfo? gpu);
    string? GetAutomaticVersion(IEnumerable<string> versions, GpuInfo? gpu, bool isRdna2);
    string? GetRdna2PreferredVersion();
    bool HasMistaggedVariant();
    bool IsMissingVariant();
}

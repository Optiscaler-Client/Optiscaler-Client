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

using System.Collections.Generic;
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

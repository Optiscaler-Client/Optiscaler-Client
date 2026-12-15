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
using OptiscalerClient.Models;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Serializable snapshot of everything <see cref="Services.GameAnalyzerService"/> derives from
/// files on disk. Kept as a BCL-only helper so the cache contract can be tested without the
/// analyzer's filesystem/Avalonia dependencies.
///
/// Every field written by AnalyzeGame must be listed here. Leaving one out silently makes a
/// cache hit reset that property to its default, so a second scan "loses" a feature that the
/// first scan detected (FSR4 swap, NR bridge, dlssg_for_sm86, DLSS-NR-on-AMD, ...).
/// The one deliberate exception is Game.DlssNrOnAmdVersion: it is recorded by the setup wizard,
/// has no on-disk marker, and must survive analysis unchanged.
/// </summary>
public sealed class ScanAnalysisCacheEntry
{
    public DateTime DirectoryWriteStampUtc { get; set; }

    public string? DlssVersion { get; set; }
    public string? DlssPath { get; set; }
    public bool DlssViaOptiscaler { get; set; }
    public string? DlssFrameGenVersion { get; set; }
    public string? DlssFrameGenPath { get; set; }

    public string? FsrVersion { get; set; }
    public string? FsrPath { get; set; }
    public bool FsrViaOptiscaler { get; set; }
    public bool IsFsr4DllSwapped { get; set; }
    public string? Fsr4DllSwapTargetFileName { get; set; }
    public string? Fsr4ExtraVersion { get; set; }

    public string? XessVersion { get; set; }
    public string? XessPath { get; set; }
    public bool XessViaOptiscaler { get; set; }

    public bool IsOptiscalerInstalled { get; set; }
    public string? OptiscalerVersion { get; set; }
    public bool IsHelixSRInstalled { get; set; }
    public string? HelixSRVersion { get; set; }
    public bool HasAntiCheat { get; set; }

    public bool IsAmdNrBridgeInstalled { get; set; }
    public bool IsDlssNrOnAmdInstalled { get; set; }
    public bool IsDlssgSm86Installed { get; set; }
    public string? DlssgSm86Version { get; set; }
    public string? DlssgSm86Build { get; set; }

    public static ScanAnalysisCacheEntry FromGame(Game game, DateTime directoryWriteStampUtc) => new()
    {
        DirectoryWriteStampUtc = directoryWriteStampUtc,
        DlssVersion = game.DlssVersion,
        DlssPath = game.DlssPath,
        DlssViaOptiscaler = game.DlssViaOptiscaler,
        DlssFrameGenVersion = game.DlssFrameGenVersion,
        DlssFrameGenPath = game.DlssFrameGenPath,
        FsrVersion = game.FsrVersion,
        FsrPath = game.FsrPath,
        FsrViaOptiscaler = game.FsrViaOptiscaler,
        IsFsr4DllSwapped = game.IsFsr4DllSwapped,
        Fsr4DllSwapTargetFileName = game.Fsr4DllSwapTargetFileName,
        Fsr4ExtraVersion = game.Fsr4ExtraVersion,
        XessVersion = game.XessVersion,
        XessPath = game.XessPath,
        XessViaOptiscaler = game.XessViaOptiscaler,
        IsOptiscalerInstalled = game.IsOptiscalerInstalled,
        OptiscalerVersion = game.OptiscalerVersion,
        IsHelixSRInstalled = game.IsHelixSRInstalled,
        HelixSRVersion = game.HelixSRVersion,
        HasAntiCheat = game.HasAntiCheat,
        IsAmdNrBridgeInstalled = game.IsAmdNrBridgeInstalled,
        IsDlssNrOnAmdInstalled = game.IsDlssNrOnAmdInstalled,
        IsDlssgSm86Installed = game.IsDlssgSm86Installed,
        DlssgSm86Version = game.DlssgSm86Version,
        DlssgSm86Build = game.DlssgSm86Build
    };

    public void ApplyTo(Game game)
    {
        game.DlssVersion = DlssVersion;
        game.DlssPath = DlssPath;
        game.DlssViaOptiscaler = DlssViaOptiscaler;
        game.DlssFrameGenVersion = DlssFrameGenVersion;
        game.DlssFrameGenPath = DlssFrameGenPath;
        game.FsrVersion = FsrVersion;
        game.FsrPath = FsrPath;
        game.FsrViaOptiscaler = FsrViaOptiscaler;
        game.IsFsr4DllSwapped = IsFsr4DllSwapped;
        game.Fsr4DllSwapTargetFileName = Fsr4DllSwapTargetFileName;
        game.Fsr4ExtraVersion = Fsr4ExtraVersion;
        game.XessVersion = XessVersion;
        game.XessPath = XessPath;
        game.XessViaOptiscaler = XessViaOptiscaler;
        game.IsOptiscalerInstalled = IsOptiscalerInstalled;
        game.OptiscalerVersion = OptiscalerVersion;
        game.IsHelixSRInstalled = IsHelixSRInstalled;
        game.HelixSRVersion = HelixSRVersion;
        game.HasAntiCheat = HasAntiCheat;
        game.IsAmdNrBridgeInstalled = IsAmdNrBridgeInstalled;
        game.IsDlssNrOnAmdInstalled = IsDlssNrOnAmdInstalled;
        game.IsDlssgSm86Installed = IsDlssgSm86Installed;
        game.DlssgSm86Version = DlssgSm86Version;
        game.DlssgSm86Build = DlssgSm86Build;
        // DlssNrOnAmdVersion intentionally untouched: see the type summary.
    }
}

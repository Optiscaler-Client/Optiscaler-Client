// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using Xunit;

namespace OptiscalerClient.Tests;

public class ScanAnalysisCacheEntryTests
{
    [Fact]
    public void RoundTrip_PreservesEveryFieldAnalyzedFromDisk()
    {
        var stamp = new DateTime(2026, 12, 7, 10, 30, 0, DateTimeKind.Utc);
        var source = new Game
        {
            DlssVersion = "3.7.10",
            DlssPath = "/game/nvngx_dlss.dll",
            DlssViaOptiscaler = true,
            DlssFrameGenVersion = "3.7.10",
            DlssFrameGenPath = "/game/nvngx_dlssg.dll",
            FsrVersion = "4.1.1",
            FsrPath = "/game/amd_fidelityfx_dx12.dll",
            FsrViaOptiscaler = true,
            IsFsr4DllSwapped = true,
            Fsr4DllSwapTargetFileName = "amd_fidelityfx_dx12.dll",
            Fsr4ExtraVersion = "4.0.3",
            XessVersion = "2.1.0",
            XessPath = "/game/libxess.dll",
            XessViaOptiscaler = true,
            IsOptiscalerInstalled = true,
            OptiscalerVersion = "0.9.4",
            IsHelixSRInstalled = true,
            HelixSRVersion = "HelixSR 1.0",
            HasAntiCheat = true,
            IsAmdNrBridgeInstalled = true,
            IsDlssNrOnAmdInstalled = true,
            IsDlssgSm86Installed = true,
            DlssgSm86Version = "1.0.0",
            DlssgSm86Build = "1234"
        };

        var cached = ScanAnalysisCacheEntry.FromGame(source, stamp);
        var applied = new Game();

        cached.ApplyTo(applied);

        Assert.Equal(stamp, cached.DirectoryWriteStampUtc);
        Assert.Equal(source.DlssVersion, applied.DlssVersion);
        Assert.Equal(source.DlssPath, applied.DlssPath);
        Assert.Equal(source.DlssViaOptiscaler, applied.DlssViaOptiscaler);
        Assert.Equal(source.DlssFrameGenVersion, applied.DlssFrameGenVersion);
        Assert.Equal(source.DlssFrameGenPath, applied.DlssFrameGenPath);
        Assert.Equal(source.FsrVersion, applied.FsrVersion);
        Assert.Equal(source.FsrPath, applied.FsrPath);
        Assert.Equal(source.FsrViaOptiscaler, applied.FsrViaOptiscaler);
        Assert.True(applied.IsFsr4DllSwapped);
        Assert.Equal(source.Fsr4DllSwapTargetFileName, applied.Fsr4DllSwapTargetFileName);
        Assert.Equal(source.Fsr4ExtraVersion, applied.Fsr4ExtraVersion);
        Assert.Equal(source.XessVersion, applied.XessVersion);
        Assert.Equal(source.XessPath, applied.XessPath);
        Assert.Equal(source.XessViaOptiscaler, applied.XessViaOptiscaler);
        Assert.True(applied.IsOptiscalerInstalled);
        Assert.Equal(source.OptiscalerVersion, applied.OptiscalerVersion);
        Assert.True(applied.IsHelixSRInstalled);
        Assert.Equal(source.HelixSRVersion, applied.HelixSRVersion);
        Assert.True(applied.HasAntiCheat);
        Assert.True(applied.IsAmdNrBridgeInstalled);
        Assert.True(applied.IsDlssNrOnAmdInstalled);
        Assert.True(applied.IsDlssgSm86Installed);
        Assert.Equal(source.DlssgSm86Version, applied.DlssgSm86Version);
        Assert.Equal(source.DlssgSm86Build, applied.DlssgSm86Build);
    }

    [Fact]
    public void ApplyTo_DoesNotClobberWizardRecordedDlssNrVersion()
    {
        var cached = ScanAnalysisCacheEntry.FromGame(new Game(), DeterministicClock.Frozen().UtcNow);
        var game = new Game { DlssNrOnAmdVersion = "2.1.0" };

        cached.ApplyTo(game);

        Assert.Equal("2.1.0", game.DlssNrOnAmdVersion);
    }

    [Fact]
    public void ApplyTo_ClearsFlagsThatAreNoLongerDetected()
    {
        var cached = ScanAnalysisCacheEntry.FromGame(new Game(), DeterministicClock.Frozen().UtcNow);
        var game = new Game
        {
            IsFsr4DllSwapped = true,
            IsAmdNrBridgeInstalled = true,
            IsDlssNrOnAmdInstalled = true,
            IsDlssgSm86Installed = true
        };

        cached.ApplyTo(game);

        Assert.False(game.IsFsr4DllSwapped);
        Assert.False(game.IsAmdNrBridgeInstalled);
        Assert.False(game.IsDlssNrOnAmdInstalled);
        Assert.False(game.IsDlssgSm86Installed);
    }
}

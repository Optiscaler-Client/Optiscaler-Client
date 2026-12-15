// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.

using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Pure restore bookkeeping shared by uninstall. The backup store is the ONLY copy of a game's
/// original files: deleting it after a failed restore makes the game unrecoverable, so failures
/// are collected instead of swallowed and gate backup deletion.
/// </summary>
public static class RestoreSafety
{
    /// <summary>Restores every tracked path, recording (rather than rethrowing) each failure so
    /// one locked/corrupt file does not prevent the rest from being recovered. Blank manifest
    /// entries are ignored.</summary>
    public static IReadOnlyList<string> RestoreAll(
        IEnumerable<string> relativePaths,
        Func<string, bool> restore)
    {
        var failures = new List<string>();
        foreach (var relativePath in relativePaths)
        {
            if (string.IsNullOrWhiteSpace(relativePath)) continue;
            try
            {
                if (!restore(relativePath))
                    failures.Add(relativePath);
            }
            catch
            {
                failures.Add(relativePath);
            }
        }
        return failures;
    }

    /// <summary>The backup may only be deleted once every original was restored.</summary>
    public static bool CanDeleteBackup(IReadOnlyCollection<string> failedRestores)
        => failedRestores.Count == 0;

    /// <summary>
    /// Runs a set of rollback operations, collecting each path that failed instead of letting one
    /// locked file abort the rest. The caller keeps the backup when <see cref="RollbackResult.HasFailures"/>
    /// is true.
    /// </summary>
    public static void RollbackAll(
        IEnumerable<RollbackAction> actions,
        RollbackResult result,
        Action<string, Exception>? onFailure = null)
    {
        foreach (var action in actions)
        {
            try
            {
                action.Execute();
                result.Processed++;
            }
            catch (Exception ex)
            {
                result.FailedPaths.Add(action.RelativePath);
                onFailure?.Invoke(action.RelativePath, ex);
            }
        }
    }

    /// <summary>
    /// Rethrows <paramref name="exception"/> without wrapping it, preserving both its concrete
    /// type and its original stack trace. Call as <c>throw RestoreSafety.RethrowPreservingType(ex);</c>
    /// from a catch block that used to do <c>throw new Exception(ex.Message, ex)</c>.
    /// </summary>
    public static Exception RethrowPreservingType(Exception exception)
    {
        ExceptionDispatchInfo.Capture(exception).Throw();
        return exception; // Unreachable: Throw() always raises.
    }
}

/// <summary>One rollback operation and the game-relative path it is trying to restore.</summary>
public sealed record RollbackAction(string RelativePath, Action Execute);

/// <summary>Counts and failures from a rollback pass; <see cref="FailedPaths"/> is empty only on success.</summary>
public sealed class RollbackResult
{
    public int Restored { get; set; }
    public int Deleted { get; set; }
    public int DirectoriesRemoved { get; set; }
    public int Processed { get; set; }
    public List<string> FailedPaths { get; } = new();
    public bool HasFailures => FailedPaths.Count > 0;
}

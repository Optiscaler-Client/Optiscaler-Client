// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Helpers;

namespace OptiscalerClient.Services.Installation;

/// <summary>Runs one install plan as a transaction. The facade is a thin synchronous wrapper over
/// this single entry point; all step ordering, backup/restore and cancellation handling lives here.
/// </summary>
public interface IInstallationOrchestrator
{
    Task<string> InstallAsync(InstallationPlan plan);
}

public sealed class InstallationOrchestrator : IInstallationOrchestrator
{
    private readonly IInstallationPlanBuilder _builder;

    public InstallationOrchestrator(IInstallationPlanBuilder? builder = null)
    {
        _builder = builder ?? new InstallationPlanBuilder();
    }

    public async Task<string> InstallAsync(InstallationPlan plan)
    {
        var context = _builder.Build(plan);
        try
        {
            using (context.Journal)
            {
                try
                {
                    foreach (var step in plan.Steps)
                    {
                        plan.CancellationToken.ThrowIfCancellationRequested();
                        await step.ExecuteAsync(context, plan.CancellationToken).ConfigureAwait(false);
                    }

                    return context.GameDir;
                }
                catch (Exception ex)
                {
                    context.Backups.Rollback(context, ex);
                    // The original exception type and stack must reach the caller: callers
                    // distinguish IO/lock/permission failures by type.
                    throw RestoreSafety.RethrowPreservingType(ex);
                }
            }
        }
        catch
        {
            context.Journal.Dispose();
            throw;
        }
    }
}

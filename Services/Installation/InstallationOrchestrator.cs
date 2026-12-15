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
using System.Threading.Tasks;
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

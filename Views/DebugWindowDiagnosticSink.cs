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

using OptiscalerClient.Services;

namespace OptiscalerClient.Views;

/// <summary>
/// Legacy Views-side adapter retained for API compatibility. Both legacy static paths now
/// forward to <see cref="AppLogger.Shared"/>; <see cref="DebugWindow"/> itself is just a sink.
/// </summary>
public sealed class DebugWindowDiagnosticSink : IDiagnosticSink
{
    public void Log(string message) => AppLogger.Shared.Info(message);

    public void Log(Func<string> messageFactory) => AppLogger.Shared.Log(LogLevel.Info, messageFactory);

    public void Log(LogLevel level, string message, string? context = null) =>
        AppLogger.Shared.Log(level, message, context);

    public void Log(LogLevel level, Func<string> messageFactory, string? context = null) =>
        AppLogger.Shared.Log(level, messageFactory, context);
}

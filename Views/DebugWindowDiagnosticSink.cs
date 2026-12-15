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
/// Views-side adapter for <see cref="IDiagnosticSink"/>. It is the only production type that
/// still talks to the static debug window, so services no longer depend on a specific UI.
/// </summary>
public sealed class DebugWindowDiagnosticSink : IDiagnosticSink
{
    public void Log(string message) => DebugWindow.Log(message);

    public void Log(Func<string> messageFactory) => DebugWindow.Log(messageFactory);
}
